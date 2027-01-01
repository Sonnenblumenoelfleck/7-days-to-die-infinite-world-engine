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
  private readonly LodWorkBudget workBudget=new LodWorkBudget(Environment.ProcessorCount);private readonly CpuLoad load=new CpuLoad();private double mainLodMs;private int uploadBacklog;
  [Serializable]private sealed class PerformanceReport{public string world,profile,build,renderer,quality,gpuBackend="CPU data / native GPU instancing";public int logicalCpus,workers,ceiling,planned,coarse,refined,pendingBuilds,pendingUploads,objectBuilds;public double frameMs,mainLodMs,uploadBudgetMs;public long managedBytes;}
  public static string PerformanceJson(){var c=current;if(c==null)return "null";var source=AdvancedWorldAdapter.Source;int coarse=c.streamer==null?0:c.streamer.Coarse,planned=c.streamer==null?0:c.streamer.Planned;string report=JsonUtility.ToJson(new PerformanceReport{world=InfiniteNativeWorldAdapter.BoundWorldId,profile=source==null?"unavailable":AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,source.Features,source.CityDensity,source.Settings),build=BuildIdentity.Id,renderer=SystemInfo.graphicsDeviceType.ToString(),quality=c.settings.Profile,logicalCpus=c.workBudget.LogicalCpus,workers=c.workBudget.Workers,ceiling=c.workBudget.Ceiling,planned=planned,coarse=coarse,refined=planned-coarse,pendingBuilds=c.streamer==null?0:c.streamer.Jobs,pendingUploads=c.uploadBacklog,objectBuilds=c.objects.PendingJobs,frameMs=c.workBudget.FrameMilliseconds,mainLodMs=c.mainLodMs,uploadBudgetMs=c.workBudget.UploadMilliseconds,managedBytes=GC.GetTotalMemory(false)});return report.Substring(0,report.Length-1)+",\"stages\":"+(c.streamer==null?"[]":c.streamer.Timings.Json())+",\"mainThread\":"+c.timings.Json()+"}";}
  private sealed class Tile{public Mesh Ground,Water,Trees,Props;public VanillaTerrainMap Surface;public ChunkCoordinate[] Cut;public Bounds Bounds;public long Triangles;
   // Only for tiles that contain every chunk: which triangles belong to which chunk, and which chunks are left out now.
   public int Grid;public int[][] Parts;public LodUpload[] Packed;public readonly bool[][] Hidden=new bool[4][];public readonly int[] Counts=new int[4];public ushort Shown;public LodControlMap[] Controls;public LodShade Light;}
  private readonly Dictionary<ProceduralTile,Tile> gpu=new Dictionary<ProceduralTile,Tile>();private LodStreamer streamer;private LodTileStore store;private LodEditLedger ledger;private Task ledgerWrite;private readonly LodStageTimings timings=new LodStageTimings();
  private static ProceduralDistantRenderer current;public static bool DebugColors;public static int SurfaceDiagnostic=0;public static bool FreezeSelection=false;private static bool recoveryRequested,recoveryBuilding;private bool recovering;public sealed class DebugTile{public Vector3[] Corners;public string Label;public Color Color;}public static DebugTile[] DebugTiles=new DebugTile[0];public static string RuntimeStatus="Renderer not attached";public static string RegenerationStatus="Idle";private readonly List<Renderer> hiddenRenderers=new List<Renderer>();private readonly List<UnityEngine.Terrain> hiddenTerrains=new List<UnityEngine.Terrain>();
  private readonly VanillaLodMaterials vanillaMaterials=new VanillaLodMaterials();private readonly StaticBlockProxies proxies;private readonly StaticObjectLod objects;private readonly TreeImpostors impostors=new TreeImpostors();private readonly SeasonFoliage foliage=new SeasonFoliage();private DistantWater water;private readonly Material propMaterial;private readonly Texture2D palette;private readonly Material[] materials,debugMaterials;
  private LodGraphicsSettings settings;private int settingsRevision;private bool wasEnabled=true,manualRunning;private int manualTotal;private long frozenX,frozenZ,previousX,previousZ,teleports,uploads,failedUploads,rebaseEvents;private bool positioned,frozen;private Vector3 previousOrigin;private double lastUploadMs;private string lastFailure="none";
  private HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>();private LodMasks masks=LodMasks.None;private float nextMask,nextReport,nextObjectWork,nextLedger;private readonly Plane[] planes=new Plane[6];private long transitions;
  // Loaded chunks whose last mesh was verified, with the object that shows them.
  private readonly Dictionary<ChunkCoordinate,Chunk> loaded=new Dictionary<ChunkCoordinate,Chunk>();private readonly HashSet<ChunkCoordinate> revealed=new HashSet<ChunkCoordinate>();private readonly Dictionary<ChunkCoordinate,Chunk> arriving=new Dictionary<ChunkCoordinate,Chunk>();private readonly List<ChunkCoordinate> gone=new List<ChunkCoordinate>();private readonly HashSet<ProceduralTile> stale=new HashSet<ProceduralTile>();private readonly LodGapMeter gaps=new LodGapMeter();private ChunkManager watched;private World worldNow;private long proxyVersion=-1,switches;private HashSet<ChunkCoordinate> ownedSeen,fallbackSeen;private float nextCombine;private double switchMs,slowestSwitchMs;
  private readonly LodLookAhead lookAhead=new LodLookAhead();
  private LodShade light;private float nextLight;private Task<KeyValuePair<ProceduralTile,byte[][]>[]> shading;private LodShade shadingFor;private long shaded;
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
   PlanWork.Helper=LodWorkers.Shared.Help;BackgroundWriter.Runner=work=>LodWorkers.Shared.Run(work);CacheLimits.Measure((long)SystemInfo.systemMemorySize*1048576,GameIO.GetUserGameDataDir());proxies=new StaticBlockProxies();objects=new StaticObjectLod();recovering=recoveryBuilding;recoveryBuilding=false;current=this;StaticBlockLodService.ChangedChunk+=StaticChanged;
   GameLog.Info("M7_LOD_RENDERER_READY radius="+settings.Radius+" source=shared-generator nativeChunksRequired=false coverage=circle maxPlanTiles="+settings.TileBudget+" tileFormat="+LodTileBuilder.Version+" quality="+settings.Profile);
  }
  // Needs the installed block and texture tables, therefore not in the constructor.
  private void Attach()
  {
   // A new streamer knows nothing yet; the next capture hands over everything.
   masks=LodMasks.None;nextMask=0;proxyVersion=-1;revealed.Clear();gaps.Clear();
   string root=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE"),world=InfiniteNativeWorldAdapter.BoundWorldId,profile=Fingerprint();bool natural=CoherentTerrainMod.Source.Natural!=null;string generator=(natural?BuildIdentity.NaturalGenerationId:BuildIdentity.AdvancedGenerationId)+"/"+BuildIdentity.TerrainAlgorithmId;
   store=new LodTileStore(Path.Combine(root,"LodTiles-v10",world),LodTileStore.Identity(world,profile,generator),CacheLimits.Current.Tiles);ledger=new LodEditLedger(Path.Combine(root,"LodEdits-v1",world+".edits"),world+"/"+profile);
   bool shared=AdvancedWorldAdapter.Enabled&&AdvancedWorldAdapter.Source!=null;var advanced=shared?AdvancedWorldAdapter.Source:new AdvancedWorldGenerator(CoherentTerrainMod.Source,false);var layers=AdvancedWorldAdapter.ResolveBlocks().Select(b=>checked((byte)b.Block.TerrainTAIndex)).ToArray();streamer=new LodStreamer(advanced,store,settings,shared?(Func<ProceduralTile,LodEditSet>)Edits:null,StaticBlockSource.Mass,layers){Impostors=impostors.Sheet};if(water==null)water=new DistantWater();streamer.PrepareUploads=true;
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
  private void Release(){Array.Clear(Costs,0,Costs.Length);Unwatch();light=null;if(streamer!=null)streamer.Dispose();streamer=null;if(ledger!=null)ledger.Save();foreach(var tile in gpu.Values)FreeTile(tile);gpu.Clear();DebugTiles=new DebugTile[0];}

  public void Update(World world)
  {
   Configure();if(!settings.Enabled){if(wasEnabled){foliage.Restore(objects,impostors);Release();RestoreCamera();RestoreLegacy();wasEnabled=false;}return;}wasEnabled=true;
   if(!vanillaMaterials.Bind(materials)){RuntimeStatus=vanillaMaterials.Status;return;}var player=world.GetPrimaryPlayer();if(player==null||player.playerCamera==null)return;
   // Sizes of the real tree models first, so that distant crowns do not change size later.
   if(!objects.MeasureTrees()||!impostors.Prepare())return;foliage.Update(world,objects,impostors);if(streamer==null)Attach();var clock=System.Diagnostics.Stopwatch.StartNew();float now=Time.realtimeSinceStartup;
   if(camera!=player.playerCamera){RestoreCamera();camera=player.playerCamera;originalClip=camera.farClipPlane;}DistantViewCamera.Request(camera,settings.Radius,settings.Haze);DistantViewCamera.Culling=Settle;worldNow=world;
   var position=player.GetBlockPosition();bool rebased=positioned&&Origin.position!=previousOrigin;if(rebased)rebaseEvents++;if(positioned&&LodCoverage.Movement(position.x,position.z,previousX,previousZ,256,rebased)==LodMovement.Teleport){StaticBlockLodService.SelectionChanged();teleports++;nextMask=0;lookAhead.Reset();gaps.Clear();}previousX=position.x;previousZ=position.z;previousOrigin=Origin.position;positioned=true;
   var driver=UnityDistantTerrainTest.Instance;if(driver!=null&&driver.unityTerrain!=null&&driver.unityTerrain.visibleParentObj!=null){var obj=driver.unityTerrain.visibleParentObj;if(legacy!=obj){RestoreLegacy();legacy=obj;legacyActive=obj.activeSelf;}if(gpu.Count>0)obj.SetActive(false);}
   uploadBacklog=streamer.WaitingUploads;bool loading=streamer.Jobs>0||uploadBacklog>0||objects.WantsSlot||proxies.NeedsWork;load.Sample(now);workBudget.Update(now,Time.unscaledDeltaTime*1000,settings,streamer.Coarse+proxies.Backlog,uploadBacklog,loading,GC.GetTotalMemory(false),FrameLimit(now),managedLimit,load);var runtime=settings.Copy();runtime.Workers=workBudget.Workers;runtime.BackgroundGenerationAllowed=workBudget.BackgroundAllowed;PlanWork.Threads=LodWorkers.Shared.Limit=workBudget.Workers;
   Predict(position,now);double before=clock.Elapsed.TotalMilliseconds;CaptureNative(world,now);Costs[1]=clock.Elapsed.TotalMilliseconds-before;
   GeometryUtility.CalculateFrustumPlanes(camera,planes);
   // Other object jobs keep a share; without background time only visible changes are finished.
   int other=proxies.PendingJobs+objects.PendingJobs;bool objectSlot=workBudget.BackgroundAllowed&&LodWorkBudget.ReserveObjectSlot(workBudget.Workers,Time.frameCount,objects.WantsSlot,objects.PendingJobs)&&now>=nextObjectWork;int objectReserve=objectSlot?1:0;
   int workers=workBudget.BackgroundAllowed?Math.Max(other==0||workBudget.Workers>1?1:0,workBudget.Workers-other-objectReserve):0;if(!FreezeSelection||!frozen){frozenX=position.x;frozenZ=position.z;frozen=true;}streamer.Update(frozenX,frozenZ,now,Math.Max(0,workers-(shading!=null?1:0)),camera.pixelHeight,camera.fieldOfView,InView);
   foreach(var key in streamer.DrainRemoved()){Tile gone;if(gpu.TryGetValue(key,out gone)){FreeTile(gone);gpu.Remove(key);}}
   Upload(now);Costs[2]=spentUploading;Relight(now,workers);Refresh();gaps.Check(Covered,Wanted,now);before=clock.Elapsed.TotalMilliseconds;var cut=Draw();Costs[3]=clock.Elapsed.TotalMilliseconds-before;vanillaMaterials.SetDetail(settings.Material);
   // The ground has used a part of the time for new meshes already. The setting "Uploads" makes that time shorter or longer; 2 is the usual one.
   double forMeshes=Math.Max(.25,workBudget.UploadMilliseconds*settings.Uploads*.5-spentUploading);proxies.Ahead(lookAhead.X,lookAhead.Z);proxies.Update(position,native,cut,camera,planes,runtime,streamer.Jobs+objects.PendingJobs+objectReserve,streamer.Coarse>0,forMeshes);if(proxies.UploadMs>0)timings.Observe("near-mesh-upload-main-thread",proxies.UploadMs);timings.Observe("near-mesh-draw-main-thread",proxies.DrawMs);Costs[4]=proxies.UploadMs;Costs[5]=proxies.DrawMs;before=clock.Elapsed.TotalMilliseconds;objects.Update(position,native,camera,planes,runtime,streamer.Jobs+proxies.PendingJobs);Costs[6]=clock.Elapsed.TotalMilliseconds-before;Costs[7]=workBudget.Workers;Costs[8]=uploadBacklog+proxies.PendingUploads;if(objectSlot&&objects.PendingJobs>0)nextObjectWork=now+.1f;
   if(ledgerWrite!=null&&ledgerWrite.IsCompleted)ledgerWrite=null;if(ledgerWrite==null&&now>=nextLedger){nextLedger=now+15;var l=ledger;ledgerWrite=LodWorkers.Shared.Run(()=>{l.Save();});}
   if(manualRunning||recovering){int left=streamer.Coarse,total=Math.Max(manualTotal,streamer.Planned);bool done=streamer.Settled&&proxies.ManualPending==0&&objects.ManualPending==0;RegenerationStatus=(done?"Completed ":proxies.ManualErrors>0?"Failed / retrying ":"Rebuilding ")+(total-left)+"/"+total;if(done)manualRunning=recovering=false;}
   mainLodMs=clock.Elapsed.TotalMilliseconds;Costs[0]=mainLodMs;Costs[9]=0;timings.Observe("main-thread-lod",mainLodMs);timings.Observe("frame",Time.unscaledDeltaTime*1000);if(now>=nextReport){nextReport=now+2;before=clock.Elapsed.TotalMilliseconds;Report(world,player.GetBlockPosition());Costs[9]=clock.Elapsed.TotalMilliseconds-before;}
  }
  /// <summary>Main thread times of the last picture in milliseconds, then workers and waiting meshes. Names in CostNames; read by the benchmark.</summary>
  internal static readonly double[] Costs=new double[10];internal static readonly string[] CostNames={"all","native","tileUpload","tileDraw","meshUpload","meshDraw","objects","workers","waiting","report"};
  private double frameLimit;private float nextLimit;
  // A quarter of the memory of the computer, but never less than before.
  private readonly long managedLimit=Math.Max(4294967296L,(long)SystemInfo.systemMemorySize*1048576/4);
  // Pictures per second that VSync or the limiter of the game lets through, 0 without a limit.
  private double FrameLimit(float now)
  {
   if(now<nextLimit)return frameLimit;nextLimit=now+2;int every=QualitySettings.vSyncCount;double limit=0;if(every>0)limit=Screen.currentResolution.refreshRateRatio.value/every;else if(Application.targetFrameRate>0)limit=Application.targetFrameRate;
   return frameLimit=double.IsNaN(limit)||double.IsInfinity(limit)?0:limit;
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
   spentUploading=count>0?clock.Elapsed.TotalMilliseconds:0;if(count>0)timings.Observe("terrain-upload-main-thread",spentUploading);
  }
  private double spentUploading;
  private Tile Create(ProceduralTile key,LodTileMeshes data)
  {
   var tile=new Tile{Cut=data.Cut,Grid=data.Grid};try{bool keep=data.Grid>0;if(data.Uploads==null)LodUpload.Prepare(data);var packed=data.Uploads;tile.Ground=Upload(packed[0],"IWE distant ground "+key.Level+" "+key.X+","+key.Z,keep);tile.Water=Upload(packed[1],"IWE distant water",keep);tile.Trees=Upload(packed[2],"IWE distant trees",keep);tile.Props=Upload(packed[3],"IWE distant buildings",keep);
    // The vertices are on the graphics card; only the lists of triangles are still needed.
    foreach(var part in packed)if(part!=null)part.Sent();if(keep){tile.Parts=new[]{data.Terrain,data.Water,data.Trees,data.Solids}.Select(m=>m.Parts).ToArray();tile.Packed=packed;Choose(key,tile);}tile.Controls=data.Controls;tile.Light=data.Light;tile.Surface=VanillaTerrainMap.Create(key,data,vanillaMaterials);
    bool any=false;foreach(var mesh in new[]{tile.Ground,tile.Water,tile.Trees,tile.Props})if(mesh!=null){if(any)tile.Bounds.Encapsulate(mesh.bounds);else tile.Bounds=mesh.bounds;any=true;}tile.Triangles=data.Terrain.Triangles+data.Water.Triangles+data.Trees.Triangles+data.Solids.Triangles;return tile;
   }catch{FreeTile(tile);throw;}
  }
  private static bool Same(bool[] a,bool[] b){for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}private static byte[] picked;
  // Shows exactly the chunks of a tile that nothing else draws.
  private void Choose(ProceduralTile key,Tile tile)
  {
   int n=tile.Grid;long ox=key.OriginX/16,oz=key.OriginZ/16;var cut=new List<ChunkCoordinate>();var hidden=new[]{new bool[n*n],new bool[n*n],new bool[n*n],new bool[n*n]};var sets=new[]{masks.Terrain,masks.Water,masks.Trees,masks.Buildings};
   for(int z=0;z<n;z++)for(int x=0;x<n;x++){var c=new ChunkCoordinate(ox+x,oz+z);bool back=revealed.Count>0&&revealed.Contains(c);if(back)continue;for(int k=0;k<4;k++)if(sets[k].Contains(c)){hidden[k][z*n+x]=true;if(k==0)cut.Add(c);}}
   tile.Cut=cut.ToArray();long triangles=0;tile.Shown=0;var meshes=new[]{tile.Ground,tile.Water,tile.Trees,tile.Props};
   for(int k=0;k<4;k++)
   {
    if(meshes[k]==null)continue;
    // A chunk seldom changes hands for all four at once. What shows the same chunks as before stays as it is.
    var before=tile.Hidden[k];if(before==null||!Same(before,hidden[k])){tile.Counts[k]=LodSwitch.Copy(tile.Parts[k],n,hidden[k],k==0,tile.Packed[k],ref picked);Indices(meshes[k],tile.Packed[k],picked,tile.Counts[k]);tile.Hidden[k]=hidden[k];}
    triangles+=tile.Counts[k]/3;if(tile.Counts[k]>0)tile.Shown|=(ushort)(1<<k);
   }
   tile.Triangles=triangles;
  }
  /// <summary>
  /// How much work waits and runs at this moment. Costs nothing unless the benchmark of the developers asks. edgeMissing: chunks up to one row behind the
  /// loaded ones that show neither the game nor its meshes from us; the coarser distant ground stands there.
  /// </summary>
  internal static readonly string[] StreamingNames={"edgeMissing","openChunks","jobs","coarse","busyWorkers","queuedJobs"};
  internal static void Streaming(double[] into)
  {
   Array.Clear(into,0,into.Length);var c=current;if(c==null||c.streamer==null)return;into[0]=c.proxies.EdgeMissing(c.previousX,c.previousZ,c.native);into[1]=c.proxies.Waiting;into[2]=c.streamer.Jobs+c.proxies.PendingJobs+c.objects.PendingJobs;into[3]=c.streamer.Coarse;into[4]=LodWorkers.Shared.Busy;into[5]=LodWorkers.Shared.Queued;
  }
  private void Mark(ChunkCoordinate c){for(int level=0;level<8;level++){var key=new ProceduralTile(CoordinateConverter.FloorDivide(c.X,8<<level),CoordinateConverter.FloorDivide(c.Z,8<<level),level);Tile tile;if(gpu.TryGetValue(key,out tile)&&tile.Grid>0)stale.Add(key);}}
  private void Refresh()
  {
   if(stale.Count==0)return;var clock=System.Diagnostics.Stopwatch.StartNew();foreach(var key in stale){Tile tile;if(gpu.TryGetValue(key,out tile)&&tile.Grid>0){Choose(key,tile);switches++;}}stale.Clear();switchMs=clock.Elapsed.TotalMilliseconds;slowestSwitchMs=Math.Max(slowestSwitchMs,switchMs);timings.Observe("chunk-switch-main-thread",switchMs);
  }
  // Is land drawn here by a distant tile?
  private bool Covered(ChunkCoordinate c){for(int level=0;level<8;level++){var key=new ProceduralTile(CoordinateConverter.FloorDivide(c.X,8<<level),CoordinateConverter.FloorDivide(c.Z,8<<level),level);Tile tile;if(gpu.TryGetValue(key,out tile)&&streamer.IsShown(key))return Array.IndexOf(tile.Cut,c)<0||native.Contains(c)&&!revealed.Contains(c);}return native.Contains(c)&&!revealed.Contains(c);}
  private bool Wanted(ChunkCoordinate c){return streamer.Disc.Contains(c.X*16+8,c.Z*16+8);}
  private static bool Displays(ChunkCoordinate at,Chunk c){return c!=null&&c.IsDisplayed&&c.X==at.X&&c.Z==at.Z;}
  // After the game has finished its frame and before the camera looks: whatever it has removed is replaced now, in the same picture.
  private void Settle()
  {
   if(streamer==null||!settings.Enabled||worldNow==null||GameManager.Instance.World!=worldNow)return;gone.Clear();foreach(var row in loaded)if(!Displays(row.Key,row.Value))gone.Add(row.Key);if(gone.Count==0)return;
   foreach(var c in gone){loaded.Remove(c);revealed.Add(c);Mark(c);}Refresh();double now=Time.realtimeSinceStartup;foreach(var c in gone)if(Wanted(c))gaps.Gone(c,Covered(c),now);
  }
  // Where the player will be soon. Only the order of the work follows it.
  private void Predict(Vector3i position,float now)
  {
   lookAhead.Update(position.x,position.z,now,settings.Transition);streamer.Ahead(lookAhead.X,lookAhead.Z);
   streamer.SwitchReach=lookAhead.SwitchReach(Math.Max(GameUtils.GetViewDistance(),GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance)));
  }
  // Renews the shadows of the ground when the sun has moved, one small job at a time, nearest tiles first.
  private void Relight(float now,int workers)
  {
   if(settings.Shadows==0){light=null;streamer.Light=null;}
   else if(now>=nextLight&&gpu.Count>0)
   {
    nextLight=now+3;var toSun=-SkyManager.GetSunDirection();float strength=SkyManager.sunLight==null?SkyManager.GetSunIntensity():SkyManager.sunLight.intensity;var sun=new LodSun(toSun.x,toSun.y,toSun.z,strength);bool objects=settings.Shadows>=2;
    if(light==null||!sun.Near(light.Sun)||light.Objects!=objects||streamer.Settled&&!lightSettled){HashSet<ChunkCoordinate> edited;lock(editGate)edited=new HashSet<ChunkCoordinate>(editMemory.Keys);lightSettled=streamer.Settled;light=new LodShade(sun,objects,streamer.Scene(),StaticBlockSource.Mass,edited.Contains);streamer.Light=light;}
   }
   if(shading!=null){if(!shading.IsCompleted)return;var done=shading;shading=null;if(done.IsFaulted){lastFailure="shade: "+done.Exception.GetBaseException().Message;nextShade=now+2;}else foreach(var row in done.Result){Tile tile;if(!gpu.TryGetValue(row.Key,out tile)||tile.Surface==null||tile.Controls==null)continue;tile.Light=shadingFor;tile.Surface.Shade(row.Value);shaded++;}return;}
   if(now<nextShade||workers<=0)return;List<KeyValuePair<ProceduralTile,Tile>> due=null;foreach(var row in gpu)if(row.Value.Controls!=null&&!object.ReferenceEquals(row.Value.Light,light)&&streamer.IsShown(row.Key)){if(due==null)due=new List<KeyValuePair<ProceduralTile,Tile>>();due.Add(row);}if(due==null)return;
   var use=light;shadingFor=use;var work=due.OrderBy(v=>LodQualitySettings.Distance(v.Key,previousX,previousZ)).Take(2).Select(v=>new{v.Key,Data=streamer.Data(v.Key),v.Value.Controls}).Where(v=>v.Data!=null).ToArray();
   shading=LodWorkers.Shared.Run(()=>work.Select(v=>{var shade=use==null?null:use.Compute(v.Data,CancellationToken.None);if(shade!=null&&v.Controls.Length>0&&v.Controls[0].Pixels.Length!=shade.Length*4)shade=null;return new KeyValuePair<ProceduralTile,byte[][]>(v.Key,v.Controls.Select(c=>LodShade.Apply(c.Pixels,shade)).ToArray());}).ToArray());
  }
  private bool lightSettled;private float nextShade;
  private const UnityEngine.Rendering.MeshUpdateFlags quiet=UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices|UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds|UnityEngine.Rendering.MeshUpdateFlags.DontNotifyMeshUsers|UnityEngine.Rendering.MeshUpdateFlags.DontResetBoneBounds;
  private static UnityEngine.Rendering.VertexAttributeDescriptor Part(UnityEngine.Rendering.VertexAttribute what,int numbers){return new UnityEngine.Rendering.VertexAttributeDescriptor(what,UnityEngine.Rendering.VertexAttributeFormat.Float32,numbers);}
  private static readonly UnityEngine.Rendering.VertexAttributeDescriptor[] plainLayout={Part(UnityEngine.Rendering.VertexAttribute.Position,3),Part(UnityEngine.Rendering.VertexAttribute.Normal,3),Part(UnityEngine.Rendering.VertexAttribute.TexCoord0,2)},
   waterLayout={Part(UnityEngine.Rendering.VertexAttribute.Position,3),Part(UnityEngine.Rendering.VertexAttribute.Normal,3),Part(UnityEngine.Rendering.VertexAttribute.Tangent,4),Part(UnityEngine.Rendering.VertexAttribute.TexCoord0,2)};
  /// <summary>Hands a prepared mesh over. choose: the indices follow from Choose, before the mesh is drawn.</summary>
  internal static Mesh Upload(LodUpload data,string name,bool choose=false)
  {
   if(data==null)return null;var mesh=new Mesh{name=name};if(choose)mesh.MarkDynamic();mesh.SetVertexBufferParams(data.Vertices,data.Tangents?waterLayout:plainLayout);mesh.SetVertexBufferData(data.Data,0,0,data.Data.Length,0,quiet);
   mesh.SetIndexBufferParams(data.IndexCount,data.IndexSize==4?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16);var low=new Vector3(data.Low[0],data.Low[1],data.Low[2]);var high=new Vector3(data.High[0],data.High[1],data.High[2]);mesh.bounds=new Bounds((low+high)*.5f,high-low);
   // The game never reads these meshes back; the system copy only costs memory.
   if(choose)mesh.subMeshCount=1;else{Indices(mesh,data,data.Indices,data.IndexCount);mesh.UploadMeshData(true);}return mesh;
  }
  internal static void Indices(Mesh mesh,LodUpload data,byte[] indices,int count)
  {
   var bounds=mesh.bounds;mesh.SetIndexBufferData(indices,0,0,count*data.IndexSize,quiet);mesh.subMeshCount=1;mesh.SetSubMesh(0,new UnityEngine.Rendering.SubMeshDescriptor(0,count){bounds=bounds,vertexCount=data.Vertices},quiet);mesh.bounds=bounds;
  }
  private int drawnTiles,drawCalls,foggedTiles;private long drawnTriangles;
  private readonly HashSet<ChunkCoordinate> cutOut=new HashSet<ChunkCoordinate>();
  // Returns the chunks whose ground is cut out of what is on screen. The set is used again for the next picture.
  private HashSet<ChunkCoordinate> Draw()
  {
   drawnTiles=drawCalls=foggedTiles=0;var eye=camera.transform.position;double seen=DistantViewCamera.Visible+(RadialFog.Active?0:LodVisibility.Margin);drawnTriangles=0;var cut=cutOut;cut.Clear();bool any=false;
   foreach(var row in gpu)
   {
    if(!streamer.IsShown(row.Key))continue;any=true;var tile=row.Value;foreach(var c in tile.Cut)cut.Add(c);var offset=new Vector3((float)((decimal)row.Key.OriginX-(decimal)Origin.position.x),-Origin.position.y,(float)((decimal)row.Key.OriginZ-(decimal)Origin.position.z));var bounds=tile.Bounds;bounds.center+=offset;if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;var nearest=bounds.ClosestPoint(eye)-eye;if(nearest.x*nearest.x+nearest.z*nearest.z>seen*seen){foggedTiles++;continue;}drawnTiles++;drawnTriangles+=tile.Triangles;var matrix=Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one);
    if(tile.Ground!=null&&(tile.Grid==0||(tile.Shown&1)!=0)){if(DebugColors||SurfaceDiagnostic!=0)Submit(tile.Ground,matrix,debugMaterials[row.Key.Level]);else{tile.Surface.Bind(vanillaMaterials);foreach(var material in tile.Surface.Materials)Submit(tile.Ground,matrix,material);}}
    if(tile.Props!=null&&(tile.Grid==0||(tile.Shown&8)!=0))Submit(tile.Props,matrix,propMaterial);if(tile.Trees!=null&&(tile.Grid==0||(tile.Shown&4)!=0))Submit(tile.Trees,matrix,impostors.Material);if(tile.Water!=null&&(tile.Grid==0||(tile.Shown&2)!=0))Submit(tile.Water,matrix,water.Material,water.Overrides);
   }
   if(any&&legacy!=null)legacy.SetActive(false);return cut;
  }
  private void Submit(Mesh mesh,Matrix4x4 matrix,Material material,MaterialPropertyBlock overrides=null){drawCalls++;Graphics.DrawMesh(mesh,matrix,material,0,camera,0,overrides,UnityEngine.Rendering.ShadowCastingMode.Off,false);}
  // All meshes of the chunk are copied, on screen and not empty. A chunk that is only requested, loaded or half copied does not count.
  private static bool Ready(World w,Chunk c)
  {
   if(!c.IsDisplayed||c.NeedsCopying||c.InProgressCopying||c.displayState!=Chunk.DisplayState.Done)return false;ChunkGameObject go;if(!w.ChunkCache.DisplayedChunkGameObjects.TryGetValue(WorldChunkCache.MakeChunkKey(c.X,c.Z),out go)||go==null||!object.ReferenceEquals(go.chunk,c)||!go.gameObject.activeInHierarchy)return false;
   foreach(var layer in go.layers){if(layer==null||layer.m_MeshRenderer==null)continue;foreach(var r in layer.m_MeshRenderer){if(r==null||!r.enabled||!r.gameObject.activeInHierarchy)continue;var filter=r.GetComponent<MeshFilter>();if(filter!=null&&filter.sharedMesh!=null&&filter.sharedMesh.vertexCount>0)return true;}}return false;
  }
  private void Copied(Chunk c){if(c!=null)arriving[new ChunkCoordinate(c.X,c.Z)]=c;}
  private void CaptureNative(World w,float now)
  {
   if(!object.ReferenceEquals(watched,w.m_ChunkManager)){Unwatch();watched=w.m_ChunkManager;watched.OnChunkCopiedToUnity+=Copied;}
   // The game reports a finished chunk; the slow look at all of them only finds what was finished before we listened.
   if(now>=nextMask){nextMask=now+.5f;var sync=w.ChunkCache.GetSyncRoot();sync.EnterReadLock();try{foreach(var c in w.ChunkCache.GetChunkArray()){var at=new ChunkCoordinate(c.X,c.Z);if(c.IsDisplayed&&!loaded.ContainsKey(at))arriving[at]=c;}}finally{sync.ExitReadLock();}if(legacy!=null&&gpu.Count>0)HideLegacySurfaces();}
   bool changed=false;if(arriving.Count>0)foreach(var row in arriving.ToArray()){var at=row.Key;var c=row.Value;if(!Displays(at,c)||loaded.ContainsKey(at)&&Displays(at,loaded[at])){arriving.Remove(at);continue;}if(!Ready(w,c))continue;arriving.Remove(at);loaded[at]=c;revealed.Remove(at);changed=true;StaticBlockLodService.Observe(at);}
   changed|=revealed.Count>0||proxies.Version!=proxyVersion||!object.ReferenceEquals(ownedSeen,objects.OwnedTrees())||!object.ReferenceEquals(fallbackSeen,BuildingLodOwnership.Fallback);if(!changed&&!combineLater)return;
   // Hiding may wait a moment, showing never does (Settle).
   if(loaded.Count>1500&&now<nextCombine){combineLater=true;return;}nextCombine=now+.1f;combineLater=false;proxyVersion=proxies.Version;ownedSeen=objects.OwnedTrees();fallbackSeen=BuildingLodOwnership.Fallback;
   var found=new HashSet<ChunkCoordinate>(loaded.Keys);if(!native.SetEquals(found)){transitions++;native=found;}else found=native;
   var ground=new HashSet<ChunkCoordinate>(found);ground.UnionWith(proxies.TerrainReady());var crowns=new HashSet<ChunkCoordinate>(found);crowns.UnionWith(ownedSeen);var built=new HashSet<ChunkCoordinate>(ground);built.UnionWith(fallbackSeen);
   // Unchanged sets keep their identity; the streamer compares nothing then.
   var next=new LodMasks(masks.Terrain.SetEquals(ground)?masks.Terrain:ground,masks.Water.SetEquals(ground)?masks.Water:ground,masks.Trees.SetEquals(crowns)?masks.Trees:crowns,masks.Buildings.SetEquals(built)?masks.Buildings:built);
   foreach(var c in revealed)Mark(c);revealed.Clear();if(object.ReferenceEquals(next.Terrain,masks.Terrain)&&object.ReferenceEquals(next.Water,masks.Water)&&object.ReferenceEquals(next.Trees,masks.Trees)&&object.ReferenceEquals(next.Buildings,masks.Buildings))return;masks=next;foreach(var c in streamer.SetMasks(next))Mark(c);
  }
  private bool combineLater;
  private void Unwatch(){if(watched!=null)watched.OnChunkCopiedToUnity-=Copied;watched=null;arriving.Clear();loaded.Clear();revealed.Clear();}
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
   ViewStatus=DistantViewCamera.Status+" fov="+camera.fieldOfView.ToString("F0")+" aspect="+camera.aspect.ToString("F2")+" landShown="+least+".."+most+" ["+land+"] nativeSetting="+wanted+" nativeGranted="+distance+" nativeDisplayed="+native.Count+"/"+around+" nativeWaiting="+waiting+" nativeShown=["+loaded+"] nativeArriving="+arriving.Count+" lodPending="+streamer.Coarse+" lodJobs="+streamer.Jobs+" foggedTiles="+foggedTiles+" speed="+lookAhead.Speed.ToString("F0")+" "+gaps.Status+" chunkSwitches="+switches+" slowestSwitchMs="+slowestSwitchMs.ToString("F2")+" worldBounds="+(walled?"FIXED-SIZE limits native chunks":"none");
  }
  private void Report(World world,Vector3i position)
  {
   MeasureView(world,position);
   var shown=streamer.Shown.ToArray();var levels=string.Join(",",shown.GroupBy(k=>k.Level).OrderBy(g=>g.Key).Select(g=>g.Key+":"+g.Count()).ToArray());long triangles=gpu.Values.Sum(t=>t.Triangles);var s=streamer.Stats;
   RuntimeStatus="LOD tiles planned="+streamer.Planned+" shown="+shown.Length+" coarse="+streamer.Coarse+" levels="+levels+" drawnTiles="+drawnTiles+" drawCalls="+drawCalls+" drawnTriangles="+drawnTriangles+" residentTriangles="+triangles+" coverage=circle "+streamer.Disc.X+","+streamer.Disc.Z+" reach="+streamer.Disc.Reach+" "+ViewStatus+" jobs="+streamer.Jobs+" pendingUploads="+uploadBacklog+" previews="+s.Previews+" completed="+s.Completed+" meshed="+s.Meshed+" cancelled="+s.Cancelled+" memoryHits="+s.MemoryHits+" diskHits="+s.DiskHits+" diskMisses="+store.Misses+" diskRejected="+store.Rejected+" diskWriteFailures="+store.WriteFailures+" diskBytes="+store.Bytes+" tileMemoryBytes="+streamer.MemoryBytesUsed+" knownEdits="+ledger.Count+" editRetries="+s.EditRetries+" failed="+s.Failed+" failedUploads="+failedUploads+" lastFailure="+(s.LastFailure=="none"?lastFailure:s.LastFailure)+" teleports="+teleports+" originRebases="+rebaseEvents+" nativeChunks="+native.Count+" cutChunks="+masks.Terrain.Count+" nearTreeChunks="+masks.Trees.Count+" workers="+workBudget.Workers+"/"+workBudget.Ceiling+" workerReason="+workBudget.Reason.Replace(' ','-')+" "+load+" logicalCpus="+workBudget.LogicalCpus+" frameMs="+workBudget.FrameMilliseconds.ToString("F2")+" mainLodMs="+mainLodMs.ToString("F2")+" lastUploadMs="+lastUploadMs.ToString("F2")+" uploadBudgetMs="+workBudget.UploadMilliseconds.ToString("F2")+" generationDeferred="+(!workBudget.BackgroundAllowed)+" materialMapTextureBytes="+gpu.Values.Sum(t=>t.Surface==null?0:t.Surface.Bytes)+" shadows="+settings.Shadows+" shadedTiles="+shaded+" sun="+(light==null?"off":light.Sun.Y.ToString("F2")+"/"+light.Sun.Strength.ToString("F2"))+" quality="+settings.Profile+" geometry="+settings.Geometry+" radius="+settings.Radius+" terrainShader="+VanillaLodMaterials.TerrainShaderStatus+" water="+(water==null?"pending":water.Status)+" treePictures="+impostors.Status+" manual="+RegenerationStatus+" "+vanillaMaterials.Status+" "+proxies.Status+" "+objects.Status+" stages="+streamer.Timings.Summary+" main="+timings.Summary+" "+LodWorkers.Shared.Status+" "+BytePool.Status+" "+CacheLimits.Current;
   DebugTiles=!DebugColors?new DebugTile[0]:shown.Take(64).Select(k=>{var d=streamer.Data(k);int n=d.Cells;return new DebugTile{Corners=new[]{new Vector3(k.OriginX,d.At(0,0),k.OriginZ),new Vector3(k.OriginX+k.Size,d.At(n,0),k.OriginZ),new Vector3(k.OriginX+k.Size,d.At(n,n),k.OriginZ+k.Size),new Vector3(k.OriginX,d.At(0,n),k.OriginZ+k.Size)},Label="L"+k.Level+" / "+n+" cells",Color=Color.HSVToRGB(k.Level/8f,.7f,1)};}).ToArray();
   AuditBiome(world,position);GameLog.Info("PP7_LOD_STATE "+RuntimeStatus);GameLog.Info("M7_LOD_METRIC nativeChunks="+native.Count+" lodGpuMeshes="+gpu.Count+" lodRadius="+settings.Radius+" lodLevels="+string.Join(",",shown.Select(t=>t.Level).Distinct().OrderBy(v=>v).Select(v=>v.ToString()).ToArray())+" lodActiveTiles="+shown.Length+" lodPendingTiles="+streamer.Coarse+" lodQuality="+settings.Profile+" lodTriangles="+triangles+" lodCacheHits="+(s.MemoryHits+s.DiskHits)+" lodJobs="+streamer.Jobs+" lodCompleted="+s.Completed+" lodUploads="+uploads+" lodNativeTransitions="+transitions+" lodLastUploadMs="+lastUploadMs.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" lodSummarySync=server-authoritative-static-revisions nativeChunksGeneratedForLod=0");
  }
  private void HideLegacySurfaces(){foreach(var r in legacy.GetComponentsInChildren<Renderer>(true))if(r.enabled){r.enabled=false;if(!hiddenRenderers.Contains(r))hiddenRenderers.Add(r);}foreach(var t in legacy.GetComponentsInChildren<UnityEngine.Terrain>(true))if(t.drawHeightmap){t.drawHeightmap=false;hiddenTerrains.Add(t);}}
  public static void Probe()
  {
   var tile=LodTileBuilder.Build(AdvancedWorldAdapter.Source,new ProceduralTile(24,-12,1),LodTileStage.Landscape,32,1,CancellationToken.None);var data=LodMesher.Build(tile,new LodMeshOptions(),CancellationToken.None);var mesh=Upload(LodUpload.Pack(data.Terrain),"probe");if(mesh==null||mesh.vertexCount!=data.Terrain.Vertices)throw new InvalidOperationException("M7 native Unity mesh contract failed.");
   GameLog.Info("M7_LOD_MESH_PROBE vertices="+mesh.vertexCount+" triangles="+data.Terrain.Triangles+" outsideBootstrap=true standardShaderFound="+(Shader.Find("Standard")!=null)+" nativeChunksCreated=0 graphicsTested=false");UnityEngine.Object.Destroy(mesh);
  }
  private static void FreeTile(Tile tile){foreach(var mesh in new[]{tile.Ground,tile.Water,tile.Trees,tile.Props})if(mesh!=null)UnityEngine.Object.Destroy(mesh);tile.Ground=tile.Water=tile.Trees=tile.Props=null;if(tile.Surface!=null)tile.Surface.Dispose();tile.Surface=null;}
  private void RestoreCamera(){DistantViewCamera.Culling=null;DistantViewCamera.Release();if(camera!=null&&camera.farClipPlane>originalClip)camera.farClipPlane=originalClip;camera=null;}
  private void RestoreLegacy(){foreach(var r in hiddenRenderers)if(r!=null)r.enabled=true;foreach(var t in hiddenTerrains)if(t!=null)t.drawHeightmap=true;hiddenRenderers.Clear();hiddenTerrains.Clear();if(legacy!=null)legacy.SetActive(legacyActive);legacy=null;}
  public void Stop(){foliage.Restore(objects,null);Release();PlanWork.Helper=null;BackgroundWriter.Runner=null;StaticBlockLodService.ChangedChunk-=StaticChanged;current=null;vanillaMaterials.Stop();proxies.Stop();objects.Stop();RuntimeStatus="Renderer stopped";foreach(var m in materials.Concat(debugMaterials).Concat(new[]{propMaterial}))if(m!=null)UnityEngine.Object.Destroy(m);UnityEngine.Object.Destroy(palette);impostors.Stop();if(water!=null)water.Destroy();RestoreCamera();RestoreLegacy();}
 }
}
#endif
