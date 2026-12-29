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
 /// <summary>
 /// Unity side of the distant landscape. LodStreamer decides and computes on
 /// workers; this class observes the game (camera, native chunks, saved changes),
 /// uploads finished arrays inside a frame budget and draws them. All Unity
 /// calls run in the existing UnityUpdate / world shutdown handlers.
 /// </summary>
 internal sealed class ProceduralDistantRenderer
 {
  private readonly LodWorkBudget workBudget=new LodWorkBudget(Environment.ProcessorCount);private double mainLodMs;private int uploadBacklog;
  [Serializable]private sealed class PerformanceReport{public string world,profile,build,renderer,quality,gpuBackend="CPU data / native GPU instancing";public int logicalCpus,workers,ceiling,planned,coarse,refined,pendingBuilds,pendingUploads,objectBuilds;public double frameMs,mainLodMs,uploadBudgetMs;public long managedBytes;}
  public static string PerformanceJson(){var c=current;if(c==null)return "null";var source=AdvancedWorldAdapter.Source;int coarse=c.streamer==null?0:c.streamer.Coarse,planned=c.streamer==null?0:c.streamer.Planned;string report=JsonUtility.ToJson(new PerformanceReport{world=InfiniteNativeWorldAdapter.BoundWorldId,profile=source==null?"unavailable":AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,source.Features,source.CityDensity,source.Settings),build=BuildIdentity.Id,renderer=SystemInfo.graphicsDeviceType.ToString(),quality=c.settings.Profile,logicalCpus=c.workBudget.LogicalCpus,workers=c.workBudget.Workers,ceiling=c.workBudget.Ceiling,planned=planned,coarse=coarse,refined=planned-coarse,pendingBuilds=c.streamer==null?0:c.streamer.Jobs,pendingUploads=c.uploadBacklog,objectBuilds=c.objects.PendingJobs,frameMs=c.workBudget.FrameMilliseconds,mainLodMs=c.mainLodMs,uploadBudgetMs=c.workBudget.UploadMilliseconds,managedBytes=GC.GetTotalMemory(false)});return report.Substring(0,report.Length-1)+",\"stages\":"+(c.streamer==null?"[]":c.streamer.Timings.Json())+"}";}
  private sealed class Tile{public Mesh Ground,Water,Trees,Props;public VanillaTerrainMap Surface;public ChunkCoordinate[] Cut;public Bounds Bounds;public long Triangles;}
  private readonly Dictionary<ProceduralTile,Tile> gpu=new Dictionary<ProceduralTile,Tile>();private LodStreamer streamer;private LodTileStore store;private LodEditLedger ledger;private Task ledgerWrite;private readonly LodStageTimings timings=new LodStageTimings();
  private static ProceduralDistantRenderer current;public static bool DebugColors;public static int SurfaceDiagnostic=0;public static bool FreezeSelection=false;private static bool recoveryRequested,recoveryBuilding;private bool recovering;public sealed class DebugTile{public Vector3[] Corners;public string Label;public Color Color;}public static DebugTile[] DebugTiles=new DebugTile[0];public static string RuntimeStatus="Renderer not attached";public static string RegenerationStatus="Idle";private readonly List<Renderer> hiddenRenderers=new List<Renderer>();private readonly List<UnityEngine.Terrain> hiddenTerrains=new List<UnityEngine.Terrain>();
  private readonly VanillaLodMaterials vanillaMaterials=new VanillaLodMaterials();private readonly StaticBlockProxies proxies;private readonly StaticObjectLod objects;private readonly TreeImpostors impostors=new TreeImpostors();private DistantWater water;private readonly Material propMaterial;private readonly Texture2D palette;private readonly Material[] materials,debugMaterials;
  private LodGraphicsSettings settings;private int settingsRevision;private bool wasEnabled=true,manualRunning;private int manualTotal;private long frozenX,frozenZ,previousX,previousZ,teleports,uploads,failedUploads,rebaseEvents;private bool positioned,frozen;private Vector3 previousOrigin;private double lastUploadMs;private string lastFailure="none";
  private HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>();private LodMasks masks=LodMasks.None;private float nextMask,nextReport,nextObjectWork,nextLedger;private readonly Plane[] planes=new Plane[6];private long transitions;
  private Camera camera;private float originalClip;private GameObject legacy;private bool legacyActive;
  public static void RegenerateLoaded(){if(current==null){if(GameManager.Instance!=null&&GameManager.Instance.World!=null){SurfaceDiagnostic=0;FreezeSelection=false;recoveryRequested=true;RegenerationStatus="Preparing: renderer recovery";}else RegenerationStatus="Idle: no active IWE world";return;}current.RequestRegeneration();}
  public static void Recover(bool ___worldReady,ref bool ___lodFailed){if(!recoveryRequested||!___worldReady)return;recoveryRequested=false;recoveryBuilding=true;___lodFailed=false;SurfaceDiagnostic=0;FreezeSelection=false;GameLog.Info("IWE_LOD_MANUAL_RECOVERY nativeWorldBlocksUnchanged=true");}
  private void RequestRegeneration(){recovering=false;manualRunning=true;proxies.Regenerate(native);objects.Regenerate();vanillaMaterials.RequestRefresh();if(streamer!=null){streamer.Regenerate();manualTotal=streamer.Planned;}RegenerationStatus="Rebuilding 0/"+manualTotal;}
  public static void Install(Harmony harmony){harmony.Patch(typeof(CoherentTerrainMod).GetMethod("Update",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance),prefix:new HarmonyMethod(typeof(ProceduralDistantRenderer).GetMethod("Recover")));LodClientSettings.Initialize();if(LodClientSettings.DebugOverrides&&Environment.GetEnvironmentVariable("IWE_PROCEDURAL_LOD")=="0")return;Environment.SetEnvironmentVariable("IWE_PROCEDURAL_LOD","1");if(!InfiniteNativeWorldAdapter.Enabled)return;var target=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});RuntimeGuard.RequirePatchTarget(target);harmony.Patch(target,postfix:new HarmonyMethod(typeof(ProceduralDistantRenderer).GetMethod("Changed")));}
  public static void Changed(List<BlockChangeInfo> __1){if(current==null||!InfiniteNativeWorldAdapter.DiagnosticScope)return;foreach(var change in __1){var p=change.blockValueRef.BlockPosition;current.StaticChanged(new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16)));}}
  private static string Fingerprint(){return AdvancedWorldAdapter.Enabled?AdvancedWorldProfile.Fingerprint(CoherentTerrainMod.Source.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings):CoherentTerrainMod.Source.Profile.Fingerprint;}
  public ProceduralDistantRenderer()
  {
   settings=LodClientSettings.Current;settingsRevision=LodClientSettings.Revision;var standard=Shader.Find("Standard");if(standard==null||!standard.isSupported)throw new InvalidOperationException("Supported built-in Standard shader unavailable; procedural LOD disabled.");var shader=VanillaLodMaterials.ResolveTerrainShader();
   materials=new Material[AdvancedWorldGenerator.BlockNames.Length];for(int i=0;i<materials.Length;i++)materials[i]=new Material(shader){name="IWE native-derived surface "+i,color=Color.white};
   debugMaterials=new Material[8];for(int level=0;level<8;level++){debugMaterials[level]=new Material(standard){color=Color.HSVToRGB(level/8f,.65f,.8f)};debugMaterials[level].SetFloat("_Glossiness",0);}
   // One texel per tone, never filtered: neighbouring tones have nothing to do with each other.
   var rgb=LodTone.Texels();var pixels=new Color32[LodTone.Size*LodTone.Size];for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(rgb[i*3],rgb[i*3+1],rgb[i*3+2],255);palette=new Texture2D(LodTone.Size,LodTone.Size,TextureFormat.RGBA32,false,false){name="IWE distant building tones",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point,anisoLevel=0};palette.SetPixels32(pixels);palette.Apply(false,true);
   propMaterial=new Material(shader){name="IWE distant buildings",mainTexture=palette,color=Color.white,renderQueue=1998};VanillaLodMaterials.ConfigureTerrain(propMaterial);
   proxies=new StaticBlockProxies();objects=new StaticObjectLod();recovering=recoveryBuilding;recoveryBuilding=false;current=this;StaticBlockLodService.ChangedChunk+=StaticChanged;
   GameLog.Info("M7_LOD_RENDERER_READY radius="+settings.Radius+" source=shared-generator nativeChunksRequired=false coverage=circle maxPlanTiles="+settings.TileBudget+" tileFormat="+LodTileBuilder.Version+" quality="+settings.Profile);
  }
  // Needs the installed block and texture tables, therefore not in the constructor.
  private void Attach()
  {
   // A new streamer knows nothing yet; the next capture hands over everything.
   masks=LodMasks.None;nextMask=0;
   string root=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE"),world=InfiniteNativeWorldAdapter.BoundWorldId,profile=Fingerprint();bool natural=CoherentTerrainMod.Source.Natural!=null;string generator=(natural?BuildIdentity.NaturalGenerationId:BuildIdentity.AdvancedGenerationId)+"/"+BuildIdentity.TerrainAlgorithmId;
   store=new LodTileStore(Path.Combine(root,"LodTiles-v10",world),LodTileStore.Identity(world,profile,generator),256L<<20);ledger=new LodEditLedger(Path.Combine(root,"LodEdits-v1",world+".edits"),world+"/"+profile);
   bool shared=AdvancedWorldAdapter.Enabled&&AdvancedWorldAdapter.Source!=null;var advanced=shared?AdvancedWorldAdapter.Source:new AdvancedWorldGenerator(CoherentTerrainMod.Source,false);var layers=AdvancedWorldAdapter.ResolveBlocks().Select(b=>checked((byte)b.Block.TerrainTAIndex)).ToArray();streamer=new LodStreamer(advanced,store,settings,shared?(Func<ProceduralTile,LodEditSet>)Edits:null,StaticBlockSource.Mass,layers){Impostors=impostors.Sheet};if(water==null)water=new DistantWater();
  }
  private readonly object editGate=new object();private readonly Dictionary<ChunkCoordinate,KeyValuePair<long,LodChunkEdit>> editMemory=new Dictionary<ChunkCoordinate,KeyValuePair<long,LodChunkEdit>>();private readonly Queue<ChunkCoordinate> editOrder=new Queue<ChunkCoordinate>();
  // Runs on workers. A chunk with a saved change is never drawn from the
  // generator: either its snapshot is known, or it stays empty until it is.
  private LodEditSet Edits(ProceduralTile key)
  {
   var rows=ledger.Touching(key);bool complete=true;bool previous=StaticBlockLodService.BackgroundReads;StaticBlockLodService.BackgroundReads=key.Level>2;
   try
   {
    try{foreach(var row in StaticBlockLodService.Manifest(key))if(row.Value>1){rows[row.Key]=row.Value;ledger.Remember(row.Key,row.Value);}}catch(StaticLodPendingException){complete=false;}
    if(rows.Count==0)return new LodEditSet(null,complete,0);var result=new Dictionary<ChunkCoordinate,LodChunkEdit>(rows.Count);long stamp=17;
    foreach(var row in rows)
    {
     KeyValuePair<long,LodChunkEdit> known;lock(editGate)editMemory.TryGetValue(row.Key,out known);long shown=known.Key;
     if(known.Value==null||known.Key!=row.Value){try{var edit=StaticBlockSource.Edit(StaticBlockLodService.Snapshot(row.Key,row.Value));known=new KeyValuePair<long,LodChunkEdit>(row.Value,edit);shown=row.Value;lock(editGate){if(!editMemory.ContainsKey(row.Key)){while(editOrder.Count>=8192)editMemory.Remove(editOrder.Dequeue());editOrder.Enqueue(row.Key);}editMemory[row.Key]=known;}}catch(StaticLodPendingException){complete=false;}}
     result[row.Key]=known.Value??new LodChunkEdit();unchecked{stamp+=(long)AdvancedWorldGenerator.Hash(row.Key.X,row.Key.Z,known.Value==null?-1:shown,77);}
    }
    return new LodEditSet(result,complete,stamp);
   }finally{StaticBlockLodService.BackgroundReads=previous;}
  }
  private void StaticChanged(ChunkCoordinate c){if(streamer!=null)streamer.Changed(c);}
  private void Configure(){if(settingsRevision==LodClientSettings.Revision)return;settings=LodClientSettings.Current;settingsRevision=LodClientSettings.Revision;FreezeSelection=false;if(streamer!=null)streamer.Configure(settings);manualRunning=false;RegenerationStatus="Idle: settings changed";RestoreCamera();}
  private void Release(){if(streamer!=null)streamer.Dispose();streamer=null;if(ledger!=null)ledger.Save();foreach(var tile in gpu.Values)FreeTile(tile);gpu.Clear();DebugTiles=new DebugTile[0];}

  public void Update(World world)
  {
   Configure();if(!settings.Enabled){if(wasEnabled){Release();RestoreCamera();RestoreLegacy();wasEnabled=false;}return;}wasEnabled=true;
   if(!vanillaMaterials.Bind(materials)){RuntimeStatus=vanillaMaterials.Status;return;}var player=world.GetPrimaryPlayer();if(player==null||player.playerCamera==null)return;
   // Sizes of the real tree models first, so that distant crowns do not change size later.
   if(!objects.MeasureTrees()||!impostors.Prepare())return;if(streamer==null)Attach();var clock=System.Diagnostics.Stopwatch.StartNew();float now=Time.realtimeSinceStartup;
   if(camera!=player.playerCamera){RestoreCamera();camera=player.playerCamera;originalClip=camera.farClipPlane;}DistantViewCamera.Request(camera,settings.Radius,settings.Haze);
   var position=player.GetBlockPosition();bool rebased=positioned&&Origin.position!=previousOrigin;if(rebased)rebaseEvents++;if(positioned&&LodCoverage.Movement(position.x,position.z,previousX,previousZ,256,rebased)==LodMovement.Teleport){StaticBlockLodService.SelectionChanged();teleports++;nextMask=0;}previousX=position.x;previousZ=position.z;previousOrigin=Origin.position;positioned=true;
   var driver=UnityDistantTerrainTest.Instance;if(driver!=null&&driver.unityTerrain!=null&&driver.unityTerrain.visibleParentObj!=null){var obj=driver.unityTerrain.visibleParentObj;if(legacy!=obj){RestoreLegacy();legacy=obj;legacyActive=obj.activeSelf;}if(gpu.Count>0)obj.SetActive(false);}
   uploadBacklog=streamer.WaitingUploads;bool loading=streamer.Jobs>0||uploadBacklog>0||objects.WantsSlot||proxies.NeedsWork;workBudget.Update(now,Time.unscaledDeltaTime*1000,settings,streamer.Coarse,uploadBacklog,loading,GC.GetTotalMemory(false));var runtime=settings.Copy();runtime.Workers=workBudget.Workers;runtime.BackgroundGenerationAllowed=workBudget.BackgroundAllowed;PlanWork.Threads=workBudget.Workers;
   if(now>=nextMask){nextMask=now+.25f;CaptureNative(world);if(legacy!=null&&gpu.Count>0)HideLegacySurfaces();}
   GeometryUtility.CalculateFrustumPlanes(camera,planes);
   // Other object jobs keep a share; without background time only visible changes are finished.
   int other=proxies.PendingJobs+objects.PendingJobs;bool objectSlot=workBudget.BackgroundAllowed&&LodWorkBudget.ReserveObjectSlot(workBudget.Workers,Time.frameCount,objects.WantsSlot,objects.PendingJobs)&&now>=nextObjectWork;int objectReserve=objectSlot?1:0;
   int workers=workBudget.BackgroundAllowed?Math.Max(other==0||workBudget.Workers>1?1:0,workBudget.Workers-other-objectReserve):0;if(!FreezeSelection||!frozen){frozenX=position.x;frozenZ=position.z;frozen=true;}streamer.Update(frozenX,frozenZ,now,workers,camera.pixelHeight,camera.fieldOfView,InView);
   foreach(var key in streamer.DrainRemoved()){Tile gone;if(gpu.TryGetValue(key,out gone)){FreeTile(gone);gpu.Remove(key);}}
   Upload(now);var cut=Draw();vanillaMaterials.SetDetail(settings.Material);
   proxies.Update(world,native,cut,camera,runtime,streamer.Jobs+objects.PendingJobs+objectReserve,streamer.Coarse>0,Math.Max(1,settings.Uploads),vanillaMaterials);objects.Update(world,native,camera,runtime,streamer.Jobs+proxies.PendingJobs);if(objectSlot&&objects.PendingJobs>0)nextObjectWork=now+.1f;
   if(ledgerWrite!=null&&ledgerWrite.IsCompleted)ledgerWrite=null;if(ledgerWrite==null&&now>=nextLedger){nextLedger=now+15;var l=ledger;ledgerWrite=Task.Run(()=>{l.Save();});}
   if(manualRunning||recovering){int left=streamer.Coarse,total=Math.Max(manualTotal,streamer.Planned);bool done=streamer.Settled&&proxies.ManualPending==0&&objects.ManualPending==0;RegenerationStatus=(done?"Completed ":proxies.ManualErrors>0?"Failed / retrying ":"Rebuilding ")+(total-left)+"/"+total;if(done)manualRunning=recovering=false;}
   mainLodMs=clock.Elapsed.TotalMilliseconds;timings.Observe("main-thread-lod",mainLodMs);timings.Observe("frame",Time.unscaledDeltaTime*1000);if(now>=nextReport){nextReport=now+2;Report(world,player.GetBlockPosition());}
  }
  private Bounds TileBounds(ProceduralTile key){return new Bounds(new Vector3((float)((decimal)key.OriginX-(decimal)Origin.position.x)+key.Size*.5f,128-Origin.position.y,(float)((decimal)key.OriginZ-(decimal)Origin.position.z)+key.Size*.5f),new Vector3(key.Size+32,296,key.Size+32));}
  private bool InView(ProceduralTile key){return GeometryUtility.TestPlanesAABB(planes,TileBounds(key));}
  private void Upload(float now)
  {
   int count=0,limit=Math.Min(8,Math.Max(settings.Uploads,(int)Math.Ceiling(workBudget.UploadMilliseconds)));var clock=System.Diagnostics.Stopwatch.StartNew();ProceduralTile key;LodTileMeshes data;
   while(count<limit&&(count==0||clock.Elapsed.TotalMilliseconds<workBudget.UploadMilliseconds)&&streamer.TryUpload(out key,out data))
   {
    count++;double start=clock.Elapsed.TotalMilliseconds;Tile next=null;try{next=Create(key,data);}catch(Exception failure){failedUploads++;lastFailure="upload: "+failure.Message;streamer.Rejected(key,now);continue;}
    Tile old;if(gpu.TryGetValue(key,out old))FreeTile(old);gpu[key]=next;streamer.Uploaded(key);uploads++;lastUploadMs=clock.Elapsed.TotalMilliseconds-start;
   }
   if(count>0)timings.Observe("terrain-upload-main-thread",clock.Elapsed.TotalMilliseconds);
  }
  private Tile Create(ProceduralTile key,LodTileMeshes data)
  {
   var tile=new Tile{Cut=data.Cut};try{tile.Ground=Upload(data.Terrain,"IWE distant ground "+key.Level+" "+key.X+","+key.Z);tile.Water=Upload(data.Water,"IWE distant water",true);tile.Trees=Upload(data.Trees,"IWE distant trees");tile.Props=Upload(data.Solids,"IWE distant buildings");tile.Surface=VanillaTerrainMap.Create(key,data,vanillaMaterials);
    bool any=false;foreach(var mesh in new[]{tile.Ground,tile.Water,tile.Trees,tile.Props})if(mesh!=null){if(any)tile.Bounds.Encapsulate(mesh.bounds);else tile.Bounds=mesh.bounds;any=true;}tile.Triangles=data.Terrain.Triangles+data.Water.Triangles+data.Trees.Triangles+data.Solids.Triangles;return tile;
   }catch{FreeTile(tile);throw;}
  }
  private static Mesh Upload(LodMesh data,string name,bool tangents=false)
  {
   if(data.Indices.Length==0)return null;int n=data.Vertices;var positions=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];for(int i=0;i<n;i++){positions[i]=new Vector3(data.Positions[i*3],data.Positions[i*3+1],data.Positions[i*3+2]);normals[i]=new Vector3(data.Normals[i*3],data.Normals[i*3+1],data.Normals[i*3+2]);uv[i]=new Vector2(data.Uv[i*2],data.Uv[i*2+1]);}
   var mesh=new Mesh{name=name,indexFormat=n>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};mesh.vertices=positions;mesh.normals=normals;mesh.uv=uv;if(tangents){var t=new Vector4[n];for(int i=0;i<n;i++)t[i]=new Vector4(1,0,0,-1);mesh.tangents=t;}mesh.triangles=data.Indices;mesh.RecalculateBounds();
   // The game never reads these meshes back; the system copy only costs memory.
   mesh.UploadMeshData(true);return mesh;
  }
  private int drawnTiles,drawCalls,foggedTiles;private long drawnTriangles;
  // Returns the chunks whose ground is cut out of what is on screen.
  private HashSet<ChunkCoordinate> Draw()
  {
   drawnTiles=drawCalls=foggedTiles=0;var eye=camera.transform.position;double seen=DistantViewCamera.Installed?DistantViewCamera.Visible+LodVisibility.Margin:1e9;drawnTriangles=0;var cut=new HashSet<ChunkCoordinate>();bool any=false;
   foreach(var row in gpu)
   {
    if(!streamer.IsShown(row.Key))continue;any=true;var tile=row.Value;foreach(var c in tile.Cut)cut.Add(c);var offset=new Vector3((float)((decimal)row.Key.OriginX-(decimal)Origin.position.x),-Origin.position.y,(float)((decimal)row.Key.OriginZ-(decimal)Origin.position.z));var bounds=tile.Bounds;bounds.center+=offset;if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;var nearest=bounds.ClosestPoint(eye)-eye;if(nearest.x*nearest.x+nearest.z*nearest.z>seen*seen){foggedTiles++;continue;}drawnTiles++;drawnTriangles+=tile.Triangles;var matrix=Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one);
    if(tile.Ground!=null){if(DebugColors||SurfaceDiagnostic!=0)Submit(tile.Ground,matrix,debugMaterials[row.Key.Level]);else{tile.Surface.Bind(vanillaMaterials);foreach(var material in tile.Surface.Materials)Submit(tile.Ground,matrix,material);}}
    if(tile.Props!=null)Submit(tile.Props,matrix,propMaterial);if(tile.Trees!=null)Submit(tile.Trees,matrix,impostors.Material);if(tile.Water!=null)Submit(tile.Water,matrix,water.Material,water.Overrides);
   }
   if(any&&legacy!=null)legacy.SetActive(false);return cut;
  }
  private void Submit(Mesh mesh,Matrix4x4 matrix,Material material,MaterialPropertyBlock overrides=null){drawCalls++;Graphics.DrawMesh(mesh,matrix,material,0,camera,0,overrides,UnityEngine.Rendering.ShadowCastingMode.Off,false);}
  private void CaptureNative(World w)
  {
   var found=new HashSet<ChunkCoordinate>();var sync=w.ChunkCache.GetSyncRoot();sync.EnterReadLock();try{foreach(var c in w.ChunkCache.GetChunkArray())if(c.IsDisplayed&&!c.InProgressUnloading&&!c.InProgressRegeneration){ChunkGameObject go;if(w.ChunkCache.DisplayedChunkGameObjects.TryGetValue(WorldChunkCache.MakeChunkKey(c.X,c.Z),out go)&&go!=null&&object.ReferenceEquals(go.chunk,c)&&go.gameObject.activeInHierarchy&&go.layers.Any(layer=>layer!=null&&layer.m_MeshRenderer!=null&&layer.m_MeshRenderer.Any(r=>r!=null&&r.enabled&&r.gameObject.activeInHierarchy&&r.GetComponent<MeshFilter>()!=null&&r.GetComponent<MeshFilter>().sharedMesh!=null&&r.GetComponent<MeshFilter>().sharedMesh.vertexCount>0)))found.Add(new ChunkCoordinate(c.X,c.Z));}}finally{sync.ExitReadLock();}
   foreach(var added in found)if(!native.Contains(added))StaticBlockLodService.Observe(added);var ready=proxies.TerrainReady();var trees=objects.OwnedTrees();
   var ground=new HashSet<ChunkCoordinate>(found);ground.UnionWith(ready);var crowns=new HashSet<ChunkCoordinate>(found);crowns.UnionWith(trees);if(!native.SetEquals(found))transitions++;native=found;
   // Unchanged sets keep their identity; the streamer compares nothing then.
   var next=new LodMasks(masks.Terrain.SetEquals(ground)?masks.Terrain:ground,masks.Water.SetEquals(found)?masks.Water:found,masks.Trees.SetEquals(crowns)?masks.Trees:crowns,masks.Buildings.SetEquals(ground)?masks.Buildings:ground);
   if(object.ReferenceEquals(next.Terrain,masks.Terrain)&&object.ReferenceEquals(next.Water,masks.Water)&&object.ReferenceEquals(next.Trees,masks.Trees)&&object.ReferenceEquals(next.Buildings,masks.Buildings))return;masks=next;streamer.SetMasks(next);
  }
  private static void AuditBiome(World world,Vector3i position)
  {
   if(!AdvancedWorldAdapter.Enabled)return;int cx=checked((int)CoordinateConverter.FloorDivide(position.x,16)),cz=checked((int)CoordinateConverter.FloorDivide(position.z,16));var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(cx,cz));if(chunk==null||!chunk.IsCollisionMeshGenerated)return;int x=(int)CoordinateConverter.PositiveRemainder(position.x,16),z=(int)CoordinateConverter.PositiveRemainder(position.z,16);var expected=AdvancedWorldAdapter.Source.Column(position.x,position.z);int y=chunk.GetTerrainHeight(x,z);BiomeIntensity intensity;bool ready=world.GetBiomeIntensity(position,out intensity);byte expectedId=NativeTerrainRendering.BiomeIdFor(expected.Biome);
   GameLog.Info("IWE_NATIVE_BIOME_AUDIT x="+position.x+" z="+position.z+" nativeBiome="+chunk.GetBiomeId(x,z)+" expectedBiome="+expectedId+" nativeSurface="+chunk.GetBlock(x,y,z).Block.GetBlockName()+" expectedSurface="+AdvancedWorldGenerator.BlockNames[(int)expected.Surface]+" atmosphereReady="+ready+" atmosphereBiome0="+intensity.biomeId0+" atmosphereWeights="+intensity.intensity0and1+" savedTerrainUnchanged=true");
  }
  /// <summary>What limits the view right now, for the HUD and the log.</summary>
  public static string ViewStatus="view not measured";private static readonly string[] compass={"N","NE","E","SE","S","SW","W","NW"};
  private void MeasureView(World world,Vector3i position)
  {
   var land=new System.Text.StringBuilder();var loaded=new System.Text.StringBuilder();int least=int.MaxValue,most=0;for(int i=0;i<8;i++)
   {
    double dx=Math.Sin(i*Math.PI/4),dz=Math.Cos(i*Math.PI/4);int far=streamer.ShownDistance(position.x,position.z,dx,dz);least=Math.Min(least,far);most=Math.Max(most,far);int near=0;while(near<1100&&native.Contains(new ChunkCoordinate(CoordinateConverter.FloorDivide((long)Math.Floor(position.x+dx*near),16),CoordinateConverter.FloorDivide((long)Math.Floor(position.z+dz*near),16))))near+=8;
    if(i>0){land.Append(' ');loaded.Append(' ');}land.Append(compass[i]).Append(far);loaded.Append(compass[i]).Append(near);
   }
   int around=0,waiting=0;var sync=world.ChunkCache.GetSyncRoot();sync.EnterReadLock();try{foreach(var c in world.ChunkCache.GetChunkArray()){around++;if(!c.IsDisplayed)waiting++;}}finally{sync.ExitReadLock();}
   int distance=GameUtils.GetViewDistance(),wanted=GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance);bool walled=world.ChunkCache.IsFixedSize;
   ViewStatus=DistantViewCamera.Status+" fov="+camera.fieldOfView.ToString("F0")+" aspect="+camera.aspect.ToString("F2")+" landShown="+least+".."+most+" ["+land+"] nativeSetting="+wanted+" nativeGranted="+distance+" nativeDisplayed="+native.Count+"/"+around+" nativeWaiting="+waiting+" nativeShown=["+loaded+"] lodPending="+streamer.Coarse+" lodJobs="+streamer.Jobs+" foggedTiles="+foggedTiles+" worldBounds="+(walled?"FIXED-SIZE limits native chunks":"none");
  }
  private void Report(World world,Vector3i position)
  {
   MeasureView(world,position);
   var shown=streamer.Shown.ToArray();var levels=string.Join(",",shown.GroupBy(k=>k.Level).OrderBy(g=>g.Key).Select(g=>g.Key+":"+g.Count()).ToArray());long triangles=gpu.Values.Sum(t=>t.Triangles);var s=streamer.Stats;
   RuntimeStatus="LOD tiles planned="+streamer.Planned+" shown="+shown.Length+" coarse="+streamer.Coarse+" levels="+levels+" drawnTiles="+drawnTiles+" drawCalls="+drawCalls+" drawnTriangles="+drawnTriangles+" residentTriangles="+triangles+" coverage=circle "+streamer.Disc.X+","+streamer.Disc.Z+" reach="+streamer.Disc.Reach+" "+ViewStatus+" jobs="+streamer.Jobs+" pendingUploads="+uploadBacklog+" previews="+s.Previews+" completed="+s.Completed+" meshed="+s.Meshed+" cancelled="+s.Cancelled+" memoryHits="+s.MemoryHits+" diskHits="+s.DiskHits+" diskMisses="+store.Misses+" diskRejected="+store.Rejected+" diskWriteFailures="+store.WriteFailures+" diskBytes="+store.Bytes+" tileMemoryBytes="+streamer.MemoryBytesUsed+" knownEdits="+ledger.Count+" editRetries="+s.EditRetries+" failed="+s.Failed+" failedUploads="+failedUploads+" lastFailure="+(s.LastFailure=="none"?lastFailure:s.LastFailure)+" teleports="+teleports+" originRebases="+rebaseEvents+" nativeChunks="+native.Count+" cutChunks="+masks.Terrain.Count+" nearTreeChunks="+masks.Trees.Count+" workers="+workBudget.Workers+"/"+workBudget.Ceiling+" logicalCpus="+workBudget.LogicalCpus+" frameMs="+workBudget.FrameMilliseconds.ToString("F2")+" mainLodMs="+mainLodMs.ToString("F2")+" lastUploadMs="+lastUploadMs.ToString("F2")+" uploadBudgetMs="+workBudget.UploadMilliseconds.ToString("F2")+" generationDeferred="+(!workBudget.BackgroundAllowed)+" materialMapTextureBytes="+gpu.Values.Sum(t=>t.Surface==null?0:t.Surface.Bytes)+" quality="+settings.Profile+" geometry="+settings.Geometry+" radius="+settings.Radius+" terrainShader="+VanillaLodMaterials.TerrainShaderStatus+" water="+(water==null?"pending":water.Status)+" treePictures="+impostors.Status+" manual="+RegenerationStatus+" "+vanillaMaterials.Status+" "+proxies.Status+" "+objects.Status+" stages="+streamer.Timings.Summary+" main="+timings.Summary;
   DebugTiles=!DebugColors?new DebugTile[0]:shown.Take(64).Select(k=>{var d=streamer.Data(k);int n=d.Cells;return new DebugTile{Corners=new[]{new Vector3(k.OriginX,d.At(0,0),k.OriginZ),new Vector3(k.OriginX+k.Size,d.At(n,0),k.OriginZ),new Vector3(k.OriginX+k.Size,d.At(n,n),k.OriginZ+k.Size),new Vector3(k.OriginX,d.At(0,n),k.OriginZ+k.Size)},Label="L"+k.Level+" / "+n+" cells",Color=Color.HSVToRGB(k.Level/8f,.7f,1)};}).ToArray();
   AuditBiome(world,position);GameLog.Info("PP7_LOD_STATE "+RuntimeStatus);GameLog.Info("M7_LOD_METRIC nativeChunks="+native.Count+" lodGpuMeshes="+gpu.Count+" lodRadius="+settings.Radius+" lodLevels="+string.Join(",",shown.Select(t=>t.Level).Distinct().OrderBy(v=>v).Select(v=>v.ToString()).ToArray())+" lodActiveTiles="+shown.Length+" lodPendingTiles="+streamer.Coarse+" lodQuality="+settings.Profile+" lodTriangles="+triangles+" lodCacheHits="+(s.MemoryHits+s.DiskHits)+" lodJobs="+streamer.Jobs+" lodCompleted="+s.Completed+" lodUploads="+uploads+" lodNativeTransitions="+transitions+" lodLastUploadMs="+lastUploadMs.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" lodSummarySync=server-authoritative-static-revisions nativeChunksGeneratedForLod=0");
  }
  private void HideLegacySurfaces(){foreach(var r in legacy.GetComponentsInChildren<Renderer>(true))if(r.enabled){r.enabled=false;if(!hiddenRenderers.Contains(r))hiddenRenderers.Add(r);}foreach(var t in legacy.GetComponentsInChildren<UnityEngine.Terrain>(true))if(t.drawHeightmap){t.drawHeightmap=false;hiddenTerrains.Add(t);}}
  public static void Probe()
  {
   var tile=LodTileBuilder.Build(AdvancedWorldAdapter.Source,new ProceduralTile(24,-12,1),LodTileStage.Landscape,32,1,CancellationToken.None);var data=LodMesher.Build(tile,new LodMeshOptions(),CancellationToken.None);var mesh=Upload(data.Terrain,"probe");if(mesh==null||mesh.vertexCount!=data.Terrain.Vertices)throw new InvalidOperationException("M7 native Unity mesh contract failed.");
   GameLog.Info("M7_LOD_MESH_PROBE vertices="+mesh.vertexCount+" triangles="+data.Terrain.Triangles+" outsideBootstrap=true standardShaderFound="+(Shader.Find("Standard")!=null)+" nativeChunksCreated=0 graphicsTested=false");UnityEngine.Object.Destroy(mesh);
  }
  private static void FreeTile(Tile tile){foreach(var mesh in new[]{tile.Ground,tile.Water,tile.Trees,tile.Props})if(mesh!=null)UnityEngine.Object.Destroy(mesh);tile.Ground=tile.Water=tile.Trees=tile.Props=null;if(tile.Surface!=null)tile.Surface.Dispose();tile.Surface=null;}
  private void RestoreCamera(){DistantViewCamera.Release();if(camera!=null&&camera.farClipPlane>originalClip)camera.farClipPlane=originalClip;camera=null;}
  private void RestoreLegacy(){foreach(var r in hiddenRenderers)if(r!=null)r.enabled=true;foreach(var t in hiddenTerrains)if(t!=null)t.drawHeightmap=true;hiddenRenderers.Clear();hiddenTerrains.Clear();if(legacy!=null)legacy.SetActive(legacyActive);legacy=null;}
  public void Stop(){Release();StaticBlockLodService.ChangedChunk-=StaticChanged;current=null;vanillaMaterials.Stop();proxies.Stop();objects.Stop();RuntimeStatus="Renderer stopped";foreach(var m in materials.Concat(debugMaterials).Concat(new[]{propMaterial}))if(m!=null)UnityEngine.Object.Destroy(m);UnityEngine.Object.Destroy(palette);impostors.Stop();if(water!=null)water.Destroy();RestoreCamera();RestoreLegacy();}
 }
}
#endif
