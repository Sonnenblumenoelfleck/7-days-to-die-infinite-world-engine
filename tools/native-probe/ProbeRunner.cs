// Development only: runs inside the real dedicated server of an isolated test folder. Never part of a package.
// A chunk interest point stands in for a player. No player, client or network peer is created, and nothing here proves what a player sees.
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Text;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe:IModApi
{
 private const string Actor="native-server-probe";
 private string root,report;private readonly Queue<KeyValuePair<string,Func<IEnumerator>>> work=new Queue<KeyValuePair<string,Func<IEnumerator>>>();private readonly Stack<IEnumerator> running=new Stack<IEnumerator>();private string name;private bool ended;private Stopwatch clock;private DateTime waitUntil;
 private readonly List<double> frames=new List<double>();private readonly Stopwatch frame=new Stopwatch();private readonly Dictionary<string,object> data=new Dictionary<string,object>();private int gc0,gc1,gc2;
 public void InitMod(Mod mod)
 {
  root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");report=Environment.GetEnvironmentVariable("IWE_NATIVE_PROBE_REPORT");
  if(Environment.GetEnvironmentVariable("IWE_ISOLATED_TEST_COMPONENTS")!="1"||root==null||report==null||Environment.GetEnvironmentVariable("IWE_AUTOMATION_ROOT")!=root||!File.Exists(Path.Combine(root,".iwe-benchmark-environment"))||!File.Exists(Path.Combine(root,".iwe-test-environment")))throw new InvalidOperationException("Explicit isolated native test required");
  var all=new Dictionary<string,Func<IEnumerator>>{{"streaming",Streaming},{"features",Features},{"storage",Storage},{"traders",Traders},{"gameplay",Gameplay},{"seasons",SeasonsProbe},{"foliage",Foliage},{"grow-light",GrowLight},{"grow-frost",GrowFrost},{"moon",MoonProbe},{"water",WaterProbe},{"extreme",ExtremeProbe},{"still",Still},{"grow-progress",GrowProgress},{"seeds",SeedsProbe},{"farm-biomes",FarmBiomes},{"farm-house",FarmHouse},{"farm-year",FarmYear},{"farm-many",FarmMany},{"climate-shapes",ClimateShapes},{"climate-light",ClimateLight},{"climate-heat",ClimateHeat},{"climate-body",ClimateBody},{"equipment",Equipment},{"treasure",Treasure},{"visual",Visual},{"distance",Distance},{"meshes",Meshes},{"load",Load},{"mesh-files",MeshFiles},{"performance",()=>Performance(null)},{"performance-calls",DrawCosts},{"performance-client-tiles",()=>Client("tiles")},{"performance-client-objects",()=>Client("objects")},{"performance-client-drive",()=>Client("drive")},{"performance-client-workers",()=>Client("workers")},{"performance-client-scaling",()=>Client("scaling")},{"performance-client-control",()=>Client("control")},{"performance-client-fast",()=>Client("fast")},{"performance-client-ways",()=>Client("ways")},{"performance-client-profile",()=>Client("profile")},{"performance-client-spikes",()=>Client("spikes")},{"performance-client-jumps",()=>Client("jumps")},{"performance-client-life",()=>Client("life")},{"performance-halves",Halves},{"performance-industrial",()=>Performance("industrial")},{"performance-stairs",()=>Performance("stairs")},{"performance-forest",()=>Performance("forest")}};
  string wanted=Environment.GetEnvironmentVariable("IWE_NATIVE_PROBES")??"";foreach(string n in wanted=="all"?all.Keys.Where(n=>!n.StartsWith("performance")).ToArray():wanted.Split(',')){if(!all.ContainsKey(n))throw new InvalidOperationException("Unknown probe "+n);work.Enqueue(new KeyValuePair<string,Func<IEnumerator>>(n,all[n]));}
  if(Environment.GetEnvironmentVariable("IWE_NATIVE_TIMING")=="1")MainThreadProbe.Install();ModEvents.UnityUpdate.RegisterHandler(Update);
 }
 private static World World{get{return GameManager.Instance.World;}}private static AdvancedWorldGenerator Source{get{return AdvancedWorldAdapter.Source;}}private static IweInfiniteWorld Model{get{return InfiniteNativeWorldAdapter.Current.Model;}}
 private void Update(ref ModEvents.SUnityUpdateData unused)
 {
  if(ended)return;StallWatch.Beat();if(frame.IsRunning)frames.Add(frame.Elapsed.TotalMilliseconds);frame.Restart();
  if(GameManager.Instance==null||World==null||Source==null||InfiniteNativeWorldAdapter.Current==null||Model==null||DateTime.UtcNow<waitUntil)return;
  try
  {
   if(running.Count==0)
   {
    if(work.Count==0){ended=true;StallWatch.End();Model.RemoveActor(Actor);Write("all",true,null);return;}
    var next=work.Dequeue();name=next.Key;data.Clear();frames.Clear();gc0=GC.CollectionCount(0);gc1=GC.CollectionCount(1);gc2=GC.CollectionCount(2);clock=Stopwatch.StartNew();running.Push(next.Value());
   }
   var step=running.Peek();if(step.MoveNext()){if(step.Current is IEnumerator)running.Push((IEnumerator)step.Current);else if(step.Current is double)waitUntil=DateTime.UtcNow.AddSeconds((double)step.Current);return;}
   running.Pop();if(running.Count==0){Measured();Write(name,true,null);}
  }
  catch(Exception e){running.Clear();UnityEngine.Debug.Log("NATIVE_PROBE_FAILED "+name+" "+e);Model.RemoveActor(Actor);Write(name,false,e.GetType().Name+": "+e.Message+(e is InvalidOperationException?"":" "+e.StackTrace));}
 }
 private void Measured(){string slow=MainThreadProbe.Take();if(slow!="")data["slowMainThread"]=slow;if(frames.Count==0)return;var f=frames.OrderBy(v=>v).ToArray();data["frames"]=f.Length;data["frameP50"]=Math.Round(f[f.Length/2],2);data["frameP95"]=Math.Round(f[f.Length*95/100],2);data["frameP99"]=Math.Round(f[f.Length*99/100],2);data["frameMax"]=Math.Round(f[f.Length-1],2);data["frameMaxAtSecond"]=Math.Round(frames.Take(frames.IndexOf(f[f.Length-1])).Sum()/1000,1);data["gc"]=(GC.CollectionCount(0)-gc0)+"/"+(GC.CollectionCount(1)-gc1)+"/"+(GC.CollectionCount(2)-gc2);data["managedMB"]=GC.GetTotalMemory(false)>>20;}
 private static string Quote(string s){return "\""+(s??"").Replace("\\","\\\\").Replace("\"","'").Replace("\n"," ").Replace("\r"," ").Replace("\t"," ")+"\"";}
 private static string Json(object v){if(v==null)return "null";if(v is bool)return (bool)v?"true":"false";if(v is string)return Quote((string)v);if(v is double||v is float||v is int||v is long||v is byte)return Convert.ToString(v,CultureInfo.InvariantCulture);return Quote(v.ToString());}
 private void Write(string probe,bool ok,string error)
 {
  var b=new StringBuilder("{\"probe\":").Append(Quote(probe)).Append(",\"ok\":").Append(ok?"true":"false").Append(",\"error\":").Append(Json(error)).Append(",\"ms\":").Append(clock==null?0:clock.ElapsedMilliseconds).Append(",\"data\":{").Append(string.Join(",",data.Select(d=>Quote(d.Key)+":"+Json(d.Value)).ToArray())).Append("}}\n");
  File.AppendAllText(report,b.ToString());data.Clear();
 }
 private static void Require(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
 private static Chunk ChunkOf(long x,long z){return World.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)CoordinateConverter.FloorDivide(x,16),(int)CoordinateConverter.FloorDivide(z,16)));}
 /// <summary>Why the game does or does not let entities act here: it needs the collision mesh of the chunk, which it builds from finished, lit neighbours.</summary>
 private static string Ground(Entity e)
 {
  var m=World.m_ChunkManager;var c=ChunkOf((long)Math.Floor(e.position.x),(long)Math.Floor(e.position.z));if(c==null)return "no chunk";var near=new Chunk[8];bool all=World.ChunkCache.GetNeighborChunks(c,near);
  return "chunk "+c.X+","+c.Z+" collision="+c.IsCollisionMeshGenerated+" entities="+c.hasEntities+" needsLight="+c.NeedsLightCalculation+" needsMesh="+c.NeedsRegeneration+" needsCopy="+c.NeedsCopying+" needsDecoration="+c.NeedsDecoration+" locked="+c.IsLocked+" mesh="+c.HasMeshLayer()+" watched="+m.m_CollisionChunkPositions.Contains(c.Key)+" neighbours="+all+" unlit="+near.Count(n=>n==null||n.NeedsLightCalculation)+" undecorated="+near.Count(n=>n==null||n.NeedsDecoration)+" freeObjects="+m.m_FreeChunkGameObjects.Count+" shown="+World.ChunkCache.DisplayedChunkGameObjects.Count+" watchedAll="+m.m_CollisionChunkPositions.list.Count+" observers="+m.m_ObservedEntities.Count;
 }
 /// <summary>
 /// The game lights two chunks per player and round (ChunkManager.task_Lighting), so none on an empty server. Without light it builds no collision mesh, and
 /// without that no entity may act. This does the same steps with the functions of the game for the chunks around one place. The mesh, its collider and everything
 /// that entities do afterwards is the work of the game alone. Reported as "lightedByProbe".
 /// </summary>
 private IEnumerator Light(Vector3 at,int radius=2)
 {
  var cache=World.ChunkCache;var manager=World.m_ChunkManager;int cx=World.toChunkXZ((int)Math.Floor(at.x)),cz=World.toChunkXZ((int)Math.Floor(at.z)),lit=0;var near=new Chunk[8];var end=DateTime.UtcNow.AddSeconds(60);
  var open=new List<long>();for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++)open.Add(WorldChunkCache.MakeChunkKey(cx+x,cz+z));
  while(open.Count>0)
  {
   Require(DateTime.UtcNow<end,open.Count+" chunks could not be lit around "+at);
   foreach(long key in open.ToArray())
   {
    var c=cache.GetChunkSync(key);if(c!=null&&!c.NeedsLightCalculation){open.Remove(key);continue;}if(c==null||c.NeedsDecoration||c.IsLocked)continue;
    c.EnterWriteLock();if(c.IsLocked){c.ExitWriteLock();continue;}c.InProgressLighting=true;c.ExitWriteLock();
    if(!cache.GetNeighborChunks(c,near)||!Chunk.IsNeighbourChunksDecorated(near)||!manager.lockLightingInProgress(near)){c.InProgressLighting=false;continue;}
    cache.LightChunk(c,near);c.InProgressLighting=false;c.NeedsLightCalculation=false;c.NeedsRegeneration=true;foreach(var n in near)n.InProgressLighting=false;open.Remove(key);lit++;yield return .001;
   }
   yield return .05;
  }
  object before;data.TryGetValue("lightedByProbe",out before);data["lightedByProbe"]=lit+(before==null?0:(int)before);
 }
 /// <summary>Lights the surroundings and waits until the game lets the entity act.</summary>
 private IEnumerator Act(Entity e){yield return Light(e.position);var began=Stopwatch.StartNew();while(!e.CanUpdateEntity()){Require(began.ElapsedMilliseconds<60000,"the game does not let "+EntityClass.GetEntityClassName(e.entityClass)+" act: "+Ground(e));yield return .1;}data["actsAfterMs"]=(int)began.ElapsedMilliseconds;}
 /// <summary>Waits until the game has really generated or loaded the surroundings of a place.</summary>
 private ChunkManager.ChunkObserver observer;private readonly List<string> around=new List<string>();
 /// <summary>Waits until 5 x 5 chunks are usable. An actor gets 7 x 7, of which the outer row is never finished. More: four further actors, 9 x 9.</summary>
 /// <summary>The plan for the comparisons of this probe, on a worker. Stored chunks load without a plan, and planning here would stop the game thread for seconds.</summary>
 private IEnumerator Known(long x,long z){long cx=CoordinateConverter.FloorDivide(x,16)*16,cz=CoordinateConverter.FloorDivide(z,16)*16;var t=System.Threading.Tasks.Task.Run(()=>{for(int j=0;j<16;j++)for(int i=0;i<16;i++){Source.Column(cx+i,cz+j);Source.Hydrology.Sample(cx+i,cz+j);}});while(!t.IsCompleted)yield return .02;t.Wait();}
 private IEnumerator Go(long x,long z,int radius=2,double limit=90)
 {
  foreach(string a in around)Model.RemoveActor(a);around.Clear();var places=new List<WorldPosition>{new WorldPosition(x,z)};Model.SetActor(Actor,places[0]);
  // The game unloads chunks only while somebody watches the world. This is its own class for that, without a player or client behind it.
  var eye=new Vector3(x,World.GetHeight((int)x,(int)z),z);if(observer==null)observer=World.m_ChunkManager.AddChunkObserver(eye,false,4,-1);else observer.SetPosition(eye);
  if(radius>2)foreach(int dx in new[]{-32,32})foreach(int dz in new[]{-32,32}){var p=new WorldPosition(x+dx,z+dz);string name=Actor+places.Count;Model.SetActor(name,p);around.Add(name);places.Add(p);}
  var end=DateTime.UtcNow.AddSeconds(limit);while(!places.All(p=>Model.NeighborhoodReady(IweInfiniteWorld.ChunkAt(p),2))){Require(DateTime.UtcNow<end,"chunks not ready within "+limit+" s at "+x+","+z);yield return .02;}
 }
}
