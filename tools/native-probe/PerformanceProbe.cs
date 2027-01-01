// Development only, see ProbeRunner.cs. Runs only when asked for by name: performance, or one place with performance-industrial, -stairs, -forest.
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Reflection;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 /// <summary>Samples of the stages of the first distant level. Written to performance.csv next to the log.</summary>
 private sealed class Samples
 {
  private readonly Dictionary<string,List<double>> rows=new Dictionary<string,List<double>>();private readonly List<string> order=new List<string>();
  public void Add(string stage,double ms){lock(rows){List<double> l;if(!rows.TryGetValue(stage,out l)){rows.Add(stage,l=new List<double>());order.Add(stage);}l.Add(ms);}}
  public T Time<T>(string stage,Func<T> body){long t=Stopwatch.GetTimestamp();var r=body();Add(stage,Since(t));return r;}
  public static double Since(long t){return (Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency;}
  private static string N(double v){return v.ToString("F3",CultureInfo.InvariantCulture);}
  public static double At(double[] sorted,double part){return sorted[Math.Min(sorted.Length-1,(int)Math.Ceiling(sorted.Length*part)-1)];}
  public IEnumerable<string> Lines(string prefix){lock(rows)return order.Select(k=>{var a=rows[k].OrderBy(v=>v).ToArray();return prefix+","+k+","+a.Length+","+N(At(a,.5))+","+N(At(a,.95))+","+N(At(a,.99))+","+N(a[a.Length-1])+","+N(a.Sum());}).ToArray();}
 }
 /// <summary>Longest time in which a thread that only sleeps does not run: pauses of the whole process, above all of the garbage collector.</summary>
 private sealed class Pulse:IDisposable
 {
  private volatile bool stop;private readonly Thread thread;public double Longest,Sum;public int Pauses;
  public Pulse(){thread=new Thread(()=>{var t=Stopwatch.StartNew();double last=0;while(!stop){Thread.Sleep(1);double now=t.Elapsed.TotalMilliseconds,gap=now-last;last=now;if(gap>6){Pauses++;Sum+=gap;}Longest=Math.Max(Longest,gap);}}){IsBackground=true,Priority=System.Threading.ThreadPriority.Highest};thread.Start();}
  public void Dispose(){stop=true;thread.Join();}
 }
 private static object Static(Type t,string field){return t.GetField(field,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).GetValue(null);}
 /// <summary>Forgets the block data of planned chunks in memory and, for a cold start, on the disk of this test world.</summary>
 private static void Forget(bool disk)
 {
  var t=typeof(StaticBlockLodService);((BackgroundWriter)Static(t,"writer")).Drain(10000);lock(Static(t,"gate"))((SnapshotMemory)Static(t,"memory")).Clear();
  if(!disk)return;var store=Static(t,"store");string folder=(string)typeof(StaticSnapshotStore).GetField("root",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(store);
  foreach(var f in Directory.GetFiles(folder,"*.blocks*"))File.Delete(f);typeof(StaticSnapshotStore).GetField("total",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(store,-1L);
 }
 private static void Put(BinaryWriter w,Vector2[] a){w.Write(a.Length);foreach(var v in a){w.Write(v.x);w.Write(v.y);}}
 private static void Put(BinaryWriter w,Vector3[] a){w.Write(a.Length);foreach(var v in a){w.Write(v.x);w.Write(v.y);w.Write(v.z);}}
 // Every number of a mesh in full precision, in the order of the builds before the work on speed: their hashes are the reference (docs/PERFORMANCE.md).
 private static void Put(BinaryWriter w,NearMesh m)
 {
  w.Write((byte)m.Group);Put(w,m.Vertices);Put(w,m.Normals);w.Write(m.Tangents.Length);foreach(var t in m.Tangents){w.Write(t.x);w.Write(t.y);w.Write(t.z);w.Write(t.w);}w.Write(m.Colors.Length);foreach(var c in m.Colors){w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);}Put(w,m.Uv);Put(w,m.Uv2);Put(w,m.Uv3);Put(w,m.Uv4);
  w.Write(m.Triangles.Length);foreach(var t in m.Triangles){w.Write(t.Length);foreach(int i in t)w.Write(i);}w.Write(m.Textures.Length);foreach(int t in m.Textures)w.Write(t);
 }
 private static bool Same(PackedMesh a,PackedMesh b){return a.Group==b.Group&&a.Count==b.Count&&a.Parts==b.Parts&&a.VertexBytes==b.VertexBytes&&a.IndexBytes==b.IndexBytes&&a.Vertices.Take(a.VertexBytes).SequenceEqual(b.Vertices.Take(b.VertexBytes))&&a.Indices.Take(a.IndexBytes).SequenceEqual(b.Indices.Take(b.IndexBytes))&&a.Lengths.SequenceEqual(b.Lengths)&&a.Textures.SequenceEqual(b.Textures)&&a.Bounds==b.Bounds&&a.PartBounds.SequenceEqual(b.PartBounds)&&a.Density.SequenceEqual(b.Density);}
 /// <summary>The conversion to half numbers inside Unity against PackedMesh.Half: all kinds of numbers, in every place of a vertex.</summary>
 private IEnumerator Halves()
 {
  var random=new System.Random(5);const int n=60000;var t=new Vector4[n];Func<int,float> bits=b=>BitConverter.ToSingle(BitConverter.GetBytes(b),0);
  Func<int,float> value=i=>{switch(i%8){case 0:return (float)(random.NextDouble()*2-1);case 1:return (float)(random.NextDouble()*600);case 2:return bits(((random.Next(30)+113)<<23)|(random.Next(1024)<<13)|0x1000);case 3:return -bits(((random.Next(30)+113)<<23)|(random.Next(1024)<<13)|0x1000);case 4:return (float)(random.NextDouble()*1e-4);case 5:return random.Next(4)==0?bits(((random.Next(14)+102)<<23)|(random.Next(4)<<21)):bits(random.Next(0x38800000));case 6:return bits(((random.Next(12)+101)<<23)|random.Next(0x800000));default:return random.Next(-4,5)*.5f;}};
  for(int i=0;i<n;i++)t[i]=new Vector4(value(i),value(i+1),value(i+2),value(i+3));var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt16};mesh.vertices=new Vector3[n];mesh.normals=Enumerable.Repeat(Vector3.up,n).ToArray();mesh.tangents=t;GameUtils.SetMeshVertexAttributes(mesh,false);
  int wrong=0;var first=new List<string>();var kinds=new SortedDictionary<string,int>();using(var d=Mesh.AcquireReadOnlyMeshData(mesh))
  {
   var raw=d[0].GetVertexData<ushort>(0).ToArray();int stride=raw.Length/n,at=d[0].GetVertexAttributeOffset(UnityEngine.Rendering.VertexAttribute.Tangent)/2;data["layout"]=string.Join("|",mesh.GetVertexAttributes().Select(v=>v.ToString()).ToArray());
   for(int i=0;i<n;i++)for(int k=0;k<4;k++){int f=BitConverter.ToInt32(BitConverter.GetBytes(t[i][k]),0);ushort unity=raw[i*stride+at+k],own=PackedMesh.Half(t[i][k]),mathf=Mathf.FloatToHalf(t[i][k]);string kind="exponent "+((f>>23&255)-127<-14?"small":"normal")+" tie="+((f&0x1FFF)==0x1000)+" mesh-own="+(unity-own)+" mathf-own="+(mathf-own);int c;kinds.TryGetValue(kind,out c);kinds[kind]=c+1;if(unity!=own){wrong++;if(first.Count<20)first.Add(f.ToString("X8")+" mesh="+unity.ToString("X4")+" own="+own.ToString("X4"));}}
  }
  UnityEngine.Object.Destroy(mesh);data["kinds"]=string.Join("; ",kinds.Select(k=>k.Key+": "+k.Value).ToArray());data["first"]=string.Join("; ",first.ToArray());data["differ"]=wrong;yield return null;Require(wrong==0,"half numbers differ: "+wrong);
 }
 /// <summary>The files of finished meshes: right after a restart, never damaged, never those of other blocks or another level, within their limits.</summary>
 private IEnumerator MeshFiles()
 {
  string folder=Path.Combine(root,"mesh-files-test");if(Directory.Exists(folder))Directory.Delete(folder,true);var random=new System.Random(11);
  Func<int,int,PackedMesh[]> make=(seed,n)=>{var r=new System.Random(seed);Func<float> f=()=>(float)(r.NextDouble()*32-16);var m=new NearMesh{Group=seed%2==0?0:5,Vertices=new Vector3[n],Normals=new Vector3[n],Tangents=new Vector4[n],Colors=new Color[n],Uv=new Vector2[n],Uv2=new Vector2[0],Uv3=new Vector2[n],Uv4=new Vector2[0],Textures=seed%2==0?new int[0]:new[]{3,7,5001}};for(int i=0;i<n;i++){m.Vertices[i]=new Vector3(f(),f(),f());m.Normals[i]=Vector3.up;m.Tangents[i]=new Vector4(1,0,0,-1);m.Colors[i]=new Color(f(),f(),f(),1);m.Uv[i]=new Vector2(f(),f());m.Uv3[i]=new Vector2(f(),f());}m.Triangles=Enumerable.Range(0,seed%2==0?1:3).Select(k=>Enumerable.Range(0,300).Select(i=>r.Next(n)).ToArray()).ToArray();return new[]{PackedMesh.From(m)};};
  var work=Task.Run(()=>
  {
   var biomes=new byte[324];random.NextBytes(biomes);byte[] back;var cache=new StaticMeshCache(folder);string key=cache.Key("1:2:g/",1);var small=make(1,500);Require(small[0].Lengths.Length==2&&small[0].TriangleCount==300,"parts of the ground are not joined by material");
   foreach(int n in new[]{3,500,65535,65536,70000}){var some=make(2,n);cache.Write(cache.Key("n"+n,1),some,biomes);Require(cache.Drain(20000),"not written");var got=new StaticMeshCache(folder).Read(cache.Key("n"+n,1),out back);Require(got!=null&&got.Length==1&&Same(got[0],some[0])&&back.SequenceEqual(biomes),"mesh of "+n+" vertices changes on the disk");}
   Require(cache.Read(key,out back)==null&&cache.Read(cache.Key("n500",2),out back)==null&&cache.Read(cache.Key("n501",1),out back)==null,"another level or other blocks find a mesh");cache.Write(key,small,biomes);cache.Drain(20000);string file=Path.Combine(folder,key+".mesh4");var good=File.ReadAllBytes(file);
   int found=0;for(int i=0;i<200;i++){var hurt=(byte[])good.Clone();hurt[random.Next(hurt.Length)]^=(byte)(1<<random.Next(8));try{StaticMeshCache.Unpack(hurt,key,out back);}catch(Exception e)when(FaultPolicy.Handleable(e)){found++;}}Require(found==200,"a damaged mesh is accepted, "+found+" of 200 found");
   foreach(int n in new[]{0,7,16,good.Length/2,good.Length-1}){File.WriteAllBytes(file,good.Take(n).ToArray());Require(cache.Read(key,out back)==null&&!File.Exists(file),"a cut file is used");cache.Write(key,small,biomes);cache.Drain(20000);var again=cache.Read(key,out back);Require(again!=null&&Same(again[0],small[0]),"not built again");}
   string other=cache.Key("other",1);File.Copy(file,Path.Combine(folder,other+".mesh4"));Require(cache.Read(other,out back)==null,"a file under a wrong name is used");
   // Six workers on one folder with a small limit.
   string tight=Path.Combine(folder,"tight");var limited=new StaticMeshCache(tight,1500000);var sets=Enumerable.Range(0,40).Select(i=>make(2*i,1500)).ToArray();int wrong=0,hits=0;for(int k=0;k<40;k++)limited.Write(limited.Key("s"+k,1),sets[k],biomes);limited.Drain(20000);Task.WaitAll(Enumerable.Range(0,6).Select(t=>Task.Run(()=>{var r=new System.Random(t);for(int i=0;i<150;i++){int k=r.Next(40);byte[] b;string name=limited.Key("s"+k,1);if(r.Next(4)==0){limited.Write(name,sets[k],biomes);continue;}var m=limited.Read(name,out b);if(m==null)continue;Interlocked.Increment(ref hits);if(!Same(m[0],sets[k][0]))Interlocked.Increment(ref wrong);}})).ToArray());limited.Drain(20000);
   long size=Directory.GetFiles(tight,"*.mesh4").Sum(f=>new FileInfo(f).Length);Require(wrong==0&&hits>50,"workers see wrong meshes: "+wrong+" of "+hits);Require(size<=1500000,"limit exceeded: "+size);Require(Directory.GetFiles(tight).All(f=>f.EndsWith(".mesh4")),"unfinished files are left");return hits+" reads by six workers, "+size+" bytes kept";
  });
  while(!work.IsCompleted)yield return .05;data["result"]=work.Result;Directory.Delete(folder,true);
 }
 private static IEnumerable<int> Ordered(PackedMesh m){for(int i=0;i<m.IndexBytes;i+=m.Wide?4:2)yield return m.Wide?BitConverter.ToInt32(m.Indices,i):BitConverter.ToUInt16(m.Indices,i);}
 /// <summary>The hand-over of the builds before: Unity takes every array and packs the vertices itself. Null device, but the same data in memory.</summary>
 private static Mesh OldMesh(NearMesh m)
 {
  var mesh=new Mesh{indexFormat=m.Vertices.Length>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};mesh.vertices=m.Vertices;if(m.Uv.Length>0)mesh.uv=m.Uv;if(m.Uv2.Length>0)mesh.uv2=m.Uv2;if(m.Uv3.Length>0)mesh.uv3=m.Uv3;if(m.Uv4.Length>0)mesh.uv4=m.Uv4;if(m.Colors.Length>0)mesh.colors=m.Colors;
  mesh.subMeshCount=m.Triangles.Length;for(int i=0;i<m.Triangles.Length;i++)mesh.SetTriangles(m.Triangles[i],i,false);mesh.RecalculateBounds();mesh.normals=m.Normals;if(m.Tangents.Length>0)mesh.tangents=m.Tangents;mesh.RecalculateUVDistributionMetrics(1e-9f);GameUtils.SetMeshVertexAttributes(mesh,false);return mesh;
 }
 /// <summary>What Unity would send to the graphics card: layout, vertices, indices, parts, bounds. Empty if equal.</summary>
 private static string Difference(Mesh a,Mesh b)
 {
  if(!a.GetVertexAttributes().SequenceEqual(b.GetVertexAttributes()))return "layout "+string.Join("|",a.GetVertexAttributes().Select(v=>v.ToString()).ToArray())+" / "+string.Join("|",b.GetVertexAttributes().Select(v=>v.ToString()).ToArray());if(a.indexFormat!=b.indexFormat||a.subMeshCount!=b.subMeshCount||a.vertexCount!=b.vertexCount)return "counts";
  using(var x=Mesh.AcquireReadOnlyMeshData(a))using(var y=Mesh.AcquireReadOnlyMeshData(b))
  {
   var p=x[0].GetVertexData<byte>(0).ToArray();var q=y[0].GetVertexData<byte>(0).ToArray();if(p.Length!=q.Length)return "vertex bytes "+p.Length+"/"+q.Length;int n=0,first=-1;for(int i=0;i<p.Length;i++)if(p[i]!=q[i]){n++;if(first<0)first=i;}
   if(n>0){int stride=p.Length/a.vertexCount;return n+" of "+p.Length+" vertex bytes, stride "+stride+", first at "+first%stride+": "+p[first]+"/"+q[first];}if(!x[0].GetIndexData<byte>().ToArray().SequenceEqual(y[0].GetIndexData<byte>().ToArray()))return "indices";
  }
  for(int i=0;i<a.subMeshCount;i++){var p=a.GetSubMesh(i);var q=b.GetSubMesh(i);if(p.indexStart!=q.indexStart||p.indexCount!=q.indexCount||p.baseVertex!=q.baseVertex||p.topology!=q.topology)return "part "+i;if(p.indexCount>0&&((p.bounds.center-q.bounds.center).magnitude>1e-3f||(p.bounds.size-q.bounds.size).magnitude>1e-3f))return "part bounds "+p.bounds+"/"+q.bounds;}
  if((a.bounds.center-b.bounds.center).magnitude>1e-3f||(a.bounds.size-b.bounds.size).magnitude>1e-3f)return "bounds";return "";
 }
 private static string MeshHash(IEnumerable<KeyValuePair<ChunkCoordinate,NearMesh[]>> all)
 {
  using(var sha=System.Security.Cryptography.SHA256.Create())using(var s=new System.Security.Cryptography.CryptoStream(Stream.Null,sha,System.Security.Cryptography.CryptoStreamMode.Write))
  {
   using(var w=new BinaryWriter(s,System.Text.Encoding.UTF8,true))foreach(var row in all.OrderBy(r=>r.Key.X).ThenBy(r=>r.Key.Z)){w.Write(row.Key.X);w.Write(row.Key.Z);foreach(var m in row.Value)Put(w,m);}
   s.FlushFinalBlock();return BitConverter.ToString(sha.Hash).Replace("-","").Substring(0,24).ToLowerInvariant();
  }
 }
 /// <summary>One job of the renderer (StaticBlockProxies.Build), stage by stage.</summary>
 private static void Job(ChunkCoordinate first,NativeChunkMesher mesher,StaticMeshCache cache,Samples s,Dictionary<ChunkCoordinate,PackedMesh[]> made,Dictionary<ChunkCoordinate,NearMesh[]> plain)
 {
  var token=CancellationToken.None;var keys=new Dictionary<ChunkCoordinate,string>();long job=Stopwatch.GetTimestamp();int found=0;
  for(int z=0;z<4;z++)for(int x=0;x<4;x++){var c=new ChunkCoordinate(first.X+x,first.Z+z);string key=cache.Key(c.X+":"+c.Z+":g/g/g/g/g/g/g/g/g/",1);keys.Add(c,key);long t=Stopwatch.GetTimestamp();byte[] biomes;var known=cache.Read(key,out biomes);if(known!=null){s.Add("mesh cache read",Samples.Since(t));found++;lock(made)made.Add(c,known);}}
  if(found==16){s.Add("job",Samples.Since(job));return;}
  var held=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();
  for(int z=-1;z<=4;z++)for(int x=-1;x<=4;x++){var c=new ChunkCoordinate(first.X+x,first.Z+z);long t=Stopwatch.GetTimestamp();var known=StaticBlockLodService.Cached(c,0);if(known!=null)s.Add("blocks from cache",Samples.Since(t));else{t=Stopwatch.GetTimestamp();known=Internal<StaticBlockSnapshot>("StaticBlockSource","Generate",c,Source,token);s.Add("blocks generated",Samples.Since(t));}held.Add(c,known);}
  mesher.Build(first,4,4,c=>held[c],token,null,(c,built)=>
  {
   if(made.Count==0||found==0&&made.Count<16)s.Add("time to first chunk",Samples.Since(job));long t=Stopwatch.GetTimestamp();var meshes=new[]{0,1,2,5}.Select(g=>NearMesh.From(built[g],g)).Where(m=>m!=null).ToArray();s.Add("convert",Samples.Since(t));if(plain!=null)lock(plain)plain.Add(c,meshes);
   t=Stopwatch.GetTimestamp();var packed=meshes.Select(m=>PackedMesh.From(m)).ToArray();s.Add("pack vertices",Samples.Since(t));lock(made)made.Add(c,packed);cache.Write(keys[c],packed,new byte[324]);
  });
  s.Add("fill (36 chunks)",mesher.FillMs);s.Add("light (36 chunks)",mesher.LightMs);s.Add("mesh (16 chunks)",mesher.MeshMs);s.Add("job",Samples.Since(job));
 }
 private static readonly Dictionary<string,string> reference=new Dictionary<string,string>{{"industrial -6248,1856","53525dbb18e5f8363ba47521"},{"stairs 7420,1932","a951aec630039785869e5aa3"},{"forest -3808,-2176","f4499fbd2d4bd1430458049d"}};
 /// <summary>
 /// Cost of the first distant level, stage by stage, in the runtime of the game: cold, with block data on the disk, with finished meshes on the disk, and
 /// with several workers. Places, order and amount of work are fixed by the world. Times belong to this computer; only comparisons on one computer count.
 /// The meshes must stay the same to the last bit, whoever builds them.
 /// </summary>
 private IEnumerator Performance(string only)
 {
  var plan=Task.Run(()=>Scenes());while(!plan.IsCompleted)yield return .05;var scenes=plan.Result.Where(s=>s.Name=="forest"||s.Name.StartsWith("stairs")||s.Name.StartsWith("industrial")).Where(s=>only==null||s.Name.StartsWith(only)).ToArray();
  string folder=Path.Combine(root,"performance-meshes");var lines=new List<string>{"scene,phase,stage,samples,medianMs,p95Ms,p99Ms,maxMs,sumMs"};var totals=new List<string>();var hashes=new List<string>();var upload=new Samples();
  foreach(var scene in scenes)
  {
   string name=scene.Name.Split(' ')[0];long left=CoordinateConverter.FloorDivide(scene.X,64)*4-4,front=CoordinateConverter.FloorDivide(scene.Z,64)*4-4;var regions=Enumerable.Range(0,9).Select(i=>new ChunkCoordinate(left+i%3*4,front+i/3*4)).ToArray();
   var parts=new Samples();var look=Task.Run(()=>Breakdown(regions,parts));while(!look.IsCompleted)yield return .02;look.Wait();lines.AddRange(parts.Lines(name+",parts"));
   Dictionary<ChunkCoordinate,PackedMesh[]> kept=null;Dictionary<ChunkCoordinate,NearMesh[]> arrays=null;string expected;reference.TryGetValue(name+" "+scene.X+","+scene.Z,out expected);
   foreach(string phase in new[]{"cold","blocks on disk","meshes on disk","cold 4 workers"})
   {
    bool cold=phase.StartsWith("cold"),disk=phase=="meshes on disk";Forget(cold);if(!disk&&Directory.Exists(folder))Directory.Delete(folder,true);var cache=new StaticMeshCache(folder);var s=new Samples();int workers=phase.EndsWith("4 workers")?4:1;
    var warm=Task.Run(()=>cache.Key("",1));while(!warm.IsCompleted)yield return .01;GC.Collect();int gc=GC.CollectionCount(0);var made=new Dictionary<ChunkCoordinate,PackedMesh[]>();var plain=disk?null:new Dictionary<ChunkCoordinate,NearMesh[]>();var clock=Stopwatch.StartNew();double longest;int pauses;double paused;
    using(var pulse=new Pulse())
    {
     int next=-1;var tasks=Enumerable.Range(0,workers).Select(w=>Task.Factory.StartNew(()=>{var mesher=new NativeChunkMesher();int i;while((i=Interlocked.Increment(ref next))<regions.Length)Job(regions[i],mesher,cache,s,made,plain);},TaskCreationOptions.LongRunning)).ToArray();
     while(!tasks.All(t=>t.IsCompleted))yield return .01;Task.WaitAll(tasks);clock.Stop();longest=pulse.Longest;pauses=pulse.Pauses;paused=pulse.Sum;
    }
    long behind=Stopwatch.GetTimestamp();var written=Task.Run(()=>cache.Drain(60000));while(!written.IsCompleted)yield return .01;Require(written.Result&&cache.Dropped==0,"mesh files were not written");double late=Samples.Since(behind);Require(made.Count==144,"chunks missing");
    lines.AddRange(s.Lines(name+","+phase));long triangles=made.Values.Sum(v=>v.Sum(m=>(long)m.TriangleCount)),bytes=made.Values.Sum(v=>v.Sum(m=>m.Bytes)),files=Directory.GetFiles(folder).Sum(f=>new FileInfo(f).Length);
    // Contents: full precision against the reference, stored meshes against the ones they were made of.
    var check=Task.Run(()=>{if(!disk)return MeshHash(plain);foreach(var row in made){var a=kept[row.Key];if(a.Length!=row.Value.Length||!a.Zip(row.Value,Same).All(v=>v))return "stored meshes differ at "+row.Key.X+","+row.Key.Z;}return "same as built";});while(!check.IsCompleted)yield return .02;
    hashes.Add(name+" "+phase+" "+check.Result);if(disk)Require(check.Result=="same as built",check.Result);else if(expected!=null)Require(check.Result==expected,name+" "+phase+": meshes changed, "+check.Result+" instead of "+expected);
    totals.Add(name+" "+phase+": "+clock.ElapsedMilliseconds+" ms, writes behind "+Math.Round(late)+" ms, collections "+(GC.CollectionCount(0)-gc)+", pauses>6ms "+pauses+" sum "+Math.Round(paused)+" longest "+Math.Round(longest,1)+" ms, triangles "+triangles+", parts "+made.Values.Sum(v=>v.Sum(m=>m.Lengths.Length))+", mesh MB "+(bytes/1048576.0).ToString("F1",CultureInfo.InvariantCulture)+", files MB "+(files/1048576.0).ToString("F2",CultureInfo.InvariantCulture));kept=made;if(!disk)arrays=plain;
   }
   // The main thread: both ways of handing over the same meshes, and what arrives.
   var denser=new List<string>();string wrong="";int compared=0,drawsBefore=0,drawsNow=0;double worst=0;var density=new List<double>();foreach(var row in kept.OrderBy(r=>r.Key.X).ThenBy(r=>r.Key.Z).ToArray())
   {
    for(int i=0;i<row.Value.Length;i++)
    {
     var m=row.Value[i];long t=Stopwatch.GetTimestamp();var now=m.Create();now.UploadMeshData(false);double ms=Samples.Since(t);upload.Add("upload group "+m.Group,ms);upload.Add("upload all",ms);t=Stopwatch.GetTimestamp();var before=arrays[row.Key][i];var old=OldMesh(before);old.UploadMeshData(false);ms=Samples.Since(t);upload.Add("before: upload group "+m.Group,ms);upload.Add("before: upload all",ms);
     compared++;var exact=PackedMesh.From(before,false).Create();string d=Difference(old,exact);UnityEngine.Object.Destroy(exact);drawsBefore+=before.Triangles.Length;drawsNow+=m.Lengths.Length;
     // Joined parts: the same triangles in the same order, those with the other material at the end.
     if(d==""&&!Ordered(m).SequenceEqual(Enumerable.Range(0,before.Triangles.Length).OrderBy(k=>before.Group==5&&before.Textures[k]>=5000).SelectMany(k=>before.Triangles[k])))d="joined parts";if(d!=""&&wrong=="")wrong=name+" group "+m.Group+": "+d;for(int k=0;k<4;k++){float a=old.GetUVDistributionMetric(k),b=now.GetUVDistributionMetric(k);double off=Math.Abs(a-b)/Math.Max(1e-9,Math.Abs(a));worst=Math.Max(worst,off);if(off>1e-3&&denser.Count<30)denser.Add(name+" "+row.Key.X+","+row.Key.Z+" group "+m.Group+" set "+k+": unity "+a+" own "+m.Density[k]+" arrives "+b);if(k==0)density.Add(Math.Abs(a-b)/Math.Max(1e-9,Math.Abs(a)));}UnityEngine.Object.Destroy(now);UnityEngine.Object.Destroy(old);
    }
    yield return null;
   }
   hashes.Add(name+" handed over: "+compared+" meshes, draw calls "+drawsBefore+" before, "+drawsNow+" now, largest relative difference of the texture density "+worst.ToString("E1",CultureInfo.InvariantCulture)+", p95 of the first set "+density.OrderBy(v=>v).ElementAt((int)(density.Count*.95)).ToString("E1",CultureInfo.InvariantCulture)+" "+wrong);if(denser.Count>0){data["density"]=string.Join("; ",denser.ToArray());}Require(wrong=="","another mesh arrives in Unity: "+wrong);Require(worst<1e-3,"texture density differs from Unity");
  }
  lines.AddRange(upload.Lines("all,main thread"));File.WriteAllLines(Path.Combine(root,"logs/performance"+(only==null?"":"-"+only)+".csv"),lines.ToArray());if(Directory.Exists(folder))Directory.Delete(folder,true);
  data["totals"]=string.Join("; ",totals.ToArray());data["hashes"]=string.Join("; ",hashes.ToArray());data["scenes"]=string.Join("; ",scenes.Select(s=>s.Name+" "+s.X+","+s.Z).ToArray());data["processors"]=Environment.ProcessorCount;data["csv"]=string.Join("|",lines.ToArray());
 }
 /// <summary>Where the block data of a planned chunk takes its time. Plans of the region are known already, as in the game after the far tiles.</summary>
 private static void Breakdown(ChunkCoordinate[] regions,Samples s)
 {
  var source=Source;var plan=typeof(AdvancedWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment.NativeHydrology",true).GetMethod("Plan",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);var water=(Func<AdvancedWorldGenerator,long,long,object>)((a,x,z)=>plan.Invoke(null,new object[]{a,x,z}));
  for(int pass=0;pass<2;pass++)foreach(var r in regions)for(int j=0;j<4;j++)for(int i=0;i<4;i++)
  {
   long x=(r.X+i)*16,z=(r.Z+j)*16;string p=pass==0?"first: ":"again: ";
   s.Time(p+"column",()=>{for(int k=0;k<256;k++)source.Column(x+k%16,z+k/16);return 0;});s.Time(p+"sample",()=>{for(int k=0;k<256;k++)source.Sample(x+k%16,z+k/16);return 0;});
   s.Time(p+"water and bridges",()=>{for(int k=0;k<256;k++)water(source,x+k%16,z+k/16);return 0;});s.Time(p+"lots",()=>Internal<SettlementLot[]>("StaticBlockSource","ChunkLots",source,new ChunkCoordinate(r.X+i,r.Z+j)));
   s.Time(p+"plants",()=>{var planner=new IweDecorationPlanner(source);return planner.Plan(x,z,16,16,DecorationLayer.Canopy).Length+planner.Plan(x,z,16,16,DecorationLayer.Ground).Length;});
   if(pass==0)continue;var snapshot=Internal<StaticBlockSnapshot>("StaticBlockSource","Generate",new ChunkCoordinate(r.X+i,r.Z+j),source,CancellationToken.None);var bytes=s.Time("pack",()=>snapshot.Pack("probe"));s.Time("unpack",()=>StaticBlockSnapshot.Unpack(bytes,"probe"));s.Time("content hash",()=>snapshot.ContentHash());
   string file=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"performance.tmp");s.Time("write with flush",()=>{AtomicFile.Write(file,bytes);return 0;});s.Time("write",()=>{AtomicFile.WriteCache(file,bytes,bytes.Length);return 0;});s.Time("write plain",()=>{File.WriteAllBytes(file,bytes);return 0;});File.Delete(file);
  }
 }
}
