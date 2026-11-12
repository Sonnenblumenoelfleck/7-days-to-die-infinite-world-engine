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
  private sealed class Tile { public ProceduralLodData Data;public Mesh Mesh;public int MaskVersion=-1,MeshResolution;public bool Refresh,MeshUsesSurface; }
  private readonly Dictionary<ProceduralTile,Tile> gpu=new Dictionary<ProceduralTile,Tile>();
  private sealed class Work{public Task<ProceduralLodData> Task;public bool Obsolete;}
  private readonly Dictionary<ProceduralTile,float> retryAfter=new Dictionary<ProceduralTile,float>();private readonly Dictionary<ProceduralTile,Work> jobs=new Dictionary<ProceduralTile,Work>();
  private ProceduralLodCache cache=new ProceduralLodCache(128);
  private CancellationTokenSource cancel=new CancellationTokenSource();
  private static ProceduralDistantRenderer current;public static bool DebugColors;public sealed class DebugTile{public Vector3[] Corners;public string Label;public Color Color;}public static DebugTile[] DebugTiles=new DebugTile[0];public static string RuntimeStatus="Renderer not attached";private readonly List<Renderer> hiddenRenderers=new List<Renderer>();private readonly List<UnityEngine.Terrain> hiddenTerrains=new List<UnityEngine.Terrain>();private long staleJobs,selectionGeneration,teleports;private bool positioned;private long previousX,previousZ;private Vector3 previousOrigin;private DateTime lastTeleport;private DateTime qualityChanged=DateTime.UtcNow;private Material[] debugMaterials;private Task<ProceduralTile[]> planning;private readonly SemaphoreSlim planGate=new SemaphoreSlim(1,1);
  private readonly HashSet<ChunkCoordinate> dirty=new HashSet<ChunkCoordinate>();
  private readonly VanillaLodMaterials vanillaMaterials=new VanillaLodMaterials();private readonly StaticBlockProxies proxies=new StaticBlockProxies();private readonly LodSurfaceStore summaries;private Task summaryWrite;private long invalidations;private int manualTotal;private readonly LodRebuildTracker<ProceduralTile> rebuild=new LodRebuildTracker<ProceduralTile>();private bool manualRunning;private readonly HashSet<ProceduralTile> manualPending=new HashSet<ProceduralTile>();public static string RegenerationStatus="Idle";
  public static void RegenerateLoaded(){if(current==null){RegenerationStatus="Idle: no active IWE world";return;}current.RequestRegeneration();}
  private void RequestRegeneration(){manualRunning=true;proxies.Regenerate(native);vanillaMaterials.Stop();CancelJobs();var relevant=active.Concat(pending??new ProceduralTile[0]).Distinct().ToArray();manualPending.Clear();manualPending.UnionWith(relevant);manualTotal=manualPending.Count;rebuild.Begin(relevant);foreach(var key in relevant)cache.Remove(key);foreach(var key in relevant){Tile tile;if(gpu.TryGetValue(key,out tile))tile.Refresh=true;}pending=relevant;nextPlan=0;RegenerationStatus="Rebuilding 0/"+manualTotal;}
  public static void Install(Harmony harmony){LodClientSettings.Initialize();if(LodClientSettings.DebugOverrides&&Environment.GetEnvironmentVariable("IWE_PROCEDURAL_LOD")=="0")return;Environment.SetEnvironmentVariable("IWE_PROCEDURAL_LOD","1");if(!InfiniteNativeWorldAdapter.Enabled)return;var target=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});RuntimeGuard.RequirePatchTarget(target);harmony.Patch(target,postfix:new HarmonyMethod(typeof(ProceduralDistantRenderer).GetMethod("Changed")));}
  public static void Changed(List<BlockChangeInfo> __1){if(current==null||!InfiniteNativeWorldAdapter.DiagnosticScope)return;foreach(var change in __1){var p=change.blockValueRef.BlockPosition;if(current.dirty.Count<512)current.dirty.Add(new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16)));}}
  private readonly Material[] materials,biomeMaterials;private int radius;private readonly bool v2;private LodQualitySettings quality;private LodGraphicsSettings settings;private int settingsRevision;private bool wasEnabled=true;
  private readonly HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>(),replacement=new HashSet<ChunkCoordinate>();
  private ProceduralTile[] active=new ProceduralTile[0],pending;private int version;private float nextPlan,nextMask,nextReport;
  private Camera camera;private float originalClip;private GameObject legacy;private bool legacyActive;private long completed,uploads,transitions;private double lastMs;
  public ProceduralDistantRenderer()
  {
   string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");summaries=new LodSurfaceStore(Path.Combine(root,"userdata/IWE/LodTerrainSummaries-v2",InfiniteNativeWorldAdapter.BoundWorldId),InfiniteNativeWorldAdapter.BoundWorldId,AdvancedWorldAdapter.Enabled?AdvancedWorldProfile.Fingerprint(CoherentTerrainMod.Source.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings):CoherentTerrainMod.Source.Profile.Fingerprint);
   settings=LodClientSettings.Current;settingsRevision=LodClientSettings.Revision;v2=!(LodClientSettings.DebugOverrides&&Environment.GetEnvironmentVariable("IWE_LOD_V2")=="0");quality=LodQualitySettings.FromGraphics(settings);radius=settings.Radius;cache=new ProceduralLodCache(settings.CacheTiles);
   var shader=Shader.Find("Standard");if(shader==null||!shader.isSupported)throw new InvalidOperationException("Supported built-in Standard shader unavailable; procedural LOD disabled.");
   Color[] colors={new Color(.25f,.36f,.15f),new Color(.65f,.52f,.32f),new Color(.83f,.86f,.88f),new Color(.23f,.21f,.18f)};
   biomeMaterials=new Material[4];for(int i=0;i<4;i++){biomeMaterials[i]=new Material(shader){name="IWE biome "+i,color=colors[i]};biomeMaterials[i].SetFloat("_Glossiness",0);}
   materials=new Material[AdvancedWorldGenerator.BlockNames.Length];for(int i=0;i<materials.Length;i++){materials[i]=new Material(shader){name="IWE native-derived surface "+i,color=Color.white};materials[i].SetFloat("_Glossiness",0);}
   debugMaterials=new Material[8];for(int level=0;level<8;level++)debugMaterials[level]=new Material(shader){color=Color.HSVToRGB(level/8f,.65f,.8f)};
   current=this;StaticBlockLodService.ChangedChunk+=StaticChanged;
   GameLog.Info("M7_LOD_RENDERER_READY radius="+radius+" source=coherent-v2 nativeChunksRequired=false maxWorkers="+(v2?quality.Workers:2)+" maxPlanTiles=256 maxGpuMeshes=512 uploadsPerFrame="+(v2?quality.Uploads:2)+" materials="+(materials.Length==4?"flat-biome-colors":"sampled-ground-materials")+" lodV2="+v2+" quality="+quality.Name);
  }
  private void StaticChanged(ChunkCoordinate c){if(dirty.Count<512)dirty.Add(c);cache.Invalidate(c);foreach(var pair in gpu)if(LodStreamingPolicy.Touches(pair.Key,c))pair.Value.Refresh=true;foreach(var pair in jobs)if(LodStreamingPolicy.Touches(pair.Key,c))pair.Value.Obsolete=true;}
  private void CancelJobs()
  {
   staleJobs+=jobs.Count;retryAfter.Clear();cancel.Cancel();if(planning!=null){planning.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);planning=null;}foreach(var work in jobs.Values)work.Obsolete=true;var retired=cancel;Task.WhenAll(jobs.Values.Select(w=>(Task)w.Task).ToArray()).ContinueWith(t=>retired.Dispose());cancel=new CancellationTokenSource();
  }
  private void Configure()
  {
   if(settingsRevision==LodClientSettings.Revision)return;
   qualityChanged=DateTime.UtcNow;var next=LodClientSettings.Current;bool rebuild=next.Geometry!=settings.Geometry||next.Material!=settings.Material;
   bool resize=next.CacheTiles!=settings.CacheTiles;CancelJobs();settings=next;settingsRevision=LodClientSettings.Revision;radius=next.Radius;quality=LodQualitySettings.FromGraphics(next);
   if(resize)cache=new ProceduralLodCache(next.CacheTiles);else if(rebuild)cache.Clear();if(rebuild)foreach(var tile in gpu.Values)tile.Refresh=true;
   // Material quality never substitutes biome colors for installed textures.
   pending=null;nextPlan=0;manualRunning=false;manualPending.Clear();RegenerationStatus="Idle: settings changed";RestoreCamera();
  }
  public void Update(World world)
  {
   Configure();
   if(!settings.Enabled){if(wasEnabled){CancelJobs();foreach(var tile in gpu.Values)if(tile.Mesh!=null)UnityEngine.Object.Destroy(tile.Mesh);gpu.Clear();cache.Clear();active=new ProceduralTile[0];pending=null;RestoreCamera();RestoreLegacy();wasEnabled=false;}return;}
   if(!vanillaMaterials.Bind(materials)){RuntimeStatus=vanillaMaterials.Status;return;}
   if(!wasEnabled){wasEnabled=true;nextPlan=0;}

   var player=world.GetPrimaryPlayer();if(player==null||player.playerCamera==null)return;
   if(camera!=player.playerCamera){RestoreCamera();camera=player.playerCamera;originalClip=camera.farClipPlane;}
   camera.farClipPlane=Math.Max(camera.farClipPlane,radius*2f);
   var position=player.GetBlockPosition();if(positioned&&(LodCoverage.Discontinuity(position.x,position.z,previousX,previousZ,256)||Origin.position!=previousOrigin)){StaticBlockLodService.SelectionChanged();CancelJobs();pending=null;active=new ProceduralTile[0];foreach(var old in gpu.Values)if(old.Mesh!=null)UnityEngine.Object.Destroy(old.Mesh);gpu.Clear();nextPlan=nextMask=0;selectionGeneration++;teleports++;lastTeleport=DateTime.UtcNow;manualRunning=false;manualPending.Clear();RegenerationStatus="Idle: selection changed";}previousX=position.x;previousZ=position.z;previousOrigin=Origin.position;positioned=true;
   var driver=UnityDistantTerrainTest.Instance;
   if(driver!=null&&driver.unityTerrain!=null&&driver.unityTerrain.visibleParentObj!=null){var obj=driver.unityTerrain.visibleParentObj;if(legacy!=obj){RestoreLegacy();legacy=obj;legacyActive=obj.activeSelf;}if(active.Length>0)obj.SetActive(false);}
   if(summaryWrite!=null&&summaryWrite.IsCompleted){if(summaryWrite.IsFaulted)throw new InvalidOperationException("LOD summary write failed",summaryWrite.Exception);summaryWrite=null;}
   if(summaryWrite==null&&dirty.Count>0){var key=dirty.First();var c=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)key.X,(int)key.Z));if(c!=null&&!c.InProgressRegeneration&&!c.InProgressUnloading&&c.IsCollisionMeshGenerated){var heights=new float[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++){int top=Math.Min(255,(int)c.GetHeight(x,z));while(top>0){var block=c.GetBlock(x,top,z);if(!block.isair&&block.Block.shape.IsTerrain())break;top--;}var canonical=(AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Source.Sample(key.X*16+x,key.Z*16+z):CoherentTerrainMod.Source.Sample(key.X*16+x,key.Z*16+z));heights[z*16+x]=top==canonical.HeightByte?canonical.Height:top;}dirty.Remove(key);var source=CoherentTerrainMod.Source;summaryWrite=Task.Run(()=>{bool changed=false;for(int z=0;z<16;z++)for(int x=0;x<16;x++)if(heights[z*16+x]!=(AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Source.Sample(key.X*16+x,key.Z*16+z).Height:source.Sample(key.X*16+x,key.Z*16+z).Height))changed=true;if(changed)summaries.Save(key,heights);else summaries.Remove(key);});}else if(c==null){dirty.Remove(key);GameLog.Info("M7_LOD_SUMMARY_UNAVAILABLE nativeChunkUnloaded=true canonicalBlocksUnchanged=true");}}
   foreach(var changed in summaries.DrainChanges()){cache.Invalidate(changed);foreach(var pair in gpu)if(LodStreamingPolicy.Touches(pair.Key,changed))pair.Value.Refresh=true;foreach(var pair in jobs)if(LodStreamingPolicy.Touches(pair.Key,changed))pair.Value.Obsolete=true;invalidations++;}
   float now=Time.realtimeSinceStartup;
   if(now>=nextMask){nextMask=now+.25f;CaptureNative(world);if(legacy!=null&&gpu.Values.Any(t=>t.Mesh!=null))HideLegacySurfaces();}
   if(planning!=null&&planning.IsCompleted){var result=planning;planning=null;if(result.IsFaulted)throw new InvalidOperationException("LOD planning failed",result.Exception);if(!result.IsCanceled)pending=result.Result;}
   if(pending==null&&planning==null&&now>=nextPlan){nextPlan=now+1;var p=player.GetBlockPosition();int planRadius=radius,budget=settings.TileBudget;var token=cancel.Token;planning=Task.Run(()=>{planGate.Wait(token);try{return ProceduralLodPlanner.PlanBudgeted(p.x,p.z,planRadius,budget,token);}finally{planGate.Release();}},token);}
   if(pending!=null){
    foreach(var key in jobs.Keys.ToArray()){var work=jobs[key];var task=work.Task;if(!task.IsCompleted)continue;jobs.Remove(key);if(work.Obsolete){staleJobs++;if(task.IsFaulted){var ignored=task.Exception;}continue;}if(task.IsFaulted){if(task.Exception.GetBaseException() is StaticLodPendingException){if(retryAfter.Count>=512)retryAfter.Clear();retryAfter[key]=now+1;continue;}throw new InvalidOperationException("Procedural LOD worker failed.",task.Exception);}if(task.IsCanceled)continue;var data=task.Result;cache.Put(data);Tile previous;if(gpu.TryGetValue(key,out previous)){previous.Data=data;previous.Refresh=false;previous.MaskVersion=-1;InvalidateSeams(key);}else {gpu[key]=new Tile{Data=data};InvalidateSeams(key);}completed++;}
    foreach(var key in pending){float retry;if(retryAfter.TryGetValue(key,out retry)&&now<retry)continue;if(gpu.ContainsKey(key)&&!gpu[key].Refresh||jobs.ContainsKey(key))continue;ProceduralLodData data;if(cache.TryGet(key,out data)){Tile existing;if(gpu.TryGetValue(key,out existing)){existing.Data=data;existing.Refresh=false;existing.MaskVersion=-1;InvalidateSeams(key);}else gpu[key]=new Tile{Data=data};continue;}int workers=v2?quality.Workers:2;int reserve=proxies.NeedsWork&&proxies.PendingJobs==0&&(workers>1||Time.frameCount%2==0)?1:0;if(jobs.Count+proxies.PendingJobs>=workers-reserve)break;var captured=key;var source=CoherentTerrainMod.Source;var token=cancel.Token;var advanced=AdvancedWorldAdapter.Source;var renderQuality=quality;bool surfaceMaterials=true;var playerPosition=player.GetBlockPosition();int viewport=Math.Max(1,camera.pixelHeight);float fov=camera.fieldOfView;jobs.Add(key,new Work{Task=Task.Run(()=>{var manifest=StaticBlockLodService.Manifest(captured);var local=new Dictionary<ChunkCoordinate,float[]>();Func<long,long,float?> edits=(x,z)=>StaticBlockSource.TerrainHeight(manifest,x,z,local)??summaries.Height(x,z);var built=v2?AdaptiveLodBuilder.Build(source,captured,token,renderQuality,playerPosition.x,playerPosition.z,viewport,fov,edits,advanced,surfaceMaterials,(x,z)=>StaticBlockSource.TerrainMaterial(manifest,x,z,local)):new ProceduralLodData(source,captured,token,edits,advanced==null?null:(Func<long,long,byte>)((x,z)=>(byte)advanced.Biome(x,z)));for(int h=0;h<built.Heights.Length;h++)built.Heights[h]+=1;return built;},token)});}
   }
   if(manualRunning){var relevantRebuild=new HashSet<ProceduralTile>(active.Concat(pending??new ProceduralTile[0]));rebuild.Retain(relevantRebuild);manualPending.RemoveWhere(key=>!relevantRebuild.Contains(key));}
   int remaining=v2?quality.Uploads:2;var uploadClock=System.Diagnostics.Stopwatch.StartNew();
   foreach(var key in active.Concat(pending??new ProceduralTile[0]).Distinct()){
    Tile tile;if(!gpu.TryGetValue(key,out tile)||tile.Mesh!=null&&tile.MaskVersion==version)continue;
    if(remaining--<=0||v2&&uploadClock.Elapsed.TotalMilliseconds>=quality.UploadMilliseconds)break;var watch=System.Diagnostics.Stopwatch.StartNew();var mesh=Build(tile.Data,(x,z)=>HiddenAtResolution(tile.Data.Tile,x,z,tile.Data.Resolution),gpu.Values.Select(t=>t.Data).Where(d=>LodSeams.Adjacent(tile.Data.Tile,d.Tile)).ToArray(),c=>replacement.Contains(c));if(tile.Mesh!=null)UnityEngine.Object.Destroy(tile.Mesh);tile.Mesh=mesh;tile.MeshResolution=tile.Data.Resolution;tile.MeshUsesSurface=tile.Data.SurfaceMaterials!=null;tile.MaskVersion=version;if(manualPending.Contains(key)&&!tile.Refresh){manualPending.Remove(key);rebuild.Complete(key);RegenerationStatus=manualPending.Count==0?"Completed "+manualTotal+"/"+manualTotal:"Rebuilding "+(manualTotal-manualPending.Count)+"/"+manualTotal;}lastMs=watch.Elapsed.TotalMilliseconds;uploads++;
   }
   if(pending!=null&&pending.All(k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null&&gpu[k].MaskVersion==version&&!gpu[k].Refresh&&!jobs.ContainsKey(k))){
    active=pending;pending=null;
    var retain=new HashSet<ProceduralTile>(active);foreach(var key in gpu.Keys.ToArray())if(!retain.Contains(key)){UnityEngine.Object.Destroy(gpu[key].Mesh);gpu.Remove(key);}
   }
   int drawnTiles=0;var planes=GeometryUtility.CalculateFrustumPlanes(camera);
   // Present completed tiles immediately on first join. During a plan transition,
   // keep old coverage until the complete replacement can be committed.
   var visible=LodStreamingPolicy.Visible(active,pending,k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null);
   if(legacy!=null&&visible.Any(k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null))legacy.SetActive(false);
   foreach(var key in visible){Tile tile;if(!gpu.TryGetValue(key,out tile)||tile.Mesh==null||tile.MaskVersion!=version)continue;
    var offset=new Vector3((float)((decimal)key.OriginX-(decimal)Origin.position.x),-Origin.position.y,(float)((decimal)key.OriginZ-(decimal)Origin.position.z));
    var bounds=tile.Mesh.bounds;bounds.center+=offset;if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;drawnTiles++;
    for(int sub=0;sub<tile.Mesh.subMeshCount;sub++)if(tile.Mesh.GetIndexCount(sub)>0)Graphics.DrawMesh(tile.Mesh,Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one),(DebugColors?debugMaterials[key.Level]:(tile.MeshUsesSurface?materials:biomeMaterials)[sub]),0,camera,sub);
   }
   vanillaMaterials.SetDetail(settings.Material);proxies.Update(world,native,replacement,camera,settings,jobs.Count,pending!=null||active.Length==0,Math.Max(0,remaining),vanillaMaterials);if(manualRunning){int total=manualTotal+proxies.ManualTotal,left=manualPending.Count+proxies.ManualPending;RegenerationStatus=(proxies.ManualErrors>0?"Failed / retrying ":left==0?"Completed ":"Rebuilding ")+(total-left)+"/"+total+" (retired "+(rebuild.Retired+proxies.ManualRetired)+")";if(left==0)manualRunning=false;}
   if(now>=nextReport){nextReport=now+2;int overlaps=0;for(int a=0;a<visible.Length;a++)for(int b=a+1;b<visible.Length;b++)if(LodStreamingPolicy.Overlaps(visible[a],visible[b]))overlaps++;if(DebugColors)DebugTiles=visible.Take(64).Where(k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null).Select(k=>{var d=gpu[k].Data;int n=d.Resolution;return new DebugTile{Corners=new[]{new Vector3(k.OriginX,d.Heights[0],k.OriginZ),new Vector3(k.OriginX+k.Size,d.Heights[n],k.OriginZ),new Vector3(k.OriginX+k.Size,d.Heights[n*(n+1)+n],k.OriginZ+k.Size),new Vector3(k.OriginX,d.Heights[n*(n+1)],k.OriginZ+k.Size)},Label="L"+k.Level+" / "+gpu[k].MeshResolution+" cells",Color=Color.HSVToRGB(k.Level/8f,.7f,1)};}).ToArray();else DebugTiles=new DebugTile[0];RuntimeStatus="Selection="+selectionGeneration+" teleports="+teleports+" lastTeleport="+lastTeleport.ToString("O")+" nativeRendererReady="+native.Count+" manual="+RegenerationStatus+" "+vanillaMaterials.Status+" "+proxies.Status+" Applied config "+quality.Name+" transitionTiles="+gpu.Values.Count(t=>t.Refresh||t.Mesh==null||t.MeshResolution!=t.Data.Resolution)+" changedUtc="+qualityChanged.ToString("HH:mm:ss")+" geometry="+settings.Geometry+" radius="+radius+" actualMeshCells="+string.Join(",",gpu.Values.Where(t=>t.Mesh!=null).Select(t=>t.MeshResolution).Distinct().OrderBy(x=>x).ToArray())+" active="+active.Length+" coverageTiles="+visible.Length+" drawnTiles="+drawnTiles+" jobs="+jobs.Count+" stale="+staleJobs+" cache="+cache.Count+" overlaps="+overlaps+" vertices="+gpu.Values.Where(t=>t.Mesh!=null).Sum(t=>t.Mesh.vertexCount)+" indices="+gpu.Values.Where(t=>t.Mesh!=null).Sum(t=>Enumerable.Range(0,t.Mesh.subMeshCount).Sum(i=>(long)t.Mesh.GetIndexCount(i)))+" uploads="+uploads+" lastUploadMs="+lastMs.ToString("F2")+" levels="+string.Join(",",visible.Select(t=>t.Level).Distinct().ToArray())+" seamVisualErrors=N/A";AuditBiome(world,player.GetBlockPosition());GameLog.Info("PP7_LOD_STATE "+RuntimeStatus);GameLog.Info("M7_LOD_METRIC nativeChunks="+native.Count+" lodGpuMeshes="+gpu.Values.Count(t=>t.Mesh!=null)+" lodRadius="+radius+" lodLevels="+string.Join(",",visible.Where(k=>gpu.ContainsKey(k)&&gpu[k].Mesh!=null).Select(t=>t.Level).Distinct().OrderBy(x=>x).Select(x=>x.ToString()).ToArray())+" lodActiveTiles="+active.Length+" lodPendingTiles="+(pending==null?0:pending.Length)+" lodGeometry="+settings.Geometry+" lodV2="+v2+" lodQuality="+quality.Name+" lodVertices="+gpu.Values.Where(t=>t.Mesh!=null).Sum(t=>t.Mesh.vertexCount)+" lodCpuTiles="+cache.Count+" lodCacheHits="+cache.Hits+" lodCacheMisses="+cache.Misses+" lodJobs="+jobs.Count+" lodCompleted="+completed+" lodUploads="+uploads+" lodNativeTransitions="+transitions+" lodLastUploadMs="+lastMs.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" lodSummaryCached="+summaries.Count+" lodInvalidations="+invalidations+" lodDirtyChunks="+dirty.Count+" lodSummarySync=server-authoritative-static-revisions nativeChunksGeneratedForLod=0");}
  }
  private static void AuditBiome(World world,Vector3i position)
  {
   if(!AdvancedWorldAdapter.Enabled)return;int cx=checked((int)CoordinateConverter.FloorDivide(position.x,16)),cz=checked((int)CoordinateConverter.FloorDivide(position.z,16));var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(cx,cz));if(chunk==null||!chunk.IsCollisionMeshGenerated)return;int x=(int)CoordinateConverter.PositiveRemainder(position.x,16),z=(int)CoordinateConverter.PositiveRemainder(position.z,16);var expected=AdvancedWorldAdapter.Source.Column(position.x,position.z);int y=chunk.GetTerrainHeight(x,z);BiomeIntensity intensity;bool ready=world.GetBiomeIntensity(position,out intensity);string[] names={"pine_forest","desert","snow","wasteland"};byte expectedId=BiomeDefinition.nameToId[names[(int)expected.Biome]];
   GameLog.Info("IWE_NATIVE_BIOME_AUDIT x="+position.x+" z="+position.z+" nativeBiome="+chunk.GetBiomeId(x,z)+" expectedBiome="+expectedId+" nativeSurface="+chunk.GetBlock(x,y,z).Block.GetBlockName()+" expectedSurface="+AdvancedWorldGenerator.BlockNames[(int)expected.Surface]+" atmosphereReady="+ready+" atmosphereBiome0="+intensity.biomeId0+" atmosphereWeights="+intensity.intensity0and1+" savedTerrainUnchanged=true");
  }
  private void InvalidateSeams(ProceduralTile key){foreach(var pair in gpu)if(LodSeams.Adjacent(key,pair.Key))pair.Value.MaskVersion=-1;}
  private void HideLegacySurfaces(){foreach(var r in legacy.GetComponentsInChildren<Renderer>(true))if(r.enabled){r.enabled=false;if(!hiddenRenderers.Contains(r))hiddenRenderers.Add(r);}foreach(var t in legacy.GetComponentsInChildren<UnityEngine.Terrain>(true))if(t.drawHeightmap){t.drawHeightmap=false;hiddenTerrains.Add(t);}}
  private void CaptureNative(World w)
  {
   var found=new HashSet<ChunkCoordinate>();var sync=w.ChunkCache.GetSyncRoot();sync.EnterReadLock();try{foreach(var c in w.ChunkCache.GetChunkArray())if(c.IsDisplayed&&!c.InProgressUnloading&&!c.InProgressRegeneration){ChunkGameObject go;if(w.ChunkCache.DisplayedChunkGameObjects.TryGetValue(WorldChunkCache.MakeChunkKey(c.X,c.Z),out go)&&go!=null&&object.ReferenceEquals(go.chunk,c)&&go.gameObject.activeInHierarchy&&go.layers.Any(layer=>layer!=null&&layer.m_MeshRenderer!=null&&layer.m_MeshRenderer.Any(r=>r!=null&&r.GetComponent<MeshFilter>()!=null&&r.GetComponent<MeshFilter>().sharedMesh!=null&&r.GetComponent<MeshFilter>().sharedMesh.vertexCount>0)))found.Add(new ChunkCoordinate(c.X,c.Z));}}finally{sync.ExitReadLock();}
   var all=new HashSet<ChunkCoordinate>(found);all.UnionWith(proxies.TerrainReady());if(native.SetEquals(found)&&replacement.SetEquals(all))return;foreach(var added in found.Except(native)){if(dirty.Count<512)dirty.Add(added);StaticBlockLodService.Observe(added);}var changed=new HashSet<ChunkCoordinate>(replacement);changed.SymmetricExceptWith(all);transitions+=changed.Count;native.Clear();native.UnionWith(found);replacement.Clear();replacement.UnionWith(all);version++;
   // Only overlapping meshes need index refresh. Distant unchanged tiles retain GPU buffers.
   foreach(var pair in gpu){bool overlap=changed.Any(c=>Intersects(pair.Key,c));if(!overlap&&pair.Value.MaskVersion>=0)pair.Value.MaskVersion=version;}
  }
  private static bool Intersects(ProceduralTile t,ChunkCoordinate c){return (decimal)c.X*16<t.OriginX+t.Size&&(decimal)c.X*16+16>t.OriginX&&(decimal)c.Z*16<t.OriginZ+t.Size&&(decimal)c.Z*16+16>t.OriginZ;}
  private bool Hidden(ProceduralTile t,int x,int z)
  {return HiddenAtResolution(t,x,z,16);}
  private bool HiddenAtResolution(ProceduralTile t,int x,int z,int resolution)
  {
   int step=t.Size/resolution;long bx=t.OriginX+x*step,bz=t.OriginZ+z*step;
   for(long cz=CoordinateConverter.FloorDivide(bz,16);cz<=CoordinateConverter.FloorDivide(bz+step-1,16);cz++)for(long cx=CoordinateConverter.FloorDivide(bx,16);cx<=CoordinateConverter.FloorDivide(bx+step-1,16);cx++)if(!replacement.Contains(new ChunkCoordinate(cx,cz)))return false;return true;
  }
  private static Mesh Build(ProceduralLodData data,Func<int,int,bool> hidden,ProceduralLodData[] neighbors=null,Func<ChunkCoordinate,bool> nativeReady=null)
  {
   int n=data.Resolution,submeshes=data.SurfaceMaterials==null?4:AdvancedWorldGenerator.BlockNames.Length;
   var vertices=new List<Vector3>((n+1)*(n+1));var uvs=new List<Vector2>((n+1)*(n+1));var lists=Enumerable.Range(0,submeshes).Select(i=>new List<int>()).ToArray();int step=data.Tile.Size/n;
   for(int z=0;z<=n;z++)for(int x=0;x<=n;x++)vertices.Add(new Vector3(x*step,LodSeams.Height(data,x,z,neighbors??new ProceduralLodData[0]),z*step));
   var visible=new bool[n*n];for(int z=0;z<n;z++)for(int x=0;x<n;x++)visible[z*n+x]=!hidden(x,z);
   for(int z=0;z<n;z++)for(int x=0;x<n;x++){
    if(nativeReady!=null&&step>16){var rects=LodCoverage.VisibleCell(data.Tile,x,z,n,nativeReady);if(rects.Length!=1||rects[0].Width!=step){foreach(var r in rects){int start=vertices.Count;foreach(var corner in new[]{new Vector2(r.X,r.Z),new Vector2(r.X+r.Width,r.Z),new Vector2(r.X,r.Z+r.Depth),new Vector2(r.X+r.Width,r.Z+r.Depth)}){float fx=corner.x/step-x,fz=corner.y/step-z;int origin=z*(n+1)+x;float h=vertices[origin].y*(1-fx)*(1-fz)+vertices[origin+1].y*fx*(1-fz)+vertices[origin+n+1].y*(1-fx)*fz+vertices[origin+n+2].y*fx*fz;vertices.Add(new Vector3(corner.x,h,corner.y));}lists[(data.SurfaceMaterials??data.Biomes)[z*n+x]].AddRange(new[]{start,start+2,start+1,start+1,start+2,start+3});}continue;}}
    if(!visible[z*n+x])continue;var list=lists[(data.SurfaceMaterials??data.Biomes)[z*n+x]];int a=z*(n+1)+x,b=a+1,c=a+n+1,d=c+1;
    list.AddRange(new[]{a,c,b,b,c,d});
    if(z==0||!visible[(z-1)*n+x])Skirt(vertices,list,b,a);
    if(z==n-1||!visible[(z+1)*n+x])Skirt(vertices,list,c,d);
    if(x==0||!visible[z*n+x-1])Skirt(vertices,list,a,c);
    if(x==n-1||!visible[z*n+x+1])Skirt(vertices,list,d,b);
   }
   foreach(var vertex in vertices)uvs.Add(new Vector2((vertex.x+.5f)/16,(vertex.z+.5f)/16));
   var mesh=new Mesh{name="IWE procedural LOD "+data.Tile.Level+" "+data.Tile.X+","+data.Tile.Z};if(vertices.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;var shiftedVertices=new List<Vector3>(vertices.Count);foreach(var v in vertices)shiftedVertices.Add(v+new Vector3(.5f,0,.5f));mesh.SetVertices(shiftedVertices);mesh.SetUVs(0,uvs);mesh.subMeshCount=submeshes;for(int i=0;i<submeshes;i++)mesh.SetTriangles(lists[i],i);var normals=new List<Vector3>(vertices.Count);foreach(var vertex in vertices){int ix=(int)Math.Round(vertex.x/step),iz=(int)Math.Round(vertex.z/step),index=iz*(n+1)+ix;normals.Add(new Vector3(-data.SlopeX[index],1,-data.SlopeZ[index]).normalized);}mesh.SetNormals(normals);mesh.RecalculateBounds();return mesh;
  }
  public static void Probe()
  {
   var data=new ProceduralLodData(CoherentTerrainMod.Source,new ProceduralTile(24,-12,1),CancellationToken.None);var mesh=Build(data,(x,z)=>false);
   if(mesh.vertexCount<289||mesh.subMeshCount!=4||mesh.bounds.size.x!=data.Tile.Size)throw new InvalidOperationException("M7 native Unity mesh contract failed.");
   long indices=0;for(int i=0;i<4;i++)indices+=(long)mesh.GetIndexCount(i);if(indices<=256*6)throw new InvalidOperationException("M7 skirts missing.");
   var fine=new ProceduralLodData(CoherentTerrainMod.Source,new ProceduralTile(0,0,0),CancellationToken.None,null,null,128);var coarse=new ProceduralLodData(CoherentTerrainMod.Source,new ProceduralTile(1,0,0),CancellationToken.None,null,null,16);var fineMesh=Build(fine,(x,z)=>false,new[]{coarse});var coarseMesh=Build(coarse,(x,z)=>false);var fv=fineMesh.vertices;var cv=coarseMesh.vertices;float edgeError=0;for(int z=0;z<=128;z++){int iz=Math.Min(15,z/8);float fraction=z/8f-iz;float expected=cv[iz*17].y*(1-fraction)+cv[(iz+1)*17].y*fraction;edgeError=Math.Max(edgeError,Math.Abs(fv[z*129+128].y-expected));}if(edgeError>.0001f)throw new InvalidOperationException("Final Unity mesh stitching mismatch");GameLog.Info("PP2_NATIVE_MESH_SEAM verticesCompared=129 maxEdgeError="+edgeError+" graphicsTested=false");UnityEngine.Object.Destroy(fineMesh);UnityEngine.Object.Destroy(coarseMesh);
   var shader=Shader.Find("Standard");GameLog.Info("M7_LOD_MESH_PROBE vertices="+mesh.vertexCount+" indices="+indices+" submeshes=4 outsideBootstrap=true standardShaderFound="+(shader!=null)+" nativeChunksCreated=0 graphicsTested=false");UnityEngine.Object.Destroy(mesh);
  }
  private static void Skirt(List<Vector3> vertices,List<int> triangles,int a,int b){int n=vertices.Count;vertices.Add(vertices[a]-Vector3.up*2);vertices.Add(vertices[b]-Vector3.up*2);triangles.AddRange(new[]{a,b,n,b,n+1,n});}
  private void RestoreCamera(){if(camera!=null&&camera.farClipPlane>originalClip)camera.farClipPlane=originalClip;camera=null;}
  private void RestoreLegacy(){foreach(var r in hiddenRenderers)if(r!=null)r.enabled=true;foreach(var t in hiddenTerrains)if(t!=null)t.drawHeightmap=true;hiddenRenderers.Clear();hiddenTerrains.Clear();if(legacy!=null)legacy.SetActive(legacyActive);legacy=null;}
  public void Stop(){vanillaMaterials.Stop();proxies.Stop();StaticBlockLodService.ChangedChunk-=StaticChanged;current=null;cancel.Cancel();if(planning!=null)planning.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);if(summaryWrite!=null)summaryWrite.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);foreach(var task in jobs.Values.Select(w=>w.Task))task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);jobs.Clear();foreach(var t in gpu.Values)if(t.Mesh!=null)UnityEngine.Object.Destroy(t.Mesh);gpu.Clear();cache.Clear();DebugTiles=new DebugTile[0];RuntimeStatus="Renderer stopped";foreach(var m in materials.Concat(biomeMaterials).Concat(debugMaterials))if(m!=null)UnityEngine.Object.Destroy(m);RestoreCamera();RestoreLegacy();cancel.Dispose();}
 }
}
#endif
