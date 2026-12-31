// Development only, see ProbeRunner.cs.
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using System.Reflection;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private sealed class Scene{public string Name;public long X,Z;}
 private static T Internal<T>(string type,string method,params object[] values){var t=typeof(AdvancedWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment."+type,true);return (T)t.GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Single(m=>m.Name==method&&m.GetParameters().Length==values.Length).Invoke(null,values);}
 /// <summary>Reference places for the first level behind the loaded chunks, found in the plan of this world.</summary>
 private static List<Scene> Scenes()
 {
  var found=new List<Scene>();var lots=new List<KeyValuePair<SettlementLot,VanillaPrefabDescriptor>>();Action<string,long,long> add=(n,x,z)=>{if(!found.Any(s=>s.Name==n))found.Add(new Scene{Name=n,X=x,Z=z});};
  for(int cz=-3;cz<=3;cz++)for(int cx=-3;cx<=3;cx++)foreach(var lot in Internal<SettlementLot[]>("StaticBlockSource","Lots",Source,cx*4096L+2048,cz*4096L+2048))lots.Add(new KeyValuePair<SettlementLot,VanillaPrefabDescriptor>(lot,VanillaPrefabCatalog.Choose(lot,Source.Terrain.Profile.Seed)));
  Func<string,Func<VanillaPrefabDescriptor,bool>,bool> building=(n,test)=>{var hit=lots.Where(l=>test(l.Value)).OrderBy(l=>Math.Abs(l.Key.X)+Math.Abs(l.Key.Z)).FirstOrDefault();if(hit.Value==null)return false;add(n+" ("+hit.Value.Name+")",hit.Key.X,hit.Key.Z);return true;};
  building("single house",d=>d.Name.StartsWith("house_old_gable")||d.Name.StartsWith("cabin"));building("sloped roof",d=>d.Name.Contains("victorian")||d.Name.Contains("house_old_mansard")||d.Name.Contains("house_old_tudor"));
  var tall=lots.OrderByDescending(l=>l.Value.Height).ThenBy(l=>Math.Abs(l.Key.X)+Math.Abs(l.Key.Z)).First();add("multi-storey ("+tall.Value.Name+")",tall.Key.X,tall.Key.Z);
  building("industrial",d=>d.Name.Contains("factory")||d.Name.Contains("industrial")||d.Name.Contains("warehouse"));building("stairs and shops",d=>d.Name.Contains("apartment")||d.Name.Contains("downtown")||d.Name.Contains("hotel"));
  // Forest, edge between town and forest, river bank, mountain.
  var planner=new IweDecorationPlanner(Source);long fx=0,fz=0,mx=0,mz=0,hx=0,hz=0;int most=-1,varied=-1;double highest=-1;var town=lots.Select(l=>l.Key).OrderBy(l=>Math.Abs(l.X)+Math.Abs(l.Z)).First();
  for(int z=-14;z<=14;z++)for(int x=-14;x<=14;x++)
  {
   long wx=x*272L,wz=z*272L;double h=Source.Sample(wx,wz).Height;if(h>highest){highest=h;hx=wx;hz=wz;}if((x&1)==0&&(z&1)==0){var plan=planner.Plan(CoordinateConverter.FloorDivide(wx,16)*16,CoordinateConverter.FloorDivide(wz,16)*16,16,16,DecorationLayer.Canopy);int kinds=plan.Select(p=>p.BlockName).Distinct().Count()*4+plan.Length;if(kinds>varied){varied=kinds;fx=wx;fz=wz;}}
   if(!found.Any(s=>s.Name=="river bank"))for(int k=0;k<16;k++){long rx=wx+k*17;if(Source.Hydrology.Sample(rx,wz).Wet!=Source.Hydrology.Sample(rx+16,wz).Wet){add("river bank",rx+8,wz);break;}}
  }
  add("forest",fx,fz);add("mountain",hx,hz);
  foreach(var l in lots.Select(l=>l.Key).OrderBy(l=>Math.Abs(l.X-town.X)+Math.Abs(l.Z-town.Z)).Take(80)){int n=planner.Plan(CoordinateConverter.FloorDivide(l.X+40,16)*16,CoordinateConverter.FloorDivide(l.Z+40,16)*16,16,16,DecorationLayer.Canopy).Length;if(n>most){most=n;mx=l.X+40;mz=l.Z+40;}}
  add("town and forest",mx,mz);return found;
 }
 private static int Differences<T>(ArrayListMP<T> a,ArrayListMP<T> b,Func<T,T,bool> same)where T:new(){if(a==null||b==null)return (a==null?0:a.Count)+(b==null?0:b.Count);int n=Math.Abs(a.Count-b.Count);for(int i=0;i<Math.Min(a.Count,b.Count);i++)if(!same(a.Items[i],b.Items[i]))n++;return n;}
 /// <summary>All meshes of a region at once. The mesher normally uses its meshes again; here each chunk keeps its own.</summary>
 private static Dictionary<ChunkCoordinate,VoxelMesh[]> All(NativeChunkMesher mesher,ChunkCoordinate first,int width,int depth,Func<ChunkCoordinate,StaticBlockSnapshot> read,CancellationToken token)
 {
  var kept=new Dictionary<ChunkCoordinate,VoxelMesh[]>();var work=typeof(NativeChunkMesher).GetField("work",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);mesher.Build(first,width,depth,read,token,null,(c,m)=>{kept.Add(c,m);work.SetValue(mesher,null);});return kept;
 }
 private static int[] Triangles(VoxelMesh m){var ground=m as VoxelMeshTerrain;if(ground==null)return m.m_Indices.Items==null?new int[0]:m.m_Indices.Items.Take(m.m_Indices.Count).ToArray();return ground.submeshes.SelectMany(s=>s.triangles.Items==null?new int[0]:s.triangles.Items.Take(s.triangles.Count)).ToArray();}
 /// <summary>
 /// The meshes of the first distant level against the ones of the loaded chunk: the mesh generator of the game runs on the real, lit chunks of the server,
 /// and NativeChunkMesher on copies of their blocks and on the chunks IWE plans without the game. Vertex by vertex, per material group. No picture is drawn.
 /// </summary>
 private IEnumerator Meshes()
 {
  var plan=Task.Run(()=>Scenes());while(!plan.IsCompleted)yield return .05;var log=new StreamWriter(Path.Combine(root,"mesh-comparison.csv"));log.WriteLine("scene,chunkX,chunkZ,source,group,nativeTriangles,lodTriangles,positions,indices,uvs,normals,colours,largestColourStep");
  string[] groups={"opaque","water","transparent","grass","decals","terrain"};long nativeTriangles=0,lodTriangles=0;int copyWrong=0,planWrong=0,copyLight=0,chunks=0;var models=new Dictionary<string,int>();double fill=0,light=0,mesh=0,generate=0,whole=0;long bytes=0;string first="",planned="",lightAt="";int light0=0,light1=0,light2=0,light3=0;var blockWrong=new Dictionary<string,int>();var places=new List<string>();
  Func<Vector3,Vector3,bool> close=(a,b)=>(a-b).sqrMagnitude<1e-8f;Func<Vector2,Vector2,bool> flat=(a,b)=>(a-b).sqrMagnitude<1e-10f;
  foreach(var scene in plan.Result)
  {
   yield return Known(scene.X,scene.Z);yield return Go(scene.X,scene.Z,3,180);yield return Light(new Vector3(scene.X,80,scene.Z),2);var center=new ChunkCoordinate(CoordinateConverter.FloorDivide(scene.X,16),CoordinateConverter.FloorDivide(scene.Z,16));var copies=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();
   Func<int,int,Chunk> real=(x,z)=>World.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)center.X+x,(int)center.Z+z));
   for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++){var c=real(x,z);Require(c!=null&&!c.NeedsDecoration,"chunk of "+scene.Name+" is not ready");copies.Add(new ChunkCoordinate(center.X+x,center.Z+z),StaticBlockLodService.Capture(c,0,"probe"));}
   foreach(var row in copies)foreach(var v in row.Value.Blocks){if(v.Raw==0)continue;var b=new BlockValue{rawData=v.Raw};if(b.isair||b.ischild||b.isTerrain||b.Block.shape is BlockShapeNew||b.Block.shape is BlockShapeCube)continue;string kind=b.Block.shape.GetType().Name;int n;models.TryGetValue(kind,out n);models[kind]=n+1;}
   var corner=new ChunkCoordinate(center.X-1,center.Z-1);var token=CancellationToken.None;var native=new Dictionary<ChunkCoordinate,VoxelMesh[]>();Dictionary<ChunkCoordinate,VoxelMesh[]> copied=null,made=null;
   var work=Task.Run(()=>{
    var near=new ChunkCacheNeighborChunks(World.ChunkCache);var generator=new MeshGeneratorMC2(new ChunkCacheNeighborBlocks(near),near);
    for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++){int ox=x,oz=z;native.Add(new ChunkCoordinate(center.X+x,center.Z+z),NativeChunkMesher.Mesh((i,j)=>real(ox+i,oz+j),generator,near,token));}
    var mesher=new NativeChunkMesher();All(mesher,corner,1,1,c=>copies[c],token);var t=Stopwatch.StartNew();copied=All(mesher,corner,3,3,c=>copies[c],token);whole+=t.Elapsed.TotalMilliseconds;fill+=mesher.FillMs;light+=mesher.LightMs;mesh+=mesher.MeshMs;
    var own=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();t.Restart();foreach(var c in copies.Keys)own.Add(c,Internal<StaticBlockSnapshot>("StaticBlockSource","Generate",c,Source,token));generate+=t.Elapsed.TotalMilliseconds;made=All(mesher,corner,3,3,c=>own[c],token);
    foreach(var c in copies.Keys){var was=copies[c].Blocks;var now=own[c].Blocks;for(int i=0;i<65536;i++){var a=was[i];var b=now[i];if(a.Equals(b))continue;var p=new BlockValue{rawData=a.Raw};var q=new BlockValue{rawData=b.Raw};string what=a.Raw!=b.Raw?p.Block.GetBlockName()+(p.type==q.type?" rotation/meta":" for "+q.Block.GetBlockName()):a.Density!=b.Density?"density "+a.Density+" for "+b.Density+" "+p.Block.GetBlockName():a.Textures!=b.Textures?"paint "+p.Block.GetBlockName():a.WaterMass!=b.WaterMass?"water":"damage "+p.Block.GetBlockName();int n;blockWrong.TryGetValue(what,out n);blockWrong[what]=n+1;}}});
   while(!work.IsCompleted)yield return .02;if(work.IsFaulted)throw work.Exception.GetBaseException();long here=0;int before=copyWrong,beforePlan=planWrong;
   foreach(var row in native)foreach(var set in new[]{new KeyValuePair<string,VoxelMesh[]>("copy",copied[row.Key]),new KeyValuePair<string,VoxelMesh[]>("plan",made[row.Key])})for(int i=0;i<row.Value.Length;i++)
   {
    var a=row.Value[i];var b=set.Value[i];int[] ia=Triangles(a),ib=Triangles(b);int positions=Differences(a.m_Vertices,b.m_Vertices,close),uvs=Differences(a.m_Uvs,b.m_Uvs,flat)+Differences(a.UvsCrack,b.UvsCrack,flat),normals=Differences(a.m_Normals,b.m_Normals,close),indices=ia.SequenceEqual(ib)?0:1;float step=0;
    int colours=Differences(a.m_ColorVertices,b.m_ColorVertices,(p,q)=>{float d=Math.Max(Math.Max(Math.Abs(p.r-q.r),Math.Abs(p.g-q.g)),Math.Max(Math.Abs(p.b-q.b),Math.Abs(p.a-q.a)));step=Math.Max(step,d);if(set.Key=="copy"&&d>=.004f){if(Math.Abs(p.r-q.r)>.004f)light0++;if(Math.Abs(p.g-q.g)>.004f)light3++;if(Math.Abs(p.b-q.b)>.004f)light1++;if(Math.Abs(p.a-q.a)>.004f)light2++;if(lightAt=="")lightAt=groups[i]+" "+p+" "+q;}return d<.004f;});
    if(set.Key=="copy"){nativeTriangles+=ia.Length/3;lodTriangles+=ib.Length/3;here+=ib.Length/3;bytes+=(long)b.m_Vertices.Count*(12+12+16+16+8+8)+ib.Length*2L;if(positions+uvs+normals+indices>0){copyWrong++;if(first=="")first=scene.Name+" "+row.Key.X+","+row.Key.Z+" "+groups[i]+" positions="+positions+" uvs="+uvs+" normals="+normals+" indices="+indices;}if(colours>0)copyLight++;}
    else if(positions+uvs+normals+indices>0){planWrong++;if(planned=="")planned=scene.Name+" "+row.Key.X+","+row.Key.Z+" "+groups[i]+" triangles="+ia.Length/3+"/"+ib.Length/3+" positions="+positions+" uvs="+uvs+" normals="+normals;}
    if(ia.Length+ib.Length>0)log.WriteLine(string.Join(",",new object[]{scene.Name,row.Key.X,row.Key.Z,set.Key,groups[i],ia.Length/3,ib.Length/3,positions,indices,uvs,normals,colours,step.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)}.Select(v=>v.ToString()).ToArray()));
   }
   chunks+=9;places.Add(scene.Name+" at "+scene.X+","+scene.Z+": "+here+" triangles, copy "+(copyWrong-before)+", plan "+(planWrong-beforePlan)+" groups differ");
  }
  // The way of the renderer: regions of 4 x 4 planned chunks, first whole, then without closed rooms, stored, read again and handed to Unity.
  var limits=new List<string>();foreach(var scene in plan.Result.Where(s=>s.Name=="forest"||s.Name.StartsWith("stairs")||s.Name.StartsWith("industrial")))
  {
   var upload=new List<PackedMesh>();string text="";var run=Task.Run(()=>{
    double source=0,build=0,pack=0,hullMs=0;long whole2=0,outer=0,size=0,packed=0;int count=0;var m=new NativeChunkMesher();var token=CancellationToken.None;
    for(int r=0;r<4;r++)
    {
     long left=CoordinateConverter.FloorDivide(scene.X,64)*4+(r&1)*4-2,front=CoordinateConverter.FloorDivide(scene.Z,64)*4+(r>>1)*4-2;var own=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();var t=Stopwatch.StartNew();for(int z=-1;z<=4;z++)for(int x=-1;x<=4;x++){var c=new ChunkCoordinate(left+x,front+z);own.Add(c,Internal<StaticBlockSnapshot>("StaticBlockSource","Generate",c,Source,token));}source+=t.Elapsed.TotalMilliseconds;
     t.Restart();var built=All(m,new ChunkCoordinate(left,front),4,4,c=>own[c],token);build+=t.Elapsed.TotalMilliseconds;t.Restart();var hull=NearMesh.Outline(left-1,front-1,6,6,c=>own[c]);hullMs+=t.Elapsed.TotalMilliseconds;
     foreach(var row in built)foreach(int g in new[]{0,1,2,5})
     {
      var mesh1=NearMesh.From(row.Value[g],g);if(mesh1==null)continue;t.Restart();var form=PackedMesh.From(mesh1);byte[] none;var file=StaticMeshCache.Pack("probe",new[]{form},new byte[324]);packed+=file.Length;var again=StaticMeshCache.Unpack(file,"probe",out none);pack+=t.Elapsed.TotalMilliseconds;Require(again.Length==1&&Same(again[0],form),"stored mesh differs");
      Require(mesh1.TriangleCount==Triangles(row.Value[g]).Length/3,"triangles lost");whole2+=mesh1.TriangleCount;size+=form.Bytes;if(r==0)upload.Add(form);
      if(g!=0&&g!=2){outer+=mesh1.TriangleCount;continue;}int ox=(int)(row.Key.X-left+1)*16,oz=(int)(row.Key.Z-front+1)*16;t.Restart();var cut=mesh1.Outside((x,y,z)=>hull.Visible(ox+x,y,oz+z));hullMs+=t.Elapsed.TotalMilliseconds;if(cut==null)continue;outer+=cut.TriangleCount;Require(cut.Vertices.Length<=mesh1.Vertices.Length&&cut.Triangles.All(p=>p.All(i=>i<cut.Vertices.Length)),"hull indices");
     }
     count+=16;
    }
    text=scene.Name+": "+count+" chunks, per chunk source "+(source/count).ToString("F1")+" ms, meshes "+(build/count).ToString("F1")+" ms, hull "+(hullMs/count).ToString("F1")+" ms, store+read "+(pack/count).ToString("F1")+" ms, triangles "+whole2/count+", without rooms "+outer/count+", "+(size/1048576.0/count).ToString("F2")+" MB";});
   while(!run.IsCompleted)yield return .02;if(run.IsFaulted)throw run.Exception.GetBaseException();var hand=Stopwatch.StartNew();double worst=0;foreach(var m in upload){double before=hand.Elapsed.TotalMilliseconds;var made=m.Upload();worst=Math.Max(worst,hand.Elapsed.TotalMilliseconds-before);Require(made.vertexCount==m.Count,"Unity mesh");UnityEngine.Object.Destroy(made);}
   limits.Add(text+", hand-over "+(hand.Elapsed.TotalMilliseconds/16).ToString("F2")+" ms (largest mesh "+worst.ToString("F2")+", without graphics card)");
  }
  data["regions"]=string.Join("; ",limits.ToArray());log.Dispose();data["scenes"]=string.Join("; ",places.ToArray());data["chunks"]=chunks;data["nativeTriangles"]=nativeTriangles;data["lodTriangles"]=lodTriangles;data["copyGroupsDifferent"]=copyWrong;data["copyGroupsWithOtherLight"]=copyLight;data["colourVertices"]="red "+light0+" green "+light3+" blue "+light1+" alpha "+light2+" first "+lightAt;data["planBlocks"]=string.Join("; ",blockWrong.OrderByDescending(b=>b.Value).Take(25).Select(b=>b.Key+"="+b.Value).ToArray());data["firstDifference"]=first;data["planGroupsDifferent"]=planWrong;data["firstPlanDifference"]=planned;data["meshMBPerChunk"]=Math.Round(bytes/1048576.0/chunks,2);
  data["msPerChunk"]=Math.Round(whole/chunks,1)+" (blocks "+Math.Round(fill/chunks,1)+", light "+Math.Round(light/chunks,1)+", meshes "+Math.Round(mesh/chunks,1)+")";data["planMsPerChunk"]=Math.Round(generate/(chunks/9*25.0),1);data["otherShapes"]=string.Join(" ",models.OrderByDescending(m=>m.Value).Select(m=>m.Key+"="+m.Value).ToArray());
  Require(chunks>=81&&nativeTriangles>100000,"too little to compare: "+chunks+" chunks, "+nativeTriangles+" triangles");Require(copyWrong==0,copyWrong+" groups differ from the loaded chunk, first: "+first);
 }
}
