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
 private static string folder;private static Type serverPrefabs;
 /// <summary>The client library knows nothing of this world yet. It gets the generator of the server and an empty store of its own.</summary>
 private static void Bind(AdvancedWorldGenerator source,IweWorldDefinition definition,string root)
 {
  folder=Path.Combine(root,"client-harness");if(Directory.Exists(folder))Directory.Delete(folder,true);Directory.CreateDirectory(folder);Set(typeof(AdvancedWorldAdapter),null,"Source",source);
  // The game reads prefabs for one thread at a time. Both copies of the class have to share the lock.
  var prefabs=typeof(InfiniteNativeWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment.NativePrefabs",true);Set(prefabs,null,"gate",Get(serverPrefabs,null,"gate"));
  var adapter=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InfiniteNativeWorldAdapter));Set(typeof(InfiniteNativeWorldAdapter),adapter,"definition",definition);Set(typeof(InfiniteNativeWorldAdapter),adapter,"owner",GameManager.Instance.World);Set(typeof(InfiniteNativeWorldAdapter),null,"Current",adapter);Set(typeof(StaticBlockLodService),null,"owner",GameManager.Instance.World);Clean();
 }
 private static int stores;
 private static void Clean(){((BackgroundWriter)Get(typeof(StaticBlockLodService),null,"writer")).Drain(5000);((SnapshotMemory)Get(typeof(StaticBlockLodService),null,"memory")).Clear();Set(typeof(StaticBlockLodService),null,"store",new StaticSnapshotStore(Path.Combine(folder,"blocks"+stores++),"harness","harness"));}
 // What a server without saved changes answers.
 private static void Answer(double x,double z,int reach)
 {
  var all=(Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>>)Get(typeof(StaticBlockLodService),null,"manifests");long tx=(long)Math.Floor(x/128),tz=(long)Math.Floor(z/128);int r=reach/128+1;lock(Get(typeof(StaticBlockLodService),null,"gate"))for(long j=-r;j<=r;j++)for(long i=-r;i<=r;i++){var k=new ProceduralTile(tx+i,tz+j,0);if(!all.ContainsKey(k))all.Add(k,new Dictionary<ChunkCoordinate,long>());}
 }
 private static HashSet<ChunkCoordinate> Loaded(double x,double z,int view){var s=new HashSet<ChunkCoordinate>();long cx=(long)Math.Floor(x/16),cz=(long)Math.Floor(z/16);for(int j=-view;j<=view;j++)for(int i=-view;i<=view;i++)s.Add(new ChunkCoordinate(cx+i,cz+j));return s;}
 public static IEnumerator Run(string what,Dictionary<string,object> data,AdvancedWorldGenerator source,IweWorldDefinition definition,string root,Type prefabs)
 {
  serverPrefabs=prefabs;Bind(source,definition,root);if(what=="tiles"||what=="objects"){var tiles=what=="tiles"?Tiles(source,data):Objects(data);while(tiles.MoveNext())yield return tiles.Current;yield break;}
  int rate=Application.targetFrameRate;Application.targetFrameRate=60;var lines=new List<string>();var plan=new List<string[]>();
  // speed, workers, cache
  if(what=="drive")plan.AddRange(new[]{new[]{"16","4","cold"},new[]{"30","4","cold"},new[]{"60","4","cold"},new[]{"60","4","warm"}});else if(what=="workers")plan.AddRange(new[]{new[]{"30","1","cold"},new[]{"30","2","cold"},new[]{"30","4","cold"},new[]{"30","6","cold"}});else if(what=="jumps")plan.AddRange(new[]{new[]{"jump","4","cold"}});else throw new ArgumentException(what);
  string error=null;foreach(var p in plan)
  {
   string meshes=Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLodMeshes-v1",InfiniteNativeWorldAdapter.BoundWorldId);if(p[2]=="cold"){Clean();if(Directory.Exists(meshes))Directory.Delete(meshes,true);}
   var run=Drive(p[0],int.Parse(p[1]),p[2],lines);while(true){bool more;try{more=run.MoveNext();}catch(Exception e){error=e.ToString();more=false;}if(!more)break;yield return run.Current;}if(error!=null)break;
  }
  Application.targetFrameRate=rate;Set(typeof(StaticBlockLodService),null,"owner",null);Set(typeof(InfiniteNativeWorldAdapter),null,"Current",null);Set(typeof(AdvancedWorldAdapter),null,"Source",null);if(Directory.Exists(folder))Directory.Delete(folder,true);data["runs"]=string.Join("; ",lines.ToArray());if(error!=null)throw new InvalidOperationException(error);
 }
 private static IEnumerator Drive(string mode,int workers,string cache,List<string> lines)
 {
  const int view=8;bool jump=mode=="jump";double speed=jump?0:double.Parse(mode,CultureInfo.InvariantCulture),x=-6900,z=1856;var settings=LodGraphicsSettings.Preset("Quality");settings.NearDetail=2;settings.Workers=workers;settings.AutoWorkers=false;settings.BackgroundGenerationAllowed=true;var go=new GameObject("IWE harness camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.aspect=16f/9;camera.farClipPlane=4000;var planes=new Plane[6];
  var proxies=new StaticBlockProxies();var entries=(IDictionary)Get(typeof(StaticBlockProxies),proxies,"entries");var waiting=(ICollection)Get(typeof(StaticBlockProxies),proxies,"waiting");var type=typeof(StaticBlockProxies);var bytesField=type.GetField("residentBytes",Any);
  var masked=new HashSet<ChunkCoordinate>();HashSet<ChunkCoordinate> native=null;long at=long.MinValue;var all=new List<double>();var other=new List<double>();var upload=new List<double>();var front=new List<double>();int gc=GC.CollectionCount(0),peakWaiting=0,frames=0,jobs=0;long builds0=0;float yaw=90;var clock=Stopwatch.StartNew();double last=0,moved=0,settled=-1;double arrive=-1;double limit=jump?60:36,ride=jump?0:22;int jumps=0;double jumpAt=0;var fill=new List<double>();long memory=0;
  while(clock.Elapsed.TotalSeconds<limit)
  {
   double now=clock.Elapsed.TotalSeconds,dt=now-last;last=now;frames++;
   // First the surroundings are completed, then the ride begins, turns the head and stops hard.
   bool riding=!jump&&arrive>=0&&now-arrive<ride;if(riding){x+=speed*dt;moved+=speed*dt;yaw=now-arrive>ride*.7?270:90;}
   Answer(x,z,1100);long chunk=(long)Math.Floor(x/16);if(chunk!=at){at=chunk;native=Loaded(x,z,view);}
   camera.transform.position=new Vector3((float)(x-Origin.position.x),90-Origin.position.y,(float)(z-Origin.position.z));camera.transform.rotation=Quaternion.Euler(8,yaw,0);GeometryUtility.CalculateFrustumPlanes(camera,planes);masked.Clear();foreach(var c in proxies.TerrainReady())if(!native.Contains(c))masked.Add(c);
   long t=Stopwatch.GetTimestamp();proxies.Update(new Vector3i((int)Math.Floor(x),80,(int)Math.Floor(z)),native,masked,camera,planes,settings,0,false,2);double ms=Since(t);
   bool complete=proxies.Backlog==0&&proxies.PendingJobs==0&&waiting.Count==0&&proxies.TerrainReady().Count>0;
   if(arrive<0&&!jump){if(complete||now>25){arrive=now;limit=now+ride+12;}}
   if(riding||jump){all.Add(ms);upload.Add(proxies.UploadMs);other.Add(ms-proxies.UploadMs-proxies.DrawMs);peakWaiting=Math.Max(peakWaiting,waiting.Count);jobs=Math.Max(jobs,proxies.PendingJobs);
    // The row right behind the loaded chunks, where the driver is heading: how many are missing at this moment?
    var ready=proxies.TerrainReady();int missing=0;for(int j=-view-1;j<=view+1;j++)if(!ready.Contains(new ChunkCoordinate(at+view+1,(long)Math.Floor(z/16)+j)))missing++;front.Add(missing);}
   if(!jump&&arrive>=0&&!riding&&settled<0&&complete)settled=now-arrive-ride;
   if(jump&&complete&&now-jumpAt>.5){fill.Add(now-jumpAt);if(jumps==1)memory=(long)bytesField.GetValue(proxies);if(++jumps>=7)break;x=jumps%2==1?7420:-6900;z=jumps%2==1?1932:1856;jumpAt=now;}
   yield return null;
  }
  string status=proxies.Status;Func<string,string> of=k=>{int i=status.IndexOf(" "+k+"=",StringComparison.Ordinal);if(i<0)return "?";i+=k.Length+2;int e=status.IndexOf(' ',i);return e<0?status.Substring(i):status.Substring(i,e-i);};
  lines.Add((jump?"jumps":N(speed,"F0")+" m/s")+" workers "+workers+" "+cache+": frames "+all.Count+", update ms "+Shape(all)+", upload ms "+Shape(upload)+", rest ms "+Shape(other)+(jump?", seconds to complete "+string.Join("/",fill.Select(v=>N(v,"F1")).ToArray())+", meshes MB first "+(memory>>20)+" last "+((long)bytesField.GetValue(proxies)>>20):", first fill s "+N(arrive,"F1")+", missing in the front row mean "+N(front.Count==0?0:front.Average())+" max "+N(front.Count==0?0:front.Max(),"F0")+" of 19, complete after stop s "+N(settled,"F1"))+", most waiting "+peakWaiting+", most jobs "+jobs+", builds "+of("builds")+", uploads "+of("uploads")+", stale "+of("stale")+", cache hits "+of("meshCacheHits")+"/"+of("meshCacheMisses")+", entries "+entries.Count+", collections "+(GC.CollectionCount(0)-gc)+", drawCalls "+of("drawCalls")+", drawMs "+of("drawMs")+", lastError "+of("lastError"));
  proxies.Stop();if(entries.Count!=0||(long)bytesField.GetValue(proxies)!=0)throw new InvalidOperationException("meshes left after the end: "+entries.Count+"/"+bytesField.GetValue(proxies));UnityEngine.Object.Destroy(go);yield return null;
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
