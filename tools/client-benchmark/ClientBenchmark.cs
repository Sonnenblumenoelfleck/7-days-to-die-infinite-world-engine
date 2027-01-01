// Development only: a test driver for a marked, isolated copy of the client. Never part of a package (tools/release_policy.py).
// Installed and started by tools/client-benchmark.py. It moves the local player, therefore it works in one named benchmark world only.
using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;using System.Text.RegularExpressions;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using Unity.Profiling;using Unity.Profiling.LowLevel.Unsafe;using UnityEngine;
public sealed class ClientBenchmark:IModApi
{
 private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
 private struct Frame{public int Phase,Collections;public bool Shift;public double Interval,Gpu,Main,Render,Present;}
 private sealed class Counter{public string Name;public ProfilerRecorder Value;public long[] Samples;}
 private sealed class Scenario{public string Name,Place,Quality,Without;public bool Short;public int Radius,Workers;public double Speed,Seconds,Flip;public bool Back;}
 [Serializable]private sealed class Report
 {
  public string run,scenario,place,utc,meaning="time between two updates of the game; not the moment a picture reaches the screen",build,graphicsDevice,graphicsApi,graphicsDriver,processor,operatingSystem,world,lodSettings,statusBefore,statusMeasure,statusAfter,stagesBefore,stagesAfter;
  public int width,height,logicalProcessors,memoryMb,graphicsMemoryMb,vsync,targetFrameRate,frames,framesNotKept,nativeViewDistance,players,entities;public float fieldOfView,shadowDistance;public bool godBuff,settled,windowOpen,focused,frameTimings;
  public double arriveSeconds;public Vector3 from,to;public string[] counters,graphicsOptions;
 }
 private const int Most=60000;private readonly Frame[] frames=new Frame[Most];private readonly List<Counter> counters=new List<Counter>();private readonly FrameTiming[] timing=new FrameTiming[1];
 // Main thread times of the distant view itself, always there; see ProceduralDistantRenderer.Costs.
 private readonly double[] costs=(double[])Internal("ProceduralDistantRenderer","Costs");private readonly string[] costNames=(string[])Internal("ProceduralDistantRenderer","CostNames");private readonly float[] parts;
 // Work that waits and runs, asked once per picture; see ProceduralDistantRenderer.Streaming.
 private readonly string[] streamNames=(string[])Internal("ProceduralDistantRenderer","StreamingNames");private readonly double[] stream;private readonly float[] streamed;private readonly Action<double[]> ask;private Vector3 origin;
 public ClientBenchmark()
 {
  parts=new float[Most*costs.Length];stream=new double[streamNames.Length];streamed=new float[Most*stream.Length];var m=typeof(LodClientSettings).Assembly.GetType("InfiniteWorld.Terrain.Experiment.ProceduralDistantRenderer",true).GetMethod("Streaming",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);if(m==null)throw new MissingMemberException("ProceduralDistantRenderer","Streaming");ask=(Action<double[]>)Delegate.CreateDelegate(typeof(Action<double[]>),m);
 }
 private string folder,run,world;private readonly Queue<Scenario> work=new Queue<Scenario>();private Scenario now;private int phase,count,lost,quiet,lastFrame=-1;private long previous;private float phaseStart,nextLook,nextPoll;private string statusSeen;private Report report;private Task writer;private Task<Dictionary<string,Vector2>> finding;private Dictionary<string,Vector2> places;private LodGraphicsSettings before;private Vector3 start;private Vector2 heading;private double done;private float height;private bool timings;
 // These parts are internal to the mod and stay so; a missing one stops the benchmark instead of giving wrong numbers.
 private static object Internal(string type,string member){const System.Reflection.BindingFlags any=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;var t=typeof(LodClientSettings).Assembly.GetType("InfiniteWorld.Terrain.Experiment."+type,true);var p=t.GetProperty(member,any);if(p!=null)return p.GetValue(null,null);var f=t.GetField(member,any);if(f!=null)return f.GetValue(null);var m=t.GetMethod(member,any,null,Type.EmptyTypes,null);if(m==null)throw new MissingMemberException(type,member);return m.Invoke(null,null);}
 private static AdvancedWorldGenerator Source{get{return (AdvancedWorldGenerator)Internal("AdvancedWorldAdapter","Source");}}private static string BoundWorld{get{return (string)Internal("InfiniteNativeWorldAdapter","BoundWorldId");}}
 private static string Status{get{return (string)Internal("ProceduralDistantRenderer","RuntimeStatus");}}private static string Stages{get{return (string)Internal("ProceduralDistantRenderer","PerformanceJson");}}
 public void InitMod(Mod mod)
 {
  var root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(root==null||!File.Exists(Path.Combine(root,".iwe-test-environment"))||!File.Exists(Path.Combine(root,".iwe-benchmark-environment"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata")))throw new InvalidOperationException("The benchmark works only in a marked isolated client.");
  folder=Path.Combine(root,"userdata/IWE/Benchmark");Directory.CreateDirectory(folder);world=File.ReadAllText(Path.Combine(folder,"world")).Trim();var handles=new List<ProfilerRecorderHandle>();ProfilerRecorderHandle.GetAvailable(handles);
  var wanted=new HashSet<string>{"Main Thread","Render Thread","GC Allocated In Frame","Draw Calls Count","Batches Count","SetPass Calls Count","Triangles Count","Vertices Count","Shadow Casters Count","Gfx.WaitForPresentOnGfxThread","WaitForTargetFPS","GC.Collect","GC Used Memory","Gfx Used Memory","System Used Memory"};
  foreach(var h in handles){var d=ProfilerRecorderHandle.GetDescription(h);if(wanted.Remove(d.Name))counters.Add(new Counter{Name=d.Name+" ["+d.UnitType+"]",Value=new ProfilerRecorder(h,1,ProfilerRecorderOptions.Default|ProfilerRecorderOptions.StartImmediately),Samples=new long[Most]});}
  timings=FrameTimingManager.IsFeatureEnabled();ModEvents.UnityUpdate.RegisterHandler(Update);ModEvents.GameShutdown.RegisterHandler(Shutdown);Say("waiting for a command; counters: "+string.Join(", ",counters.Select(c=>c.Name).ToArray())+"; frame timings: "+timings);
 }
 private void Say(string text){Debug.Log("IWE_CLIENT_BENCHMARK "+text);File.WriteAllText(Path.Combine(folder,"status"),DateTime.UtcNow.ToString("o")+" "+text+"\n");}
 private static readonly Scenario[] All=
 {
  new Scenario{Name="forest-4km",Place="forest",Radius=4096,Seconds=40},new Scenario{Name="city-4km",Place="city",Radius=4096,Seconds=40},new Scenario{Name="forest-8km",Place="forest",Radius=8192,Seconds=40},new Scenario{Name="city-8km",Place="city",Radius=8192,Seconds=40},
  new Scenario{Name="ride",Place="city",Speed=22,Seconds=60},new Scenario{Name="transitions",Place="edge",Speed=6,Seconds=48,Back=true},
  new Scenario{Name="balanced-forest",Place="forest",Quality="Balanced",Seconds=30},new Scenario{Name="near-native-forest",Place="forest",Quality="Near Native",Seconds=30},new Scenario{Name="balanced-city",Place="city",Quality="Balanced",Seconds=30},new Scenario{Name="near-native-city",Place="city",Quality="Near Native",Seconds=30},
  // Short run: own settings, two places and two ways.
  new Scenario{Name="short-city",Place="city",Seconds=12,Short=true},new Scenario{Name="short-forest",Place="forest",Seconds=12,Short=true},new Scenario{Name="short-ride",Place="city",Speed=30,Seconds=20,Short=true},new Scenario{Name="short-turn-back",Place="forest",Speed=60,Seconds=20,Back=true,Short=true},
  // Loading: a fast ride through land never seen and the same way again, turns on the spot, and the same ride with a fixed number of workers.
  new Scenario{Name="stream-new",Place="city",Speed=60,Seconds=18,Short=true},new Scenario{Name="stream-again",Place="city",Speed=60,Seconds=18,Short=true},new Scenario{Name="stream-turns",Place="forest",Seconds=12,Flip=1.5,Short=true},new Scenario{Name="stream-back",Place="forest",Speed=60,Seconds=16,Back=true,Short=true},
  new Scenario{Name="workers-1",Place="city",Speed=30,Seconds=12,Workers=1,Short=true},new Scenario{Name="workers-2",Place="city",Speed=30,Seconds=12,Workers=2,Short=true},new Scenario{Name="workers-4",Place="city",Speed=30,Seconds=12,Workers=4,Short=true},new Scenario{Name="workers-6",Place="city",Speed=30,Seconds=12,Workers=6,Short=true},new Scenario{Name="workers-auto",Place="city",Speed=30,Seconds=12,Short=true},
  // Diagnosis, not a result for the game: the same picture with one part left out. The difference is what that part costs.
  new Scenario{Name="cost-complete",Place="city",Seconds=10,Short=true,Without=""},new Scenario{Name="cost-no-tree-models",Place="city",Seconds=10,Short=true,Without="objects"},new Scenario{Name="cost-no-near-meshes",Place="city",Seconds=10,Short=true,Without="near"},new Scenario{Name="cost-no-iwe-shadows",Place="city",Seconds=10,Short=true,Without="shadows"},new Scenario{Name="cost-no-game-shadows",Place="city",Seconds=10,Short=true,Without="game-shadows"},new Scenario{Name="cost-no-distant-view",Place="city",Seconds=10,Short=true,Without="all"}
 };
 // The same places in every run: they follow from the generator of the world alone.
 private static Dictionary<string,Vector2> Find(AdvancedWorldGenerator source)
 {
  var found=new Dictionary<string,Vector2>();double most=-1;foreach(long cz in new long[]{0,-1,1,-2,2})foreach(long cx in new long[]{0,-1,1,-2,2}){var city=source.Settlements==null?null:source.Settlements.Plan(cx,cz);if(city==null||!city.Accepted)continue;int lots=city.Lots.Count(l=>l.Occupied);if(lots>most){most=lots;found["city"]=new Vector2(city.X,city.Z);}}
  var planner=new IweDecorationPlanner(source);int trees=-1;for(int z=-10;z<=10;z++)for(int x=-10;x<=10;x++){int n=0;for(int j=0;j<2;j++)for(int i=0;i<2;i++)n+=planner.Plan(x*320+i*96,z*320+j*96,16,16,DecorationLayer.Canopy).Length;if(n>trees){trees=n;found["forest"]=new Vector2(x*320,z*320);}}
  Vector2 a,b;if(found.TryGetValue("city",out a)&&found.TryGetValue("forest",out b))found["edge"]=a+(b-a).normalized*Mathf.Min(320,(b-a).magnitude*.5f);return found;
 }
 private static Vector2 Heading(Dictionary<string,Vector2> places){Vector2 a,b;if(places.TryGetValue("city",out a)&&places.TryGetValue("forest",out b)&&(b-a).magnitude>1)return (b-a).normalized;return new Vector2(1,0);}
 // High enough over the highest ground ahead, so that no hill cuts the way; changes slowly.
 private static float Ground(Vector2 at,Vector2 heading){double top=0;for(int d=-32;d<=160;d+=16)top=Math.Max(top,Source.Sample((long)(at.x+heading.x*d),(long)(at.y+heading.y*d)).Height);return (float)top;}
 private void Update(ref ModEvents.SUnityUpdateData data)
 {
  long tick=System.Diagnostics.Stopwatch.GetTimestamp();if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;double interval=previous==0?0:(tick-previous)*1000.0/System.Diagnostics.Stopwatch.Frequency;previous=tick;
  var w=GameManager.Instance==null?null:GameManager.Instance.World;var player=w==null?null:w.GetPrimaryPlayer();if(player==null){if(now!=null||work.Count>0)Stop("stopped: the player left the world");return;}
  try
  {
   if(now==null){if(work.Count>0){if(writer==null||writer.IsCompleted)Begin(player);return;}if(Time.realtimeSinceStartup>=nextPoll){nextPoll=Time.realtimeSinceStartup+.5f;Listen(player);}return;}
   if(phase>0)Record(interval);Step(player);
  }
  catch(Exception e){Stop("failed: "+e.Message);Debug.LogException(e);}
 }
 // run LABEL scenario,scenario
 private void Listen(EntityPlayerLocal player)
 {
  if(finding!=null){if(!finding.IsCompleted)return;places=finding.Result;finding=null;}string file=Path.Combine(folder,"command");if(!File.Exists(file))return;
  if(BoundWorld!=world)throw new InvalidOperationException("this is not the benchmark world");if(!player.Buffs.HasBuff("god")&&!player.IsGodMode.Value){Say("waiting: give the player the God buff first");return;}if(places==null){var source=Source;finding=Task.Run(()=>Find(source));Say("looking for the places");return;}
  var parts=File.ReadAllText(file).Trim().Split(' ');File.Delete(file);if(parts.Length!=3||parts[0]!="run"||!Regex.IsMatch(parts[1],"^[A-Za-z0-9_-]{1,60}$"))throw new ArgumentException("command");run=parts[1];if(Directory.Exists(Path.Combine(folder,run)))throw new ArgumentException("results of this name exist");
  var chosen=parts[2]=="all"?All:parts[2].Split(',').Select(n=>All.FirstOrDefault(s=>s.Name==n)).ToArray();if(chosen.Any(s=>s==null))throw new ArgumentException("scenario");foreach(var s in chosen)if(!places.ContainsKey(s.Place))throw new InvalidOperationException("the world has no place for "+s.Name);
  Directory.CreateDirectory(Path.Combine(folder,run));foreach(var s in chosen)work.Enqueue(s);before=LodClientSettings.Current;
 }
 private void Begin(EntityPlayerLocal player)
 {
  now=work.Dequeue();var s=before.Copy();if(now.Quality=="Balanced"){s=LodGraphicsSettings.Preset("Balanced");s.Radius=before.Radius;}if(now.Quality=="Near Native")s.NearDetail=3;if(now.Radius>0)s.Radius=now.Radius;if(now.Workers>0){s.AutoWorkers=false;s.Workers=now.Workers;}if(now.Without=="objects")s.Objects=0;if(now.Without=="near")s.Buildings=s.NearDetail=0;if(now.Without=="shadows")s.Shadows=0;if(now.Without=="all")s.Enabled=false;GameShadows(now.Without!="game-shadows");LodClientSettings.Apply(s);
  var at=places[now.Place];heading=Heading(places);height=Ground(at,heading)+(now.Speed>0?14:3);start=new Vector3(at.x,height,at.y);if(player.AttachedToEntity!=null)throw new InvalidOperationException("leave the vehicle first");Place(player,start,Yaw(heading));
  phase=0;count=lost=quiet=0;done=0;phaseStart=nextLook=Time.realtimeSinceStartup;statusSeen=null;report=new Report{run=run,scenario=now.Name,place=now.Place,utc=DateTime.UtcNow.ToString("o"),world=world,lodSettings=s.Canonical,from=start,statusBefore=Status,stagesBefore=Stages,frameTimings=timings};Say("scenario "+now.Name+": arriving");
 }
 // Only the reach of the shadows for this scenario; the options of the player are not written.
 private float shadowsBefore=-1;private void GameShadows(bool on){if(!on&&shadowsBefore<0){shadowsBefore=QualitySettings.shadowDistance;QualitySettings.shadowDistance=0;}else if(on&&shadowsBefore>=0){QualitySettings.shadowDistance=shadowsBefore;shadowsBefore=-1;}}
 private static float Yaw(Vector2 h){return Mathf.Atan2(h.x,h.y)*Mathf.Rad2Deg;}
 private static void Place(EntityPlayerLocal player,Vector3 at,float yaw){player.SetPosition(at);player.SetRotation(new Vector3(0,yaw,0));}
 private void Record(double interval)
 {
  if(count>=Most){lost++;return;}var f=new Frame{Phase=phase,Interval=interval,Collections=GC.CollectionCount(0),Shift=count>0&&origin!=Origin.position,Gpu=-1,Main=-1,Render=-1,Present=-1};
  if(timings){FrameTimingManager.CaptureFrameTimings();if(FrameTimingManager.GetLatestTimings(1,timing)>0){var t=timing[0];if(t.gpuFrameTime>0)f.Gpu=t.gpuFrameTime;if(t.cpuMainThreadFrameTime>0){f.Main=t.cpuMainThreadFrameTime;f.Render=t.cpuRenderThreadFrameTime;f.Present=t.cpuMainThreadPresentWaitTime;}}}
  origin=Origin.position;ask(stream);for(int i=0;i<stream.Length;i++)streamed[count*stream.Length+i]=(float)stream[i];
  for(int i=0;i<costs.Length;i++)parts[count*costs.Length+i]=(float)costs[i];foreach(var c in counters)c.Samples[count]=c.Value.Valid&&c.Value.Count>0?c.Value.LastValue:-1;frames[count++]=f;
 }
 private static int Number(string status,string name){var m=Regex.Match(status," "+name+"=(\\d+)");return m.Success?int.Parse(m.Groups[1].Value,Inv):-1;}
 private void Step(EntityPlayerLocal player)
 {
  // Phase 1: arriving, until nothing is missing any more. Phase 2: a few seconds of rest. Phase 3: the measurement.
  float t=Time.realtimeSinceStartup-phaseStart;
  if(phase==0){phase=1;return;}
  if(phase==1)
  {
   player.SetPosition(start);if(Time.realtimeSinceStartup>=nextLook){nextLook=Time.realtimeSinceStartup+.5f;string status=Status;if(!object.ReferenceEquals(status,statusSeen)){statusSeen=status;bool calm=t>4&&Number(status,"coarse")==0&&Number(status,"openChunks")==0&&Number(status,"nativeWaiting")<=0;quiet=calm?quiet+1:0;}}
   if(now.Without=="all"&&t>8)quiet=2;if(quiet<2&&t<(now.Short?90:240))return;report.settled=quiet>=2;report.arriveSeconds=t;phase=2;phaseStart=Time.realtimeSinceStartup;Say("scenario "+now.Name+": "+(report.settled?"complete after ":"NOT complete after ")+t.ToString("F1",Inv)+" s");return;
  }
  if(phase==2){player.SetPosition(start);if(t<3)return;report.statusMeasure=Status;phase=3;phaseStart=Time.realtimeSinceStartup;return;}
  float yaw=Yaw(heading);
  if(now.Speed>0)
  {
   // By time and not by frame, so that a slow computer travels the same way.
   done=Math.Min(t,now.Seconds)*now.Speed;double along=done;if(now.Back){double leg=now.Speed*now.Seconds/4;along=done%(2*leg);if(along>leg)along=2*leg-along;}var at=new Vector2(start.x,start.z)+heading*(float)along;height=Mathf.MoveTowards(height,Ground(at,heading)+14,Time.unscaledDeltaTime*12);Place(player,new Vector3(at.x,height,at.y),yaw);
  }
  else Place(player,start,now.Flip>0?yaw+180f*((int)(t/now.Flip)%2):yaw+360f*t/(float)now.Seconds);
  if(t>=now.Seconds)Finish(player);
 }
 private void Finish(EntityPlayerLocal player)
 {
  var w=GameManager.Instance.World;var camera=player.playerCamera;var r=report;var ui=LocalPlayerUI.GetUIForPrimaryPlayer();r.to=player.position;r.frames=count;r.framesNotKept=lost;r.statusAfter=Status;r.stagesAfter=Stages;r.build=BuildIdentity.Id;r.graphicsDevice=SystemInfo.graphicsDeviceName;r.graphicsApi=SystemInfo.graphicsDeviceType.ToString();r.graphicsDriver=SystemInfo.graphicsDeviceVersion;r.processor=SystemInfo.processorType;r.operatingSystem=SystemInfo.operatingSystem;
  r.width=Screen.width;r.height=Screen.height;r.logicalProcessors=Environment.ProcessorCount;r.memoryMb=SystemInfo.systemMemorySize;r.graphicsMemoryMb=SystemInfo.graphicsMemorySize;r.vsync=QualitySettings.vSyncCount;r.targetFrameRate=Application.targetFrameRate;r.nativeViewDistance=GameUtils.GetViewDistance();r.players=w.Players.list.Count;r.entities=w.Entities.list.Count;r.fieldOfView=camera.fieldOfView;r.shadowDistance=QualitySettings.shadowDistance;r.godBuff=player.Buffs.HasBuff("god");r.focused=Application.isFocused;r.windowOpen=ui!=null&&ui.windowManager.IsModalWindowOpen();
  r.counters=counters.Select(c=>c.Name).ToArray();r.graphicsOptions=Enum.GetValues(typeof(EnumGamePrefs)).Cast<EnumGamePrefs>().Where(k=>k.ToString().StartsWith("OptionsGfx",StringComparison.Ordinal)).Select(k=>k+"="+GamePrefs.GetObject(k)).ToArray();
  string path=Path.Combine(folder,run,now.Name),json=JsonUtility.ToJson(r,true);ScreenCapture.CaptureScreenshot(path+".png");Say("scenario "+now.Name+": "+count+" frames");int n=count;now=null;
  // The arrays are used again by the next scenario, which waits for the end of the writing.
  writer=Task.Run(()=>{using(var f=new StreamWriter(path+".csv")){f.WriteLine("phase,intervalMs,gpuMs,cpuMainMs,cpuRenderMs,presentWaitMs,collections,originShift"+string.Concat(costNames.Select(c=>",iwe-"+c+" [Ms]").ToArray())+string.Concat(streamNames.Select(c=>",lod-"+c+" [Count]").ToArray())+string.Concat(counters.Select(c=>","+c.Name).ToArray()));var line=new StringBuilder();for(int i=0;i<n;i++){var s=frames[i];line.Length=0;line.Append(s.Phase).Append(',').Append(s.Interval.ToString("F4",Inv)).Append(',').Append(s.Gpu.ToString("F4",Inv)).Append(',').Append(s.Main.ToString("F4",Inv)).Append(',').Append(s.Render.ToString("F4",Inv)).Append(',').Append(s.Present.ToString("F4",Inv)).Append(',').Append(s.Collections).Append(s.Shift?",1":",0");for(int c=0;c<costs.Length;c++)line.Append(',').Append(parts[i*costs.Length+c].ToString("F3",Inv));for(int c=0;c<stream.Length;c++)line.Append(',').Append(streamed[i*stream.Length+c].ToString("F0",Inv));foreach(var c in counters)line.Append(',').Append(c.Samples[i]);f.WriteLine(line);}}File.WriteAllText(path+".json",json);});
  if(work.Count==0)writer.ContinueWith(t=>File.WriteAllText(Path.Combine(folder,run,t.IsFaulted?"failed":"complete"),DateTime.UtcNow.ToString("o")));if(work.Count==0)Restore();
 }
 private void Restore(){GameShadows(true);if(before!=null){LodClientSettings.Apply(before);before=null;}}
 private void Stop(string why){now=null;work.Clear();Restore();string file=Path.Combine(folder,"command");if(File.Exists(file))File.Delete(file);Say(why);}
 private void Shutdown(ref ModEvents.SGameShutdownData data){Restore();foreach(var c in counters)c.Value.Dispose();counters.Clear();}
}
