#if IWE_TERRAIN_CLIENT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Bridge;
using UnityEngine;
using System.IO;
using HarmonyLib;
using System.Reflection;
namespace InfiniteWorld.Terrain.Experiment
{
 // All Unity operations occur in the existing UnityUpdate / world shutdown handlers.
 internal sealed class ProceduralDistantRenderer
 {
  private sealed class Tile { public ProceduralLodData Data;public Mesh Mesh;public int MaskVersion=-1;public bool Refresh; }
  private readonly Dictionary<ProceduralTile,Tile> gpu=new Dictionary<ProceduralTile,Tile>();
  private sealed class Work{public Task<ProceduralLodData> Task;public long Revision;}
  private readonly Dictionary<ProceduralTile,Work> jobs=new Dictionary<ProceduralTile,Work>();
  private readonly ProceduralLodCache cache=new ProceduralLodCache(128);
  private readonly CancellationTokenSource cancel=new CancellationTokenSource();
  private static ProceduralDistantRenderer current;
  private readonly HashSet<ChunkCoordinate> dirty=new HashSet<ChunkCoordinate>();
  private readonly LodSurfaceStore summaries;private Task summaryWrite;private long summaryRevision,invalidations;
  public static void Install(Harmony harmony){if(Environment.GetEnvironmentVariable("IWE_PROCEDURAL_LOD")!="1"||!InfiniteNativeWorldAdapter.Enabled)return;var target=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});RuntimeGuard.RequirePatchTarget(target);harmony.Patch(target,postfix:new HarmonyMethod(typeof(ProceduralDistantRenderer).GetMethod("Changed")));}
  public static void Changed(List<BlockChangeInfo> __1){if(current==null||!InfiniteNativeWorldAdapter.DiagnosticScope)return;foreach(var change in __1){var p=change.blockValueRef.BlockPosition;if(current.dirty.Count<512)current.dirty.Add(new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16)));}}
  private readonly Material[] materials=new Material[4];private readonly int radius;
  private readonly HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>();
  private ProceduralTile[] active=new ProceduralTile[0],pending;private int version;private float nextPlan,nextMask,nextReport;
  private Camera camera;private float originalClip;private GameObject legacy;private bool legacyActive;private long completed,uploads,transitions;private double lastMs;
  public ProceduralDistantRenderer()
  {
   string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");summaries=new LodSurfaceStore(Path.Combine(root,"userdata/IWE/LodSummaries",InfiniteNativeWorldAdapter.BoundWorldId),InfiniteNativeWorldAdapter.BoundWorldId,CoherentTerrainMod.Source.Profile.Fingerprint);
   int configured;string value=Environment.GetEnvironmentVariable("IWE_LOD_RADIUS");radius=string.IsNullOrEmpty(value)?2048:int.TryParse(value,out configured)?configured:0;
   if(radius<256||radius>8192)throw new InvalidOperationException("IWE_LOD_RADIUS must be 256..8192 blocks.");
   var shader=Shader.Find("Standard");if(shader==null||!shader.isSupported)throw new InvalidOperationException("Supported built-in Standard shader unavailable; procedural LOD disabled.");
   Color[] colors={new Color(.25f,.36f,.15f),new Color(.65f,.52f,.32f),new Color(.83f,.86f,.88f),new Color(.23f,.21f,.18f)};
   for(int i=0;i<4;i++){materials[i]=new Material(shader){name="IWE procedural biome "+i,color=colors[i]};materials[i].SetFloat("_Glossiness",0);}
   current=this;
   GameLog.Info("M7_LOD_RENDERER_READY radius="+radius+" source=coherent-v2 nativeChunksRequired=false maxWorkers=2 maxPlanTiles=256 maxGpuMeshes=512 uploadsPerFrame=2 materials=flat-biome-colors");
  }
  public void Update(World world)
  {
   var player=world.GetPrimaryPlayer();if(player==null||player.playerCamera==null)return;
   if(camera!=player.playerCamera){RestoreCamera();camera=player.playerCamera;originalClip=camera.farClipPlane;}
   camera.farClipPlane=Math.Max(camera.farClipPlane,radius*2f);
   var driver=UnityDistantTerrainTest.Instance;
   if(driver!=null&&driver.unityTerrain!=null&&driver.unityTerrain.visibleParentObj!=null){var obj=driver.unityTerrain.visibleParentObj;if(legacy!=obj){RestoreLegacy();legacy=obj;legacyActive=obj.activeSelf;}if(active.Length>0)obj.SetActive(false);}
   if(summaryWrite!=null&&summaryWrite.IsCompleted){if(summaryWrite.IsFaulted)throw new InvalidOperationException("LOD summary write failed",summaryWrite.Exception);summaryWrite=null;}
   if(summaryWrite==null&&dirty.Count>0){var key=dirty.First();var c=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)key.X,(int)key.Z));if(c!=null&&!c.InProgressRegeneration&&!c.InProgressUnloading&&c.IsCollisionMeshGenerated){var heights=new float[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++)heights[z*16+x]=c.GetHeight(x,z);dirty.Remove(key);var source=CoherentTerrainMod.Source;summaryWrite=Task.Run(()=>{bool changed=false;for(int z=0;z<16;z++)for(int x=0;x<16;x++)if(heights[z*16+x]!=source.Sample(key.X*16+x,key.Z*16+z).HeightByte+1)changed=true;if(changed)summaries.Save(key,heights);else summaries.Remove(key);});}else if(c==null){dirty.Remove(key);GameLog.Info("M7_LOD_SUMMARY_UNAVAILABLE nativeChunkUnloaded=true canonicalBlocksUnchanged=true");}}
   if(summaryRevision!=summaries.Revision){summaryRevision=summaries.Revision;cache.Clear();foreach(var t in gpu.Values)t.Refresh=true;invalidations++;}
   float now=Time.realtimeSinceStartup;
   if(now>=nextMask){nextMask=now+.25f;CaptureNative(world);}
   if(pending==null&&now>=nextPlan){nextPlan=now+1;var p=player.GetBlockPosition();pending=ProceduralLodPlanner.Plan(p.x,p.z,radius);}
   if(pending!=null){
    foreach(var key in jobs.Keys.ToArray()){var work=jobs[key];var task=work.Task;if(!task.IsCompleted)continue;jobs.Remove(key);if(work.Revision!=summaries.Revision)continue;if(task.IsFaulted)throw new InvalidOperationException("Procedural LOD worker failed.",task.Exception);if(task.IsCanceled)continue;var data=task.Result;cache.Put(data);Tile previous;if(gpu.TryGetValue(key,out previous)){previous.Data=data;previous.Refresh=false;previous.MaskVersion=-1;}else gpu[key]=new Tile{Data=data};completed++;}
    foreach(var key in pending){if(gpu.ContainsKey(key)&&!gpu[key].Refresh||jobs.ContainsKey(key))continue;ProceduralLodData data;if(cache.TryGet(key,out data)){gpu.Add(key,new Tile{Data=data});continue;}if(jobs.Count>=2)break;var captured=key;var source=CoherentTerrainMod.Source;var token=cancel.Token;long revision=summaries.Revision;jobs.Add(key,new Work{Revision=revision,Task=Task.Run(()=>new ProceduralLodData(source,captured,token,summaries.Height,AdvancedWorldAdapter.Enabled?(Func<long,long,byte>)((x,z)=>(byte)AdvancedWorldAdapter.Source.Biome(x,z)):null),token)});}
   }
   int remaining=2;
   foreach(var key in active.Concat(pending??new ProceduralTile[0]).Distinct()){
    Tile tile;if(!gpu.TryGetValue(key,out tile)||tile.Mesh!=null&&tile.MaskVersion==version)continue;
    if(remaining--<=0)break;var watch=System.Diagnostics.Stopwatch.StartNew();var mesh=Build(tile.Data,(x,z)=>Hidden(tile.Data.Tile,x,z));if(tile.Mesh!=null)UnityEngine.Object.Destroy(tile.Mesh);tile.Mesh=mesh;tile.MaskVersion=version;lastMs=watch.Elapsed.TotalMilliseconds;uploads++;
   }
   if(pending!=null&&pending.All(k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null&&!gpu[k].Refresh&&!jobs.ContainsKey(k))){
    active=pending;pending=null;
    var retain=new HashSet<ProceduralTile>(active);foreach(var key in gpu.Keys.ToArray())if(!retain.Contains(key)){UnityEngine.Object.Destroy(gpu[key].Mesh);gpu.Remove(key);}
   }
   var planes=GeometryUtility.CalculateFrustumPlanes(camera);
   foreach(var key in active){Tile tile;if(!gpu.TryGetValue(key,out tile)||tile.Mesh==null)continue;
    var offset=new Vector3((float)((double)key.OriginX-Origin.position.x),-Origin.position.y,(float)((double)key.OriginZ-Origin.position.z));
    var bounds=tile.Mesh.bounds;bounds.center+=offset;if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;
    for(int sub=0;sub<4;sub++)if(tile.Mesh.GetIndexCount(sub)>0)Graphics.DrawMesh(tile.Mesh,Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one),materials[sub],0,camera,sub);
   }
   if(now>=nextReport){nextReport=now+2;GameLog.Info("M7_LOD_METRIC nativeChunks="+native.Count+" lodGpuMeshes="+gpu.Values.Count(t=>t.Mesh!=null)+" lodRadius="+radius+" lodLevels="+string.Join(",",active.Select(t=>t.Level).Distinct().OrderBy(x=>x).Select(x=>x.ToString()).ToArray())+" lodCpuTiles="+cache.Count+" lodCacheHits="+cache.Hits+" lodCacheMisses="+cache.Misses+" lodJobs="+jobs.Count+" lodCompleted="+completed+" lodUploads="+uploads+" lodNativeTransitions="+transitions+" lodLastUploadMs="+lastMs.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" lodSummaryCached="+summaries.Count+" lodInvalidations="+invalidations+" lodDirtyChunks="+dirty.Count+" lodSummarySync=observed-client-only nativeChunksGeneratedForLod=0");}
  }
  private void CaptureNative(World w)
  {
   var found=new HashSet<ChunkCoordinate>();var sync=w.ChunkCache.GetSyncRoot();sync.EnterReadLock();try{foreach(var c in w.ChunkCache.GetChunkArray())if(c.IsCollisionMeshGenerated&&!c.InProgressUnloading&&!c.InProgressRegeneration)found.Add(new ChunkCoordinate(c.X,c.Z));}finally{sync.ExitReadLock();}
   if(native.SetEquals(found))return;foreach(var added in found.Except(native))if(dirty.Count<512)dirty.Add(added);var changed=new HashSet<ChunkCoordinate>(native);changed.SymmetricExceptWith(found);transitions+=changed.Count;native.Clear();native.UnionWith(found);version++;
   // Only overlapping meshes need index refresh. Distant unchanged tiles retain GPU buffers.
   foreach(var pair in gpu){bool overlap=changed.Any(c=>Intersects(pair.Key,c));if(!overlap&&pair.Value.MaskVersion==version-1)pair.Value.MaskVersion=version;}
  }
  private static bool Intersects(ProceduralTile t,ChunkCoordinate c){return (decimal)c.X*16<t.OriginX+t.Size&&(decimal)c.X*16+16>t.OriginX&&(decimal)c.Z*16<t.OriginZ+t.Size&&(decimal)c.Z*16+16>t.OriginZ;}
  private bool Hidden(ProceduralTile t,int x,int z)
  {
   int step=t.Size/16;long bx=t.OriginX+x*step,bz=t.OriginZ+z*step;
   for(long cz=CoordinateConverter.FloorDivide(bz,16);cz<=CoordinateConverter.FloorDivide(bz+step-1,16);cz++)for(long cx=CoordinateConverter.FloorDivide(bx,16);cx<=CoordinateConverter.FloorDivide(bx+step-1,16);cx++)if(!native.Contains(new ChunkCoordinate(cx,cz)))return false;return true;
  }
  private static Mesh Build(ProceduralLodData data,Func<int,int,bool> hidden)
  {
   var vertices=new List<Vector3>(600);var lists=new[]{new List<int>(),new List<int>(),new List<int>(),new List<int>()};int step=data.Tile.Size/16;
   for(int z=0;z<=16;z++)for(int x=0;x<=16;x++)vertices.Add(new Vector3(x*step,data.Heights[z*17+x],z*step));
   var visible=new bool[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++)visible[z*16+x]=!hidden(x,z);
   for(int z=0;z<16;z++)for(int x=0;x<16;x++){
    if(!visible[z*16+x])continue;var list=lists[data.Biomes[z*16+x]];int a=z*17+x,b=a+1,c=a+17,d=c+1;
    list.AddRange(new[]{a,c,b,b,c,d});
    if(z==0||!visible[(z-1)*16+x])Skirt(vertices,list,b,a);
    if(z==15||!visible[(z+1)*16+x])Skirt(vertices,list,c,d);
    if(x==0||!visible[z*16+x-1])Skirt(vertices,list,a,c);
    if(x==15||!visible[z*16+x+1])Skirt(vertices,list,d,b);
   }
   var mesh=new Mesh{name="IWE procedural LOD "+data.Tile.Level+" "+data.Tile.X+","+data.Tile.Z};mesh.SetVertices(vertices);mesh.subMeshCount=4;for(int i=0;i<4;i++)mesh.SetTriangles(lists[i],i);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
  }
  public static void Probe()
  {
   var data=new ProceduralLodData(CoherentTerrainMod.Source,new ProceduralTile(24,-12,1),CancellationToken.None);var mesh=Build(data,(x,z)=>false);
   if(mesh.vertexCount<289||mesh.subMeshCount!=4||mesh.bounds.size.x!=data.Tile.Size)throw new InvalidOperationException("M7 native Unity mesh contract failed.");
   long indices=0;for(int i=0;i<4;i++)indices+=(long)mesh.GetIndexCount(i);if(indices<=256*6)throw new InvalidOperationException("M7 skirts missing.");
   var shader=Shader.Find("Standard");GameLog.Info("M7_LOD_MESH_PROBE vertices="+mesh.vertexCount+" indices="+indices+" submeshes=4 outsideBootstrap=true standardShaderFound="+(shader!=null)+" nativeChunksCreated=0 graphicsTested=false");UnityEngine.Object.Destroy(mesh);
  }
  private static void Skirt(List<Vector3> vertices,List<int> triangles,int a,int b){int n=vertices.Count;vertices.Add(vertices[a]-Vector3.up*16);vertices.Add(vertices[b]-Vector3.up*16);triangles.AddRange(new[]{a,b,n,b,n+1,n});}
  private void RestoreCamera(){if(camera!=null&&camera.farClipPlane>originalClip)camera.farClipPlane=originalClip;camera=null;}
  private void RestoreLegacy(){if(legacy!=null)legacy.SetActive(legacyActive);legacy=null;}
  public void Stop(){current=null;cancel.Cancel();if(summaryWrite!=null)summaryWrite.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);foreach(var task in jobs.Values.Select(w=>w.Task))task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);jobs.Clear();foreach(var t in gpu.Values)if(t.Mesh!=null)UnityEngine.Object.Destroy(t.Mesh);gpu.Clear();cache.Clear();foreach(var m in materials)if(m!=null)UnityEngine.Object.Destroy(m);RestoreCamera();RestoreLegacy();cancel.Dispose();}
 }
}
#endif
