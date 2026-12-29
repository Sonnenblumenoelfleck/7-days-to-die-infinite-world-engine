using System;
using System.Runtime.CompilerServices;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using InfiniteWorld.Core;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using InfiniteWorld.Bridge;
using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 public sealed class CoherentTerrainMod : IModApi
 {
  public static string WorldName{get;private set;}="IWE_CoherentLab";
  private static string saveName="IWE_CoherentLab";public static string WorldIdentity{get{return WorldName+"/"+saveName;}}
  public static CoherentTerrainProvider Source{get;private set;}
  public static WorldExpansionWindow Expansion{get;private set;}
  #if IWE_TERRAIN_SERVER
  private readonly ExpansionNativeProbe expansionProbe=new ExpansionNativeProbe();
  #endif
  private static bool Covered(long x,long z){return Source!=null&&(InfiniteNativeWorldAdapter.Enabled?InfiniteNativeWorldAdapter.CanSample(x,z):Expansion!=null?Expansion.Contains(x,z):Source.Profile.Contains(x,z));}
  private static readonly ConditionalWeakTable<WorldBiomeProviderFromImage,NativeScope> biomes=new ConditionalWeakTable<WorldBiomeProviderFromImage,NativeScope>();
  private static readonly ConditionalWeakTable<TerrainFromRaw,NativeScope> terrains=new ConditionalWeakTable<TerrainFromRaw,NativeScope>();
  [ThreadStatic] private static CoherentTerrainProvider cachedSource;[ThreadStatic] private static int cachedX,cachedZ;[ThreadStatic] private static TerrainSample cachedSample;
  private static readonly object regionGate=new object();private static readonly HashSet<RegionCoordinate> touchedRegions=new HashSet<RegionCoordinate>();private static long generatedChunks;
  private static bool standalone;private static volatile bool targetBound;private static int terrainProviders,biomeProviders;
  private static long activeGenerations;private static long sampleHits,sampleMisses;
  private static TerrainSample Sample(int x,int z){var source=Source;TerrainSample planned;if(AdvancedWorldAdapter.PlannedSample(x,z,out planned)){Interlocked.Increment(ref sampleHits);return planned;}if(object.ReferenceEquals(cachedSource,source)&&cachedX==x&&cachedZ==z){Interlocked.Increment(ref sampleHits);return cachedSample;}var value=AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Source.Sample(x,z):source.Sample(x,z);cachedSource=source;cachedX=x;cachedZ=z;cachedSample=value;Interlocked.Increment(ref sampleMisses);return value;}
  private static long heightReads,biomeReads,densityWrites,failures;private DateTime nextMetric;private int updateFaults;private const int UpdateFaultLimit=40;private bool requested,verified,worldReady;
  public void InitMod(Mod mod)
  {
   MultiplayerClientContext.Prepare();
   if(Environment.GetEnvironmentVariable("IWE_NATIVE_TERRAIN")!="coherent-v2")return;
#if IWE_TERRAIN_CLIENT
   bool dedicated=false;
#else
   bool dedicated=true;
#endif
   // The next method names many game members. It is entered only after all of them were found.
   try{if(!RuntimeGuard.FirstStart(typeof(CoherentTerrainMod),mod))return;RuntimeGuard.Verify(mod,dedicated,typeof(CoherentTerrainMod).Assembly);Install(dedicated);RuntimeGuard.WorldPrepared=true;}
   catch(Exception error)when(FaultPolicy.Handleable(error)){Source=null;RuntimeGuard.RefuseWorld("terrain integration: "+error.GetType().Name+": "+error.Message);throw;}
  }
  private void Install(bool dedicated)
  {
   string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
   if(!MultiplayerClientContext.Owns(root)&&(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||!File.Exists(Path.Combine(root,".iwe-coherent-profile"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata"))))throw new InvalidOperationException("Marked isolated coherent test data required.");
   var definition=IweWorldDefinition.FromRoot(root);
   standalone=definition!=null;if(definition!=null){WorldName=definition.Name;saveName=definition.NativeSaveName;}
   if(dedicated&&(GamePrefs.GetString(EnumGamePrefs.GameWorld)!=WorldName||GamePrefs.GetString(EnumGamePrefs.GameName)!=saveName))throw new InvalidOperationException("Coherent experiment refuses another world/save.");
   var spec=CoherentProfile.Parse(File.ReadAllText(Path.Combine(root,".iwe-coherent-profile")));Source=new CoherentTerrainProvider(spec);
   if(definition!=null){if(definition.Seed!=spec.Seed||definition.ProfileFingerprint!=spec.Fingerprint||spec.MinX!= -definition.Size/2||spec.MinZ!= -definition.Size/2||spec.MaxX!=definition.Size/2||spec.MaxZ!=definition.Size/2)throw new InvalidOperationException("Standalone world profile differs from immutable identity.");
#if IWE_TERRAIN_SERVER
    string worldDirectory=Path.Combine(root,"runtime","Data","Worlds",WorldName);string genesis=Path.Combine(worldDirectory,"main.ttw");
    if(!File.Exists(genesis)){
     var native=new WorldState();native.SetFrom(new World{Seed=checked((int)definition.Seed)},EnumChunkProviderId.ChunkDataDriven);native.ResetDynamicData();native.seed=checked((int)definition.Seed);native.Guid=definition.Id;
     using(var file=File.Create(genesis+".tmp")){if(!native.Save(file))throw new InvalidOperationException("Native genesis serializer failed.");file.Flush(true);}File.Move(genesis+".tmp",genesis);
     GameLog.Info("IWE_NATIVE_GENESIS_WRITTEN world="+WorldName+" seed="+definition.Seed+" id="+definition.Id);
    }
#endif
   }
   string expansionFile=Path.Combine(root,".iwe-expansion");bool expand=Environment.GetEnvironmentVariable("IWE_WORLD_EXPANSION")=="1";
   if(File.Exists(expansionFile)!=expand)throw new InvalidOperationException("Expansion marker and explicit activation must agree.");
   if(expand){if(definition==null)throw new InvalidOperationException("Expansion requires an independent world.");Expansion=new WorldExpansionWindow(spec,File.ReadAllText(expansionFile));}
   string lockDir=Path.Combine(MultiplayerClientContext.SessionData(root),"IWE");Directory.CreateDirectory(lockDir);string lockFile=Path.Combine(lockDir,"coherent-profile.lock");
   if(File.Exists(lockFile)){if(File.ReadAllText(lockFile)!=spec.Canonical)throw new InvalidOperationException("Saved coherent profile differs; use a fresh test world.");}
   else AtomicFile.WriteText(lockFile,spec.Canonical);
   string expansionLock=Path.Combine(lockDir,"expansion-mode.lock");string mode=Expansion==null?"disabled":WorldExpansionWindow.Canonical;
   if(File.Exists(expansionLock)){if(File.ReadAllText(expansionLock)!=mode)throw new InvalidOperationException("Saved expansion mode differs; create a fresh world.");}else AtomicFile.WriteText(expansionLock,mode);
   string identity="coherent-v2:"+spec.Fingerprint+(Environment.GetEnvironmentVariable("IWE_INFINITE_WORLD")=="1"?":"+IweInfiniteWorld.GeneratorIdentity:Expansion==null?"":":"+(Environment.GetEnvironmentVariable("IWE_PLAYABLE_CORRIDOR")=="1"?PlayableAreaAuthority.Identity:WorldExpansionWindow.Identity));
   if(definition!=null){StandaloneWorldIntegration.GeneratorFactory=config=>Source.CreatePlanGenerator(config);}
   AdvancedWorldAdapter.Install(root,definition,Source);
   if(AdvancedWorldAdapter.Enabled)identity=AdvancedWorldProfile.HandshakeIdentity(spec,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings);
   var harmony=new Harmony("iwe.coherent.v2");
   var biomeCtor=typeof(WorldBiomeProviderFromImage).GetConstructor(new[]{typeof(string),typeof(string),typeof(WorldBiomes),typeof(int)});RuntimeGuard.RequirePatchTarget(biomeCtor);harmony.Patch(biomeCtor,postfix:new HarmonyMethod(typeof(CoherentTerrainMod).GetMethod("BindBiome")));
   Patch(harmony,typeof(WorldBiomeProviderFromImage),"Init",new[]{typeof(int),typeof(string),typeof(WorldBiomes),typeof(string),typeof(string)},"BindBiome",false);
   Patch(harmony,typeof(TerrainFromRaw),"Init",new[]{typeof(HeightMap),typeof(IBiomeProvider),typeof(int)},"BindTerrain",false);
   Patch(harmony,typeof(ChunkProviderGenerateWorldFromRaw),"GetHeight",new[]{typeof(int),typeof(int)},"RawHeight",true);
   Patch(harmony,typeof(TerrainFromRaw),"GetTerrainHeightAt",new[]{typeof(int),typeof(int)},"Height",true);
   Patch(harmony,typeof(TerrainFromRaw),"GetTerrainHeightByteAt",new[]{typeof(int),typeof(int)},"HeightByte",true);
   Patch(harmony,typeof(TerrainFromRaw),"GetDensityAt",new[]{typeof(int),typeof(int),typeof(int),typeof(BiomeDefinition),typeof(float)},"Density",true);
   Patch(harmony,typeof(TerrainFromRaw),"fillDensityInBlock",new[]{typeof(Chunk),typeof(int),typeof(int),typeof(int),typeof(BlockValue)},"FillDensity",true);
   Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetBiomeAt",new[]{typeof(int),typeof(int)},"Biome",true);
   Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetBiomeAt",new[]{typeof(int),typeof(int),typeof(float).MakeByRefType()},"BiomeIntensity",true);
   Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetBiomeOrSubAt",new[]{typeof(int),typeof(int)},"Biome",true);
   Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetTopmostBlockValue",new[]{typeof(int),typeof(int)},"Surface",true);
   InfiniteNativeWorldAdapter.Install(root,definition,harmony);
   NativeChunkStreaming.Install(harmony);
   // Without it the world runs, but hordes, vehicles and water keep the limits of the start world.
   try{NativeGameplay.Install(harmony);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_GAMEPLAY_UNAVAILABLE",e);}
   NativeBiomeConsistency.Install(harmony);
   NativePoiSync.Install();MapRoadColors.Install();
#if IWE_TERRAIN_SERVER
   NativeWeather.Install(harmony);
#endif
#if IWE_TERRAIN_CLIENT
   if(RuntimeGuard.Enabled(GameCapability.TerrainRendering))NativeTerrainRendering.Install(harmony);
   if(RuntimeGuard.Enabled(GameCapability.Fullscreen)&&AdvancedWorldAdapter.Enabled)LinuxFullscreenCoordinator.Install(harmony);
   if(RuntimeGuard.Enabled(GameCapability.DistantView))BuildingLodOwnership.Install(harmony);
   if(RuntimeGuard.Enabled(GameCapability.WorldMap))InfiniteMapAdapter.Install(harmony);
   if(RuntimeGuard.Enabled(GameCapability.Minimap))HudMinimap.Install();
#endif
   if(RuntimeGuard.Enabled(GameCapability.Diagnostics))DamageDiagnostics.Install(harmony);
   if(!InfiniteNativeWorldAdapter.Enabled)PlayableCorridorAdapter.Install(root,definition,harmony);
#if IWE_TERRAIN_CLIENT
   if(RuntimeGuard.Enabled(GameCapability.DistantView)){CoherentDistantAdapter.Install(harmony);ProceduralDistantRenderer.Install(harmony);}
   else Environment.SetEnvironmentVariable("IWE_PROCEDURAL_LOD","0");
   if(Environment.GetEnvironmentVariable("IWE_COHERENT_PROBE")=="1")CoherentDistantAdapter.Probe();
#endif
   #if !IWE_TERRAIN_CLIENT
   var generation=typeof(ChunkProviderGenerateWorld).GetMethod("generateTerrain",new[]{typeof(World),typeof(Chunk),typeof(GameRandom)});RuntimeGuard.RequirePatchTarget(generation);harmony.Patch(generation,prefix:new HarmonyMethod(typeof(CoherentTerrainMod).GetMethod("GenerationBegin")),postfix:new HarmonyMethod(typeof(CoherentTerrainMod).GetMethod("GenerationEnd")),finalizer:new HarmonyMethod(typeof(CoherentTerrainMod).GetMethod("GenerationFinalize")));
#endif
   ModEvents.GameStartDone.RegisterHandler(Start);ModEvents.UnityUpdate.RegisterHandler(Update);ModEvents.WorldShuttingDown.RegisterHandler(Stop);
   // Publish compatibility only after every required patch and lifecycle hook succeeded.
   if(definition!=null)IweHelloPackage.RegisterGeneratorIdentity(definition.Id,identity);
   IweHelloPackage.RegisterGeneratorIdentity(WorldIdentity,identity);
   GameLog.Info("COHERENT_ARMED role="+(dedicated?"server":"client")+" fingerprint="+spec.Fingerprint+" seed="+spec.Seed+" nativeBoundsUnchanged=true");
  }
  internal static void Patch(Harmony harmony,Type type,string name,Type[] args,string handler,bool prefix)
  {
   var method=type.GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,args,null);
   if(method==null||method.GetMethodBody()==null)throw new InvalidOperationException("Unverified body/signature: "+type.Name+"."+name);
   RuntimeGuard.RequirePatchTarget(method);
   var hook=new HarmonyMethod(typeof(CoherentTerrainMod).GetMethod(handler,BindingFlags.Public|BindingFlags.Static));
   harmony.Patch(method,prefix:prefix?hook:null,postfix:prefix?null:hook);
  }
  public static void GenerationBegin(ChunkProviderGenerateWorld __instance,Chunk __1,ref long __state)
  {var raw=__instance.m_TerrainGenerator as TerrainFromRaw;if(raw!=null&&!__instance.bClientMode&&Active(raw,__1.X*16,__1.Z*16)){
   __state=Stopwatch.GetTimestamp();Interlocked.Increment(ref activeGenerations);
#if IWE_TERRAIN_SERVER
   var control=InfiniteNativeWorldAdapter.Generation;var at=new ChunkCoordinate(__1.X,__1.Z);if(control!=null)control.Began(at);
   // All planning happens here. An error leaves the chunk without a single written block; GenerationFinalize reports it.
   ChunkGenerationControl.Prepare(()=>{NativeFeatureDecorator.Prepare(__instance,__1,AdvancedWorldAdapter.BeginChunk(__1.X,__1.Z));return true;},Thread.Sleep);
#endif
   }}
  public static void GenerationEnd(Chunk __1,long __state)
  {if(__state==0)return;
#if IWE_TERRAIN_SERVER
   var control=InfiniteNativeWorldAdapter.Generation;if(control!=null)control.Ended(new ChunkCoordinate(__1.X,__1.Z));
#endif
   double ms=(Stopwatch.GetTimestamp()-__state)*1000.0/Stopwatch.Frequency;Interlocked.Increment(ref generatedChunks);int count;lock(regionGate){touchedRegions.Add(new RegionCoordinate(CoordinateConverter.FloorDivide(__1.X,32),CoordinateConverter.FloorDivide(__1.Z,32)));count=touchedRegions.Count;}GameLog.Info("COHERENT_GENERATION nativeTerrainMs="+ms.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" nativeChunksProduced=1 terrainGeneratedChunks="+Interlocked.Read(ref generatedChunks)+" terrainTouchedRegions="+count);}
  // The exception is passed on: hiding it would let the native engine keep, and later save, an incomplete chunk.
  public static Exception GenerationFinalize(Exception __exception,Chunk __1,long __state)
  {
   AdvancedWorldAdapter.EndChunk();if(__state==0)return __exception;Interlocked.Decrement(ref activeGenerations);
#if IWE_TERRAIN_SERVER
   bool failed=__exception!=null;ServerHealth.Current.JobDone((Stopwatch.GetTimestamp()-__state)*1000.0/Stopwatch.Frequency,!failed);
   if(failed)
   {
    Interlocked.Increment(ref failures);var control=InfiniteNativeWorldAdapter.Generation;var at=new ChunkCoordinate(__1.X,__1.Z);var state=control==null?WorkState.None:control.Failed(at,__exception);
    if(FaultPolicy.Handleable(__exception)){var scope=FaultPolicy.Classify(__exception);ServerHealth.Current.Report(scope==FaultScope.Critical?scope:FaultScope.Isolated,new FaultContext("chunk-generation","chunk:"+__1.X+","+__1.Z,state.ToString(),control==null?0:control.Ledger.FailureCount(at)),__exception);}
   }
#endif
   return __exception;
  }
  public static void BindBiome(WorldBiomeProviderFromImage __instance)
  {
   if(Source==null||__instance.worldName!=WorldName)return;
   NativeScope existing;if(!biomes.TryGetValue(__instance,out existing)){if(Interlocked.Increment(ref biomeProviders)>4)throw new InvalidOperationException("Unexpected biome provider count.");biomes.GetValue(__instance,key=>new NativeScope(key));}
#if IWE_TERRAIN_SERVER
   int added=NativeFeatures.Prepare();if(added>0)GameLog.Info("IWE_FEATURE_TABLES added="+added);
#endif
   GameLog.Info("COHERENT_BIOMES_BOUND names=pine_forest,desert,snow,burnt_forest");
  }
  public static void BindTerrain(TerrainFromRaw __instance,IBiomeProvider __1)
  {var p=__1 as WorldBiomeProviderFromImage;NativeScope scope;if(p!=null&&biomes.TryGetValue(p,out scope)){NativeScope existing;if(!terrains.TryGetValue(__instance,out existing)){if(Interlocked.Increment(ref terrainProviders)>4)throw new InvalidOperationException("Unexpected terrain provider count.");terrains.GetValue(__instance,key=>scope);}targetBound=true;
#if IWE_TERRAIN_CLIENT
   NativeTerrainRendering.Active=AdvancedWorldAdapter.Enabled&&IweHelloPackage.IsValidated(null);
#endif
   GameLog.Info("COHERENT_HEIGHT_BOUND source=TerrainFromRaw");}}
  public static bool HasTargetBindings{get{return targetBound;}}
  internal static bool IsBoundBiome(WorldBiomeProviderFromImage provider){NativeScope scope;return biomes.TryGetValue(provider,out scope);}
  private static bool Active(TerrainFromRaw provider,int x,int z){NativeScope scope;return Source!=null&&Covered(x,z)&&terrains.TryGetValue(provider,out scope);}
  public static bool RawHeight(ChunkProviderGenerateWorldFromRaw __instance,int __0,int __1,ref float __result)
  {var native=__instance.m_BiomeProvider as WorldBiomeProviderFromImage;NativeScope scope;int x=__0,z=__1;if(standalone){x-=__instance.heightMapWidth/2;z-=__instance.heightMapHeight/2;}if(Source==null||native==null||!biomes.TryGetValue(native,out scope)||!Covered(x,z))return true;__result=Sample(x,z).Height;return false;}

  public static bool Height(TerrainFromRaw __instance,int __0,int __1,ref float __result)
  {if(!Active(__instance,__0,__1))return true;__result=Sample(__0,__1).Height;Interlocked.Increment(ref heightReads);return false;}
  public static bool HeightByte(TerrainFromRaw __instance,int __0,int __1,ref byte __result)
  {if(!Active(__instance,__0,__1))return true;__result=Sample(__0,__1).HeightByte;return false;}
  public static bool Density(TerrainFromRaw __instance,int __0,int __1,int __2,ref sbyte __result)
  {if(!Active(__instance,__0,__2))return true;var s=Sample(__0,__2);__result=CoherentTerrainProvider.Density(s.Height,__1,__1<=s.HeightByte);return false;}
  public static bool FillDensity(TerrainFromRaw __instance,Chunk __0,int __1,int __2,int __3,BlockValue __4)
  {int x=checked(__0.X*16+__1),z=checked(__0.Z*16+__3);if(!Active(__instance,x,z))return true;if(AdvancedWorldAdapter.Enabled){NativeScope scope;terrains.TryGetValue(__instance,out scope);AdvancedWorldAdapter.Write(__0,__1,__2,__3,__4,scope.AdvancedBlocks);}
   __0.SetDensity(__1,__2,__3,CoherentTerrainProvider.Density(Sample(x,z).Height,__2,__4.Block.shape.IsTerrain()));Interlocked.Increment(ref densityWrites);return false;}
  public static bool Biome(WorldBiomeProviderFromImage __instance,int __0,int __1,ref BiomeDefinition __result)
  {NativeScope scope;if(Source==null||!Covered(__0,__1)||!biomes.TryGetValue(__instance,out scope))return true;__result=scope.Biomes[AdvancedWorldAdapter.Enabled?(int)AdvancedWorldAdapter.Source.Biome(__0,__1):(int)Sample(__0,__1).Biome];Interlocked.Increment(ref biomeReads);return false;}
  public static bool BiomeIntensity(WorldBiomeProviderFromImage __instance,int __0,int __1,ref float __2,ref BiomeDefinition __result)
  {bool original=Biome(__instance,__0,__1,ref __result);if(!original)__2=1;return original;}
  public static bool Surface(WorldBiomeProviderFromImage __instance,int __0,int __1,ref BlockValue __result)
  {NativeScope scope;if(Source==null||!Covered(__0,__1)||!biomes.TryGetValue(__instance,out scope))return true;__result=AdvancedWorldAdapter.Enabled?scope.AdvancedBlocks[(int)AdvancedWorldAdapter.Column(__0,__1).Surface]:scope.Surfaces[(int)Sample(__0,__1).Biome];return false;}
#if IWE_TERRAIN_CLIENT
  private ProceduralDistantRenderer proceduralLod;private bool lodFailed;
#endif
  // Independent parts of one frame. A failing report or probe must not cost the players their world.
  private static void Part(string component,Action work){try{work();}catch(Exception error)when(FaultPolicy.Handleable(error)){ServerHealth.Current.Report(new FaultContext(component,recovery:"next-interval"),error);}}
  private void Update(ref ModEvents.SUnityUpdateData data)
  {
#if IWE_TERRAIN_CLIENT
   NativeTerrainRendering.Active=AdvancedWorldAdapter.Enabled&&HasTargetBindings&&IweHelloPackage.IsValidated(null);
#endif
   if(Source==null)return;
   try
   {
#if !IWE_TERRAIN_CLIENT
    Probe();
    if(worldReady&&Expansion!=null)expansionProbe.Update();
#endif
    if(worldReady&&InfiniteNativeWorldAdapter.Current!=null)InfiniteNativeWorldAdapter.Current.Update(Interlocked.Read(ref failures)>0);
#if IWE_TERRAIN_SERVER
    if(worldReady&&InfiniteNativeWorldAdapter.Current!=null)Part("traders",()=>NativeTraders.Pump(ServerHealth.ProcessClock()));
#endif
#if IWE_TERRAIN_CLIENT
    if(worldReady&&!lodFailed&&InfiniteNativeWorldAdapter.DiagnosticScope&&Environment.GetEnvironmentVariable("IWE_PROCEDURAL_LOD")=="1"){
     try{var player=GameManager.Instance.World.GetPrimaryPlayer();if(player!=null)PlayerPositionDiagnostics.Note("client-final",player.position);if(proceduralLod==null)proceduralLod=new ProceduralDistantRenderer();proceduralLod.Update(GameManager.Instance.World);}
     catch(Exception error){lodFailed=true;if(proceduralLod!=null){proceduralLod.Stop();proceduralLod=null;}new GameLog().Error("M7_LOD_RENDERER_DISABLED",error);}
    }
#endif
    if(worldReady&&PlayableCorridorAdapter.Current!=null)PlayableCorridorAdapter.Current.Update(Interlocked.Read(ref failures)>0);
    if(DateTime.UtcNow>=nextMetric){
#if IWE_TERRAIN_CLIENT
     if(RuntimeGuard.Enabled(GameCapability.DistantView))CoherentDistantAdapter.Report();
#endif
nextMetric=DateTime.UtcNow.AddSeconds(2);Part("terrain-report",AdvancedWorldAdapter.Report);
#if !IWE_TERRAIN_CLIENT
     Part("player-report",ReportPlayers);
#endif
     GameLog.Info("COHERENT_METRIC terrainHeightReads="+Interlocked.Read(ref heightReads)+" terrainBiomeReads="+Interlocked.Read(ref biomeReads)+" terrainDensityWrites="+Interlocked.Read(ref densityWrites)+" terrainErrors="+Interlocked.Read(ref failures)+" terrainCacheHits="+Interlocked.Read(ref sampleHits)+" terrainCacheMisses="+Interlocked.Read(ref sampleMisses)+" terrainActiveJobs="+Interlocked.Read(ref activeGenerations));}
    updateFaults=0;
   }catch(Exception ex)when(FaultPolicy.Handleable(ex)){
    // Clients and chunks have their own boundaries. What arrives here concerns the whole world: a passing error is repeated with
    // the next frame, a lasting one stops the world instead of running on without a working authority.
    if(++updateFaults<UpdateFaultLimit&&FaultPolicy.Classify(ex)!=FaultScope.Critical){ServerHealth.Current.Report(FaultScope.Recoverable,new FaultContext("world-update",recovery:"next-frame",attempt:updateFaults),ex);return;}
    if(InfiniteNativeWorldAdapter.Current!=null)InfiniteNativeWorldAdapter.Current.Fail();if(PlayableCorridorAdapter.Current!=null)PlayableCorridorAdapter.Current.Fail();verified=true;Interlocked.Increment(ref failures);
#if IWE_TERRAIN_CLIENT
    new GameLog().Error("COHERENT_PROBE_FAILED",ex);
#else
    ServerHealth.Current.Report(FaultScope.Critical,new FaultContext("COHERENT_PROBE_FAILED"),ex);
#endif
   }
  }
  private void ReportPlayers()
  {
   if(!worldReady||GameManager.Instance.World==null||ConnectionManager.Instance==null)return;
   foreach(var client in ConnectionManager.Instance.Clients.list){var player=GameManager.Instance.World.GetEntity(client.entityId) as EntityPlayer;if(player==null)continue;var p=player.GetBlockPosition();if(!Covered(p.x,p.z)){GameLog.Info("COHERENT_PLAYER_OUTSIDE entity="+client.entityId);continue;}var sample=Sample(p.x,p.z);var column=AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Column(p.x,p.z):null;GameLog.Info("COHERENT_PLAYER_BIOME entity="+client.entityId+" biome="+(column==null?sample.Biome.ToString():column.Biome.ToString())+" surface="+(column==null?sample.SurfaceBlock:AdvancedWorldGenerator.BlockNames[(int)column.Surface])+" landscape="+sample.Landscape);}
  }
  private void Start(ref ModEvents.SGameStartDoneData data)
  {
#if IWE_TERRAIN_CLIENT
   Begin();
#else
   // A world whose authority could not be set up is held in the safe state; it never runs half initialised.
   try{Begin();if(InfiniteNativeWorldAdapter.Current!=null)CityPoiRegistry.Open((ChunkProviderGenerateWorld)GameManager.Instance.World.ChunkCache.ChunkProvider);}
   catch(Exception error)when(FaultPolicy.Handleable(error)){if(InfiniteNativeWorldAdapter.Current!=null)InfiniteNativeWorldAdapter.Current.Fail();ServerHealth.Current.Report(FaultScope.Critical,new FaultContext("world-authority-start"),error);}
#endif
  }
  private void Begin()
  {worldReady=true;if(InfiniteNativeWorldAdapter.Current!=null)InfiniteNativeWorldAdapter.Current.Start(GameManager.Instance.World);if(PlayableCorridorAdapter.Current!=null)PlayableCorridorAdapter.Current.Start(GameManager.Instance.World);GameLog.Info("COHERENT_WORLD_READY terrainProviders="+terrainProviders+" biomeProviders="+biomeProviders);
#if IWE_TERRAIN_CLIENT
   if(HasTargetBindings&&RuntimeGuard.Enabled(GameCapability.DistantView))RequireDistantAdapter();
#endif
  }
#if IWE_TERRAIN_CLIENT
  private static void RequireDistantAdapter()
  {
   var driver=UnityDistantTerrainTest.Instance;if(driver!=null&&driver.unityTerrain!=null&&!(driver.unityTerrain.terrainHeights is CoherentDistantAdapter))throw new InvalidOperationException("Coherent world loaded without the required LOD adapter.");
  }
#endif
  private void Probe()
  {
   if(!worldReady||verified||Environment.GetEnvironmentVariable("IWE_COHERENT_PROBE")!="1"||GameManager.Instance.World==null)return;
   var world=GameManager.Instance.World;var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;if(provider==null||provider.levelName!=WorldName||!HasTargetBindings)return;
   if(!requested){for(int z=-1;z<=1;z++)for(int x=30;x<=33;x++)provider.RequestChunk(x,z);requested=true;return;}
   var a=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(31,0));var b=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(32,0));if(a==null||b==null||a.NeedsDecoration||b.NeedsDecoration)return;
   var s=Source.Sample(497,1);if(a.GetTerrainHeight(1,1)!=s.HeightByte||b.GetTerrainHeight(1,1)!=Source.Sample(513,1).HeightByte||a.GetBiomeId(1,1)!=provider.m_BiomeProvider.GetBiomeAt(497,1).m_Id)throw new InvalidOperationException("Native coherent height/biome mismatch.");
   if(standalone){int half=(int)Source.Profile.MaxX;float disk=provider.heightMap.GetAt(497+half,1+half);if(Math.Abs(disk-s.Height)>1f/257+.0001f||provider.GetHeight(497+half,1+half)!=s.Height)throw new InvalidOperationException("Standalone DTM/index mapping differs from coherent source.");GameLog.Info("IWE_BOOTSTRAP_HEIGHTS_VERIFIED rawQuantizationMax=0.0039 nativeRawIndices=true");}
   var random=Utils.RandomFromSeedOnPos(a.X,a.Z,world.Seed);
   try{provider.generateTerrain(world,a,random,new Vector3i(511,0,8),new Vector3i(1,256,1),false,true);}finally{GameRandomManager.Instance.FreeGameRandom(random);}
   if(a.GetTerrainHeight(15,8)!=Source.Sample(511,8).HeightByte)throw new InvalidOperationException("Seven-argument rebuild reverted to vanilla height.");
   if(a.GetBlock(1,s.HeightByte,1).Block.GetBlockName()!=s.SurfaceBlock)throw new InvalidOperationException("Native surface does not match the central biome material.");
   bool restored=a.GetBlock(1,20,1).isair;if(a.GetBlock(2,20,1).isair||b.GetBlock(1,20,1).isair)throw new InvalidOperationException("Native reference voxels are empty.");
   a.SetBlockRaw(1,20,1,BlockValue.Air);a.SetDensity(1,20,1,MarchingCubes.DensityAir);a.isModified=true;provider.SaveAll();verified=true;
   GameLog.Info("COHERENT_NATIVE_PROBE heights=true biomes=true marker="+(restored?"restored":"created")+" rebuild=true surface="+s.SurfaceBlock+" renderingTested=false");
  }
  private void Stop(ref ModEvents.SWorldShuttingDownData data){
#if IWE_TERRAIN_CLIENT
if(RuntimeGuard.Enabled(GameCapability.WorldMap))InfiniteMapAdapter.Reset();
if(RuntimeGuard.Enabled(GameCapability.Minimap))HudMinimap.Reset();

#endif
   // State is reset first: an error in one component must not carry this world over into the next.
   worldReady=false;targetBound=false;terrainProviders=0;biomeProviders=0;updateFaults=0;Interlocked.Exchange(ref failures,0);
   if(InfiniteNativeWorldAdapter.Current!=null)Part("world-adapter-stop",InfiniteNativeWorldAdapter.Current.Stop);if(PlayableCorridorAdapter.Current!=null)Part("corridor-stop",PlayableCorridorAdapter.Current.Stop);
   // Weak provider bindings remain valid for already-running native jobs until those providers are collected.
#if IWE_TERRAIN_CLIENT
   NativeTerrainRendering.Active=false;if(proceduralLod!=null){proceduralLod.Stop();proceduralLod=null;}lodFailed=false;
   if(RuntimeGuard.Enabled(GameCapability.DistantView))CoherentDistantAdapter.ClearCaches();
#endif
}
  private sealed class NativeScope
  {
   public readonly BlockValue[] AdvancedBlocks;
   public readonly BiomeDefinition[] Biomes=new BiomeDefinition[5];public readonly BlockValue[] Surfaces=new BlockValue[5];
   public NativeScope(WorldBiomeProviderFromImage native)
   {AdvancedBlocks=AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.ResolveBlocks():null;var names=new[]{"pine_forest","desert","snow",AdvancedWorldAdapter.Enabled?"wasteland":"burnt_forest","burnt_forest"};var blocks=new[]{"terrForestGround","terrDesertGround","terrSnow","terrBurntForestGround","terrBurntForestGround"};for(int i=0;i<5;i++){Biomes[i]=native.m_Biomes.GetBiome(names[i]);Surfaces[i]=Block.GetBlockValue(blocks[i],false);if(Biomes[i]==null||Surfaces[i].isair)throw new InvalidOperationException("Missing native biome/material "+names[i]);}}
  }
 }
}
