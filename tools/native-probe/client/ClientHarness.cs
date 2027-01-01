// Development only. Runs classes of the client renderer inside the dedicated server: real blocks, real meshes, a null graphics device, no player and no picture.
// The library with the client is built from the same sources for the test, never installed as a mod and never part of a package (tools/native_server.py).
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Reflection;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public static class ClientHarness
{
 private const BindingFlags Any=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 private static void Set(Type t,object on,string name,object value){var f=t.GetField(name,Any)??t.GetField("<"+name+">k__BackingField",Any);if(f==null)throw new MissingFieldException(t.Name,name);f.SetValue(on,value);}
 private static object Get(Type t,object on,string name){var f=t.GetField(name,Any)??t.GetField("<"+name+">k__BackingField",Any);if(f==null)throw new MissingFieldException(t.Name,name);return f.GetValue(on);}
 private static string N(double v,string f="F2"){return v.ToString(f,CultureInfo.InvariantCulture);}
 private static double Since(long t){return (Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency;}
 private static string Shape(List<double> v){if(v.Count==0)return "none";var a=v.OrderBy(x=>x).ToArray();Func<double,string> at=p=>N(a[Math.Min(a.Length-1,(int)Math.Ceiling(a.Length*p)-1)]);return "p50 "+at(.5)+" p95 "+at(.95)+" p99 "+at(.99)+" max "+N(a[a.Length-1]);}
 // Where the time of a thread goes: on a core, waiting for a core (the system ran somebody else), or asleep (a lock, the disk, a garbage collection of another thread).
 private struct ThreadTime{public double Cpu,Queue;}
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]private struct Spec{public long Seconds,Nano;}[System.Runtime.InteropServices.DllImport("libc")]private static extern int clock_gettime(int which,out Spec time);
 private static double Clock(int which){Spec t;return clock_gettime(which,out t)!=0?0:t.Seconds*1000.0+t.Nano/1e6;}
 private static ThreadTime Thread_(){double queue=0;try{queue=long.Parse(File.ReadAllText("/proc/thread-self/schedstat").Split(' ')[1],CultureInfo.InvariantCulture)/1e6;}catch(IOException){}return new ThreadTime{Cpu=Clock(3),Queue=queue};}
 // gcwatch.c: nanoseconds all threads were stopped by the collector, number of stops, longest, bytes allocated since the start.
 [System.Runtime.InteropServices.DllImport("libdl.so.2")]private static extern IntPtr dlopen(string file,int how);[System.Runtime.InteropServices.DllImport("libdl.so.2")]private static extern IntPtr dlsym(IntPtr library,string name);
 private delegate int StartWatch(string runtime);private delegate void ReadWatch(long[] values);private delegate void ResetWatch();private static ReadWatch readGc;private static ResetWatch resetGc,enter,leave,clearRows;private delegate IntPtr RowWatch(int i);private static RowWatch rowOf;private delegate void FileWatch(string file);private static StartWatch profile;private static FileWatch writeProfile;private static string runtimeFile;private static readonly long[] gcNow=new long[4];
 private static void WatchGc(string root)
 {
  if(readGc!=null)return;var h=dlopen(Path.Combine(root,"client-under-test/gcwatch.so"),2);if(h==IntPtr.Zero)return;Func<string,Type,Delegate> f=(n,t)=>System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(dlsym(h,n),t);
  string runtime=Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Select(m=>m.FileName).FirstOrDefault(n=>n.Contains("libmonobdwgc"))??File.ReadAllLines("/proc/self/maps").Where(l=>l.Contains("libmonobdwgc")).Select(l=>l.Substring(l.IndexOf('/'))).First();
  runtimeFile=runtime;profile=(StartWatch)f("iwe_profile_start",typeof(StartWatch));writeProfile=(FileWatch)f("iwe_profile_write",typeof(FileWatch));if(((StartWatch)f("iwe_gc_start",typeof(StartWatch)))(runtime)==0)return;readGc=(ReadWatch)f("iwe_gc_read",typeof(ReadWatch));resetGc=(ResetWatch)f("iwe_gc_reset",typeof(ResetWatch));((ResetWatch)f("iwe_watch_start",typeof(ResetWatch)))();enter=(ResetWatch)f("iwe_watch_enter",typeof(ResetWatch));leave=(ResetWatch)f("iwe_watch_leave",typeof(ResetWatch));clearRows=(ResetWatch)f("iwe_watch_clear",typeof(ResetWatch));rowOf=(RowWatch)f("iwe_watch_row",typeof(RowWatch));
 }
 private static long[] Gc(){if(readGc!=null)readGc(gcNow);return (long[])gcNow.Clone();}
 private static string folder;private static Type serverPrefabs;
 /// <summary>The client library knows nothing of this world yet. It gets the generator of the server and an empty store of its own.</summary>
 private static void Bind(AdvancedWorldGenerator source,IweWorldDefinition definition,string root)
 {
  folder=Path.Combine(root,"client-harness");if(Directory.Exists(folder))Directory.Delete(folder,true);Directory.CreateDirectory(folder);Set(typeof(AdvancedWorldAdapter),null,"Source",source);
  // The game reads prefabs for one thread at a time. Both copies of the class have to share the lock.
  var prefabs=typeof(InfiniteNativeWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment.NativePrefabs",true);Set(prefabs,null,"gate",Get(serverPrefabs,null,"gate"));
  var adapter=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InfiniteNativeWorldAdapter));Set(typeof(InfiniteNativeWorldAdapter),adapter,"definition",definition);Set(typeof(InfiniteNativeWorldAdapter),adapter,"owner",GameManager.Instance.World);Set(typeof(InfiniteNativeWorldAdapter),null,"Current",adapter);Set(typeof(StaticBlockLodService),null,"owner",GameManager.Instance.World);Clean();
 }
 private static readonly List<string> stacks=new List<string>();private static readonly Stopwatch clock0=Stopwatch.StartNew();private static int stores;
 private static void Clean(){((BackgroundWriter)Get(typeof(StaticBlockLodService),null,"writer")).Drain(5000);((SnapshotMemory)Get(typeof(StaticBlockLodService),null,"memory")).Clear();Set(typeof(StaticBlockLodService),null,"store",new StaticSnapshotStore(Path.Combine(folder,"blocks"+stores++),"harness","harness"));}
 // What a server without saved changes answers.
 private static void Answer(double x,double z,int reach)
 {
  var all=(Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>>)Get(typeof(StaticBlockLodService),null,"manifests");long tx=(long)Math.Floor(x/128),tz=(long)Math.Floor(z/128);int r=reach/128+1;lock(Get(typeof(StaticBlockLodService),null,"gate"))for(long j=-r;j<=r;j++)for(long i=-r;i<=r;i++){var k=new ProceduralTile(tx+i,tz+j,0);if(!all.ContainsKey(k))all.Add(k,new Dictionary<ChunkCoordinate,long>());}
 }
 private static HashSet<ChunkCoordinate> Loaded(double x,double z,int view){var s=new HashSet<ChunkCoordinate>();long cx=(long)Math.Floor(x/16),cz=(long)Math.Floor(z/16);for(int j=-view;j<=view;j++)for(int i=-view;i<=view;i++)s.Add(new ChunkCoordinate(cx+i,cz+j));return s;}
 public static IEnumerator Run(string what,Dictionary<string,object> data,AdvancedWorldGenerator source,IweWorldDefinition definition,string root,Type prefabs)
 {
  serverPrefabs=prefabs;WatchGc(root);Bind(source,definition,root);if(what=="tiles"||what=="objects"){var tiles=what=="tiles"?Tiles(source,data):Objects(data);while(tiles.MoveNext())yield return tiles.Current;yield break;}
  int rate=Application.targetFrameRate;Application.targetFrameRate=60;var lines=new List<string>();var plan=new List<string[]>();
  // speed, workers, cache
  if(what=="drive")plan.AddRange(new[]{new[]{"16","4","cold"},new[]{"30","4","cold"},new[]{"60","4","cold"},new[]{"60","4","warm"}});else if(what=="fast")plan.AddRange(new[]{new[]{"60","4","cold blind"},new[]{"60","4","cold"},new[]{"60","4","cold blind"},new[]{"60","4","cold"},new[]{"60","4","warm"}});else if(what=="ways")plan.AddRange(new[]{new[]{"22","4","cold"},new[]{"45","4","cold"},new[]{"60","4","cold back"},new[]{"60","4","cold zigzag"},new[]{"60","4","cold turns"}});else if(what=="workers")plan.AddRange(new[]{new[]{"30","1","cold"},new[]{"30","2","cold"},new[]{"30","4","cold"},new[]{"30","6","cold"}});else if(what=="control")plan.AddRange(new[]{new[]{"30","0","cold"},new[]{"30","4","cold"},new[]{"30","0","cold"},new[]{"30","4","cold"}});else if(what=="profile")plan.Add(new[]{"30","4","cold"});else if(what=="spikes")plan.AddRange(new[]{new[]{"30","6","cold","runtime"},new[]{"30","6","cold"},new[]{"30","6","cold","runtime"},new[]{"30","6","cold"}});else if(what=="scaling")plan.AddRange(new[]{1,2,3,4,6}.Select(w=>new[]{"30",w.ToString(),"cold"}));else if(what=="jumps")plan.AddRange(new[]{new[]{"jump","4","cold"}});else if(what=="life")plan.AddRange(new[]{new[]{"jump","4","cold life"}});else throw new ArgumentException(what);
  string error=null;foreach(var p in plan)
  {
   LodWorkers.Runtime=p.Length>3;
   string meshes=Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLodMeshes-v1",InfiniteNativeWorldAdapter.BoundWorldId);if(p[2].StartsWith("cold")){Clean();if(Directory.Exists(meshes))Directory.Delete(meshes,true);}
   if(what=="profile"&&profile!=null)profile(runtimeFile);
   var run=Drive(p[0],int.Parse(p[1]),p[2]+(LodWorkers.Runtime?" (runtime pool)":""),lines);while(true){bool more;try{more=run.MoveNext();}catch(Exception e){error=e.ToString();more=false;}if(!more)break;yield return run.Current;}if(error!=null)break;
  }
  if(what=="profile"&&writeProfile!=null)writeProfile(Path.Combine(root,"client-under-test/profile.txt"));LodWorkers.Runtime=false;Application.targetFrameRate=rate;Set(typeof(StaticBlockLodService),null,"owner",null);Set(typeof(InfiniteNativeWorldAdapter),null,"Current",null);Set(typeof(AdvancedWorldAdapter),null,"Source",null);if(Directory.Exists(folder))Directory.Delete(folder,true);data["runs"]=string.Join("; ",lines.ToArray());if(stacks.Count>0)data["longCalls"]=string.Join("; ",stacks.ToArray());if(error!=null)throw new InvalidOperationException(error);
 }
 private static IEnumerator Drive(string mode,int workers,string cache,List<string> lines)
 {
  const int view=8;bool jump=mode=="jump";double speed=jump?0:double.Parse(mode,CultureInfo.InvariantCulture),x=-6900,z=1856;var settings=LodGraphicsSettings.Preset("Quality");settings.NearDetail=2;settings.Workers=Math.Max(1,workers);settings.AutoWorkers=false;settings.BackgroundGenerationAllowed=true;var go=new GameObject("IWE harness camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.aspect=16f/9;camera.farClipPlane=4000;var planes=new Plane[6];
  bool own=!LodWorkers.Runtime;PlanWork.Threads=LodWorkers.Shared.Limit=workers;if(own){PlanWork.Helper=LodWorkers.Shared.Help;BackgroundWriter.Runner=work=>LodWorkers.Shared.Run(work);}
  var proxies=new StaticBlockProxies();var entries=(IDictionary)Get(typeof(StaticBlockProxies),proxies,"entries");var waiting=(ICollection)Get(typeof(StaticBlockProxies),proxies,"waiting");var type=typeof(StaticBlockProxies);var bytesField=type.GetField("residentBytes",Any);
  var masked=new HashSet<ChunkCoordinate>();HashSet<ChunkCoordinate> native=null;long at=long.MinValue,atZ=0;var all=new List<double>();var other=new List<double>();var upload=new List<double>();var front=new List<double>();int gc=GC.CollectionCount(0),peakWaiting=0,frames=0,jobs=0;long builds0=0;float yaw=90;var clock=Stopwatch.StartNew();double last=0,moved=0,settled=-1;double arrive=-1;bool life=cache.EndsWith("life");var levels=new List<string>();int visits=life?13:7;double limit=life?100:jump?60:36,ride=jump?0:16;int jumps=0;double jumpAt=0;var fill=new List<double>();long memory=0;double gapSince=-1,longestGap=0;var look=new LodLookAhead();var spikes=new List<string>();var kept=new object[200];var objects=new List<double>();double cpu0=Clock(2);long[] gcRide=null;double idleFrom=clock0.Elapsed.TotalSeconds;long idleBytes=Gc()[3];while(clock0.Elapsed.TotalSeconds-idleFrom<2)yield return null;double idleRate=(Gc()[3]-idleBytes)/1048576.0/(clock0.Elapsed.TotalSeconds-idleFrom);clock.Restart();double cpuRide=0,rideBegun=0;int kernel=0;
  while(clock.Elapsed.TotalSeconds<limit)
  {
   double now=clock.Elapsed.TotalSeconds,dt=now-last;last=now;frames++;
   // First the surroundings are completed, then the ride begins, turns the head and stops hard.
   bool riding=!jump&&arrive>=0&&now-arrive<ride;if(riding){double part=(now-arrive)/ride;if(cache.EndsWith("back"))x+=(part>.5?-1:1)*speed*dt;else if(cache.EndsWith("zigzag")){if((int)(part*4)%2==0)x+=speed*dt;else z+=speed*dt;}else x+=speed*dt;moved+=speed*dt;yaw=cache.EndsWith("turns")?((int)((now-arrive)/1.5)%2==0?90:270):part>.7?270:90;}
   Answer(x,z,1100);long chunk=(long)Math.Floor(x/16);long row=(long)Math.Floor(z/16);if(chunk!=at||row!=atZ){at=chunk;atZ=row;native=Loaded(x,z,view);}
   camera.transform.position=new Vector3((float)(x-Origin.position.x),90-Origin.position.y,(float)(z-Origin.position.z));camera.transform.rotation=Quaternion.Euler(8,yaw,0);GeometryUtility.CalculateFrustumPlanes(camera,planes);masked.Clear();foreach(var c in proxies.TerrainReady())if(!native.Contains(c))masked.Add(c);
   long small=Stopwatch.GetTimestamp();for(int i=0;i<200;i++)kept[i]=new object();if(riding)objects.Add(Since(small));
   var mine=Thread_();var gcWas=Gc();if(enter!=null)enter();long t=Stopwatch.GetTimestamp();look.Update(x,z,now,settings.Transition);if(!cache.EndsWith("blind"))proxies.Ahead(look.X,look.Z);proxies.Update(new Vector3i((int)Math.Floor(x),80,(int)Math.Floor(z)),native,masked,camera,planes,settings,0,false,2);double ms=Since(t);if(leave!=null)leave();var after=Thread_();double stopped=(Gc()[0]-gcWas[0])/1e6;
   if(ms>4&&(riding||jump)&&spikes.Count<40)spikes.Add(N(ms,"F1")+"="+N(after.Cpu-mine.Cpu,"F1")+" core+"+N(after.Queue-mine.Queue,"F1")+" queue+"+N(Math.Max(0,ms-(after.Cpu-mine.Cpu)-(after.Queue-mine.Queue)),"F1")+" asleep"+(stopped>0?" (collector "+N(stopped,"F1")+")":"")+" up"+N(proxies.UploadMs,"F1")+" draw"+N(proxies.DrawMs,"F1"));
   bool complete=proxies.Backlog==0&&proxies.PendingJobs==0&&waiting.Count==0&&proxies.TerrainReady().Count>0;
   settings.BackgroundGenerationAllowed=workers>0;if(workers==0&&arrive<0){arrive=now;limit=now+ride;}if(arrive<0&&!jump){if(complete||now>25){arrive=now;limit=now+ride+12;}}
   if(riding&&gcRide==null){if(resetGc!=null){resetGc();clearRows();}gcRide=Gc();cpuRide=Clock(2);rideBegun=now;}if(ms>4&&(riding||jump)&&after.Queue-mine.Queue>ms/2)kernel++;
   if(riding||jump){all.Add(ms);upload.Add(proxies.UploadMs);other.Add(ms-proxies.UploadMs-proxies.DrawMs);peakWaiting=Math.Max(peakWaiting,waiting.Count);jobs=Math.Max(jobs,proxies.PendingJobs);
    // The row right behind the loaded chunks on all four sides, because ways turn and go back: how many are missing at this moment?
    var ready=proxies.TerrainReady();int missing=0;long cz=(long)Math.Floor(z/16);for(int j=-view-1;j<=view+1;j++)for(int i=-view-1;i<=view+1;i+=Math.Abs(j)==view+1?1:2*view+2)if(!ready.Contains(new ChunkCoordinate(at+i,cz+j)))missing++;front.Add(missing);if(missing==0)gapSince=-1;else{if(gapSince<0)gapSince=now;longestGap=Math.Max(longestGap,now-gapSince+dt);}}
   if(!jump&&arrive>=0&&now-arrive>=ride&&settled<0&&complete){settled=now-arrive-ride;break;}
   if(jump&&complete&&now-jumpAt>.5){fill.Add(now-jumpAt);if(jumps==1)memory=(long)bytesField.GetValue(proxies);if(life&&jumps%4==0){GC.Collect();levels.Add("meshes "+Resources.FindObjectsOfTypeAll<Mesh>().Length+" textures "+Resources.FindObjectsOfTypeAll<Texture2D>().Length+" materials "+Resources.FindObjectsOfTypeAll<Material>().Length+" GPU MB "+((long)bytesField.GetValue(proxies)>>20)+" heap MB "+(GC.GetTotalMemory(true)>>20)+" entries "+entries.Count+" threads "+Process.GetCurrentProcess().Threads.Count);}if(++jumps>=visits)break;if(life)settings.NearDetail=jumps%4==1?1:jumps%4==2?3:2;x=jumps%2==1?7420:-6900;z=jumps%2==1?1932:1856;jumpAt=now;}
   yield return null;
  }
  string status=proxies.Status;Func<string,string> of=k=>{int i=status.IndexOf(" "+k+"=",StringComparison.Ordinal);if(i<0)return "?";i+=k.Length+2;int e=status.IndexOf(' ',i);return e<0?status.Substring(i):status.Substring(i,e-i);};
  lines.Add((jump?"jumps":N(speed,"F0")+" m/s")+" workers "+workers+" "+cache+": frames "+all.Count+", update ms "+Shape(all)+", upload ms "+Shape(upload)+", rest ms "+Shape(other)+(jump?", seconds to complete "+string.Join("/",fill.Select(v=>N(v,"F1")).ToArray())+", meshes MB first "+(memory>>20)+" last "+((long)bytesField.GetValue(proxies)>>20):", first fill s "+N(arrive,"F1")+", missing in the front row mean "+N(front.Count==0?0:front.Average())+" max "+N(front.Count==0?0:front.Max(),"F0")+" of 72 in "+N(front.Count==0?0:front.Count(v=>v>0)*100.0/front.Count,"F1")+" % of pictures, longest s "+N(longestGap)+", complete after stop s "+N(settled,"F1"))+", most waiting "+peakWaiting+", most jobs "+jobs+", builds "+of("builds")+", uploads "+of("uploads")+", stale "+of("stale")+", cache hits "+of("meshCacheHits")+"/"+of("meshCacheMisses")+", entries "+entries.Count+", collections "+(GC.CollectionCount(0)-gc)+", abandoned "+of("abandoned")+", early "+of("early")+", selectMs "+of("selectMs")+", drawCalls "+of("drawCalls")+", drawMs "+of("drawMs")+(gcRide==null?"":", collector stopped everything "+(Gc()[1]-gcRide[1])+" times, ms "+N((Gc()[0]-gcRide[0])/1e6,"F0")+", longest "+N(Gc()[2]/1e6,"F1")+", 200 new objects ms "+Shape(objects)+", idle MB/s "+N(idleRate,"F0")+", allocated MB/s "+N((Gc()[3]-gcRide[3])/1048576.0/(clock.Elapsed.TotalSeconds-rideBegun),"F0")+", process cores "+N((Clock(2)-cpuRide)/1000/(clock.Elapsed.TotalSeconds-rideBegun)))+", pictures over 4 ms mostly waiting for a core "+kernel+", heap MB "+(GC.GetTotalMemory(false)>>20)+", incremental "+UnityEngine.Scripting.GarbageCollector.isIncremental+", over 4 ms ["+string.Join(" | ",spikes.ToArray())+"], lastError "+of("lastError"));
  if(rowOf!=null)for(int i=0;i<16;i++){var line=rowOf(i);if(line==IntPtr.Zero)break;stacks.Add(System.Runtime.InteropServices.Marshal.PtrToStringAnsi(line));}if(!jump||life)lines[lines.Count-1]+=", structure "+Structure(entries.Values,native);if(life)lines[lines.Count-1]+=", every fourth stay ["+string.Join(" | ",levels.ToArray())+"]";lines[lines.Count-1]+=", pool "+LodWorkers.Shared.Status+" "+BytePool.Status;proxies.Stop();PlanWork.Helper=null;BackgroundWriter.Runner=null;if(entries.Count!=0||(long)bytesField.GetValue(proxies)!=0)throw new InvalidOperationException("meshes left after the end: "+entries.Count+"/"+bytesField.GetValue(proxies));UnityEngine.Object.Destroy(go);yield return null;
 }
 private static bool SamePixels(Texture2D a,Texture2D b){var p=a.GetPixels32();var q=b.GetPixels32();if(p.Length!=q.Length)return false;for(int i=0;i<p.Length;i++)if(p[i].r!=q[i].r||p[i].g!=q[i].g||p[i].b!=q[i].b||p[i].a!=q[i].a)return false;return true;}
 // What the near meshes consist of: calls by group, materials, and how many calls would be left if areas of 4 x 4 chunks shared one mesh per material.
 private static string Structure(ICollection entries,HashSet<ChunkCoordinate> native)
 {
  var ground=new NearGround();ground.Begin();
  // The pictures shared by chunks of one biome have to hold what each chunk would paint for itself, wherever it is.
  foreach(byte id in new byte[]{1,3,5,8,9})foreach(var c in new[]{new ChunkCoordinate(0,0),new ChunkCoordinate(-7,4),new ChunkCoordinate(431,-116),new ChunkCoordinate(-65537,9999)})
  {
   var biomes=Enumerable.Repeat(id,324).ToArray();if(ground.Shared(biomes)==null)throw new InvalidOperationException("one biome is not shared");var common=((IDictionary)Get(typeof(NearGround),ground,"plain"))[id];var a=NearGround.Mask("a");var b=NearGround.Mask("b");NearGround.Paint(c,biomes,a,b);
   if(!SamePixels(a,(Texture2D)Get(common.GetType(),common,"First"))||!SamePixels(b,(Texture2D)Get(common.GetType(),common,"Second")))throw new InvalidOperationException("shared picture differs, biome "+id);UnityEngine.Object.Destroy(a);UnityEngine.Object.Destroy(b);biomes[200]=(byte)(id+1);if(ground.Shared(biomes)!=null)throw new InvalidOperationException("two biomes share a picture");
  }
int own=0;int chunks=0,calls=0,groundCalls=0,small=0;long triangles=0;var groups=new SortedDictionary<int,int>();var materials=new HashSet<int>();var joined=new HashSet<string>();foreach(var e in entries)
  {
   var pieces=(NearPiece[])Get(e.GetType(),e,"Pieces");var key=(ChunkCoordinate)Get(e.GetType(),e,"Key");if(pieces==null||native.Contains(key))continue;chunks++;if(Get(e.GetType(),e,"First")!=null)own++;foreach(var p in pieces){triangles+=p.Triangles;if(p.Triangles<100)small++;for(int s=0;s<p.Parts;s++){calls++;int n;groups.TryGetValue(p.Group,out n);groups[p.Group]=n+1;var m=ground.Of(p,s);if(m!=null)materials.Add(m.GetInstanceID());if(p.Group==5)groundCalls++;else joined.Add((key.X>>2)+","+(key.Z>>2)+","+p.Group+","+s);}}
  }
  ground.Stop();return "chunks "+chunks+" with pictures of their own "+own+" calls "+calls+" by mesh group "+string.Join("/",groups.Select(g=>g.Key+"="+g.Value).ToArray())+" materials "+materials.Count+" triangles "+triangles+" pieces under 100 triangles "+small+" calls with areas of 4 x 4 "+(groundCalls+joined.Count)+" (ground stays "+groundCalls+")";
 }
 /// <summary>Hand-over of distant tiles, call by call, beside the way of build 5400a2f. Both have to arrive as the same mesh.</summary>
 private static IEnumerator Tiles(AdvancedWorldGenerator source,Dictionary<string,object> data)
 {
  var parts=new Dictionary<string,List<double>>();Action<string,long> add=(n,t)=>{double ms=Since(t);List<double> l;if(!parts.TryGetValue(n,out l))parts.Add(n,l=new List<double>());l.Add(ms);};var set=LodGraphicsSettings.Preset("Quality");int tiles=0,compared=0;long vertices=0;
  foreach(int level in new[]{0,1,2,3,5})for(int k=0;k<4;k++)
  {
   var key=new ProceduralTile((-6248>>7>>level)+k%2,(1856>>7>>level)+k/2,level);var job=Task.Run(()=>{var d=LodTileBuilder.Build(source,key,LodTileStage.Complete,LodTileSettings.Cells(set,key),2,CancellationToken.None);return LodMesher.Build(d,new LodMeshOptions{Error=.3,Switchable=level<2&&LodMesher.CanSwitch(d)},CancellationToken.None);});while(!job.IsCompleted)yield return .01;var made=job.Result;tiles++;bool keep=made.Grid>0;
   foreach(var row in new[]{made.Terrain,made.Water,made.Trees,made.Solids}.Select((m,i)=>new{Mesh=m,Index=i}))
   {
    if(row.Mesh.Indices.Length==0)continue;vertices+=row.Mesh.Vertices;string name=row.Index==0?"ground":row.Index==1?"water":row.Index==2?"trees":"solids";long t=Stopwatch.GetTimestamp();var old=OldUpload(row.Mesh,row.Index==1,keep);add("before "+name,t);add("before all",t);
    t=Stopwatch.GetTimestamp();var pack=LodUpload.Pack(row.Mesh,row.Index==1);add("worker "+name,t);t=Stopwatch.GetTimestamp();var now=ProceduralDistantRenderer.Upload(pack,"harness",true);ProceduralDistantRenderer.Indices(now,pack,pack.Indices,pack.IndexCount);add("now "+name,t);add("now all",t);Compare(old,now,"level "+level+" "+name);compared++;
    t=Stopwatch.GetTimestamp();var sent=ProceduralDistantRenderer.Upload(pack,"harness");add("now without copy",t);UnityEngine.Object.Destroy(sent);
    if(keep){byte[] to=null;var random=new System.Random(level*31+k);for(int i=0;i<12;i++){var hidden=Enumerable.Range(0,made.Grid*made.Grid).Select(q=>random.Next(3)==0).ToArray();var pick=row.Index==0?LodSwitch.Ground(row.Mesh,made.Grid,hidden):LodSwitch.Other(row.Mesh,hidden);var bounds=old.bounds;old.SetTriangles(pick,0,false);old.bounds=bounds;t=Stopwatch.GetTimestamp();int n=LodSwitch.Copy(row.Mesh.Parts,made.Grid,hidden,row.Index==0,pack,ref to);ProceduralDistantRenderer.Indices(now,pack,to,n);add("now switch",t);Compare(old,now,"level "+level+" "+name+" switched");}}
    UnityEngine.Object.Destroy(now);
    if(row.Index==0&&keep){var hidden=new bool[made.Grid*made.Grid];for(int i=0;i<hidden.Length;i+=3){hidden[i]=true;t=Stopwatch.GetTimestamp();var pick=LodSwitch.Ground(made.Terrain,made.Grid,hidden);var b=old.bounds;old.SetTriangles(pick,0,false);old.bounds=b;add("before switch",t);}}
    UnityEngine.Object.Destroy(old);
   }
   var shade=Enumerable.Repeat((byte)200,made.MapSize*made.MapSize).ToArray();foreach(var c in made.Controls){long t=Stopwatch.GetTimestamp();var px=LodShade.Apply(c.Pixels,shade);add("shade map",t);t=Stopwatch.GetTimestamp();var map=new Texture2D(made.MapSize,made.MapSize,TextureFormat.RGBA32,true,true);map.SetPixelData(px,0);map.Apply(true,true);add("map texture",t);UnityEngine.Object.Destroy(map);}
   yield return null;
  }
  data["tiles"]=tiles;data["vertices"]=vertices;data["compared"]=compared;data["times"]=string.Join("; ",parts.OrderBy(p=>p.Key).Select(p=>p.Key+": n "+p.Value.Count+" "+Shape(p.Value)+" sum "+N(p.Value.Sum())).ToArray());
 }
 /// <summary>Real trees and small objects around a driver: every call of StaticObjectLod.Update, with a move of the origin every four seconds as in the game.</summary>
 private static IEnumerator Objects(Dictionary<string,object> data)
 {
  int rate=Application.targetFrameRate;Application.targetFrameRate=60;var origin=Origin.position;var lines=new List<string>();string error=null;
  foreach(double speed in new[]{0.0,30,60})
  {
   var objects=new StaticObjectLod();var settings=LodGraphicsSettings.Preset("Quality");settings.NearDetail=2;settings.Workers=4;settings.BackgroundGenerationAllowed=true;var go=new GameObject("IWE harness camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.aspect=16f/9;camera.farClipPlane=4000;var planes=new Plane[6];
   double x=-3808,z=-2176;long at=long.MinValue;HashSet<ChunkCoordinate> native=null;var usual=new List<double>();var moves=new List<double>();var clusters=(IDictionary)Get(typeof(StaticObjectLod),objects,"clusters");var clock=Stopwatch.StartNew();double last=0,shift=0;int gc=0;bool ride=false;double begun=0;var starts=new List<double>();
   while(clock.Elapsed.TotalSeconds<(ride?begun+14:30))
   {
    double now=clock.Elapsed.TotalSeconds,dt=now-last;last=now;if(!ride&&now>4&&objects.PendingJobs==0&&!objects.WantsSlot){ride=true;begun=now;gc=GC.CollectionCount(0);shift=now;}if(ride)x+=speed*dt;Answer(x,z,1300);long chunk=(long)Math.Floor(x/16);if(chunk!=at){at=chunk;native=Loaded(x,z,8);}
    bool moved=ride&&now-shift>4;if(moved){shift=now;Origin.position=new Vector3((float)(Math.Floor(x/16)*16)+16*(moves.Count%2),0,(float)(Math.Floor(z/16)*16));}
    camera.transform.position=new Vector3((float)(x-Origin.position.x),90-Origin.position.y,(float)(z-Origin.position.z));camera.transform.rotation=Quaternion.Euler(8,90,0);GeometryUtility.CalculateFrustumPlanes(camera,planes);long t=Stopwatch.GetTimestamp();try{objects.Update(new Vector3i((int)Math.Floor(x),80,(int)Math.Floor(z)),native,camera,planes,settings,0);}catch(Exception e){error=e.ToString();break;}double ms=Since(t);if(ride)(moved?moves:usual).Add(ms);yield return null;
   }
   string status=objects.Status;lines.Add(N(speed,"F0")+" m/s: usual pictures ms "+Shape(usual)+" sum "+N(usual.Sum())+", after a move of the origin ms "+Shape(moves)+", clusters "+clusters.Count+", collections "+(GC.CollectionCount(0)-gc)+" | "+System.Text.RegularExpressions.Regex.Match(status," trees=.*? cells=\\d+").Value+System.Text.RegularExpressions.Regex.Match(status," job=.*").Value);objects.Stop();UnityEngine.Object.Destroy(go);if(error!=null)break;
  }
  Origin.position=origin;Application.targetFrameRate=rate;data["runs"]=string.Join("; ",lines.ToArray());if(error!=null)throw new InvalidOperationException(error);
 }
 private static void Compare(Mesh a,Mesh b,string where)
 {
  Func<Mesh,string> layout=m=>m.indexFormat+" "+m.subMeshCount+" "+string.Join(" ",m.GetVertexAttributes().Select(v=>v.ToString()).ToArray());if(layout(a)!=layout(b))throw new InvalidOperationException(where+": "+layout(a)+" became "+layout(b));
  if(!a.vertices.SequenceEqual(b.vertices)||!a.normals.SequenceEqual(b.normals)||!a.uv.SequenceEqual(b.uv)||!a.tangents.SequenceEqual(b.tangents)||!a.triangles.SequenceEqual(b.triangles))throw new InvalidOperationException(where+": another mesh arrives");
  if((a.bounds.min-b.bounds.min).magnitude>.001||(a.bounds.max-b.bounds.max).magnitude>.001)throw new InvalidOperationException(where+": bounds "+a.bounds+" became "+b.bounds);
 }
 private static Mesh OldUpload(LodMesh data,bool tangents,bool keep)
 {
  int n=data.Vertices;var positions=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];for(int i=0;i<n;i++){positions[i]=new Vector3(data.Positions[i*3],data.Positions[i*3+1],data.Positions[i*3+2]);normals[i]=new Vector3(data.Normals[i*3],data.Normals[i*3+1],data.Normals[i*3+2]);uv[i]=new Vector2(data.Uv[i*2],data.Uv[i*2+1]);}
  var mesh=new Mesh{indexFormat=n>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};mesh.vertices=positions;mesh.normals=normals;mesh.uv=uv;if(tangents){var t=new Vector4[n];for(int i=0;i<n;i++)t[i]=new Vector4(1,0,0,-1);mesh.tangents=t;}mesh.triangles=data.Indices;mesh.RecalculateBounds();return mesh;
 }
}
