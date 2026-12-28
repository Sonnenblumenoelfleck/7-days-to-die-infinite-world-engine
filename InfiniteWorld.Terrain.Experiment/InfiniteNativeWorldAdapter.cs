using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using InfiniteWorld.Core;
using InfiniteWorld.Bridge;
using InfiniteWorld.Generation;
using HarmonyLib;
using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Generic identity-mapped native integration; not a claim that the original engine supports Int64 positions.</summary>
 public sealed class InfiniteNativeWorldAdapter
 {
  public static InfiniteNativeWorldAdapter Current{get;private set;}
  public static bool Enabled{get{return Current!=null;}}
  private readonly IweWorldDefinition definition;private readonly Stopwatch clock=new Stopwatch();private World owner;
  public IweInfiniteWorld Model{get;private set;}
  private readonly InfiniteClientLease lease=new InfiniteClientLease();private long nextPulse,nextLog;private bool failed;
  private long boundaryQueries,radiationQueries;private long waitingQueries=0;
#if IWE_TERRAIN_SERVER
  private long requests,nextFull;
#endif
#if IWE_TERRAIN_SERVER
  private sealed class Peer{public string Id;public Guid Token,Validation;public long LastOffer;public ChunkCoordinate Previous;public bool Outside;}
  private readonly Dictionary<ClientInfo,Peer> peers=new Dictionary<ClientInfo,Peer>();
  // A client whose service failed rests for a moment; the others are served in the same pulse.
  private readonly Dictionary<ClientInfo,long> resting=new Dictionary<ClientInfo,long>();private const int RestMs=5000;
  private readonly ChunkGenerationControl generation=new ChunkGenerationControl(ServerHealth.ProcessClock);
  public static ChunkGenerationControl Generation{get{var c=Current;return c==null?null:c.generation;}}
  private InfiniteNativeProbe probe;private AdvancedNativeProbe advancedProbe;private PlayableNativeProbe playableProbe;private Preview4NativeProbe cityProbe;
#endif
  private InfiniteNativeWorldAdapter(IweWorldDefinition value){definition=value;}
  private static readonly NativeCoordinateWindow identityMapping=new NativeCoordinateWindow(new ChunkCoordinate(0,0),1);
  public static bool CanSample(long x,long z){int nx,nz;return Current!=null&&identityMapping.TryProject(IweInfiniteWorld.ChunkAt(new WorldPosition(x,z)),out nx,out nz);}
  public static void Install(string root,IweWorldDefinition definition,Harmony harmony)
  {
   bool active=Environment.GetEnvironmentVariable("IWE_INFINITE_WORLD")=="1";string marker=Path.Combine(root,".iwe-infinite");if(File.Exists(marker)!=active)throw new InvalidOperationException("Infinite world marker and activation differ.");if(!active)return;
   if(definition==null||Environment.GetEnvironmentVariable("IWE_PLAYABLE_CORRIDOR")=="1"||Environment.GetEnvironmentVariable("IWE_WORLD_EXPANSION")=="1"||File.Exists(Path.Combine(root,".iwe-playable"))||File.Exists(Path.Combine(root,".iwe-expansion"))||File.ReadAllText(marker)!=IweInfiniteWorld.Configuration)throw new InvalidOperationException("M6 requires a separate independent b10 world profile, not an M5 corridor.");
   string saved=Path.Combine(root,"userdata/IWE/infinite-mode.lock");if(File.Exists(saved)&&File.ReadAllText(saved)!=IweInfiniteWorld.Configuration)throw new InvalidOperationException("Saved world mode differs.");
   using(var sha=SHA256.Create())using(var stream=File.OpenRead(Path.Combine(root,"runtime/Data/Worlds",definition.Name,"radiation.png")))if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!="b044152915ed6e34cd342174a7d462451ea9089d252ea369c566dfa50ba27ffe")throw new InvalidOperationException("Unknown radiation data; refusing to replace gameplay hazards.");
   IwePlayablePackage.RequireDiscovery();Current=new InfiniteNativeWorldAdapter(definition);IwePlayablePackage.Received=Current.Receive;
   Patch(harmony,typeof(World),"InBoundsForPlayersPercent",new[]{typeof(Vector3)},"Percent",false);Patch(harmony,typeof(World),"IsPositionInBounds",new[]{typeof(Vector3)},"InBounds",false);Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetRadiationAt",new[]{typeof(int),typeof(int)},"Radiation",false);
#if IWE_TERRAIN_CLIENT
   Patch(harmony,typeof(EntityPlayerLocal),"WorldBoundsUpdate",Type.EmptyTypes,"BoundsUpdate",true);Patch(harmony,typeof(EntityPlayerLocal),"canEntityMove",Type.EmptyTypes,"CanMove",false);
#endif
   Patch(harmony,typeof(World),"ClampToValidWorldPos",new[]{typeof(Vector3)},"SpawnPosition",true);
   if(RuntimeGuard.Enabled(GameCapability.Diagnostics)){PlayerPositionDiagnostics.Install(harmony);if(RuntimeGuard.Enabled(GameCapability.DistantView))BoundaryDiagnostics.Install(root,definition,harmony);}
   if(!File.Exists(saved))AtomicFile.WriteText(saved,IweInfiniteWorld.Configuration);StandaloneWorldIntegration.InfiniteWorldEnabled=true;GameLog.Info("M6_ARMED build="+BuildIdentity.Id+" bootstrapAuthoritative=false mapping=identity-int16 finiteCorridor=false");
  }
  private static void Patch(Harmony harmony,Type type,string name,Type[] args,string handler,bool prefix){var target=type.GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,args,null);RuntimeGuard.RequirePatchTarget(target);var method=new HarmonyMethod(typeof(InfiniteNativeWorldAdapter).GetMethod(handler));harmony.Patch(target,prefix:prefix?method:null,postfix:prefix?null:method);BoundaryDiagnostics.Audit(target,typeof(InfiniteNativeWorldAdapter).GetMethod(handler));}
  private bool Owned(World world){if(world==null||world.ChunkCache==null||!object.ReferenceEquals(world,owner))return false;
#if IWE_TERRAIN_SERVER
   var raw=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;return raw!=null&&raw.levelName==definition.Name;
#else
   return object.ReferenceEquals(GameManager.Instance.World,world)&&IweHelloPackage.IsValidated(null)&&IweHelloPackage.ValidatedServerWorld==definition.Id;
#endif
  }
  public void Start(World world){Stop();
#if IWE_TERRAIN_SERVER
   owner=world;generation.Clear();ServerHealth.Current.Track("chunks",generation.Ledger);
#else
   // b10 GameStartDone precedes asynchronous client createWorld. Never retain that early reference.
   owner=null;
#endif
   var terrainSource=new CoherentWorldSource(CoherentTerrainMod.Source,AdvancedWorldAdapter.Source);Model=new IweInfiniteWorld(definition.Id,definition.Seed,terrainSource.Fingerprint,terrain:terrainSource);StandaloneWorldIntegration.InfiniteWorld=Model;clock.Restart();nextPulse=nextLog=0;failed=false;
#if IWE_TERRAIN_SERVER
   nextFull=0;
#endif
   GameLog.Info("M6_WORLD_START role="+RuntimeGuard.Current.Role+" eventWorldPresent="+(world!=null)+" binding="+(owner==null?"deferred":"bound"));
#if IWE_TERRAIN_SERVER
   if(Environment.GetEnvironmentVariable("IWE_M6_PROBE")=="1")probe=new InfiniteNativeProbe();
   if(AdvancedWorldAdapter.Enabled&&Environment.GetEnvironmentVariable("IWE_M8_PROBE")=="1")advancedProbe=new AdvancedNativeProbe();
   if(AdvancedWorldAdapter.Enabled&&Environment.GetEnvironmentVariable("IWE_PP4_NATIVE_PROBE")=="1")cityProbe=new Preview4NativeProbe();
   if(AdvancedWorldAdapter.Enabled&&AdvancedWorldAdapter.Source.Features&&Environment.GetEnvironmentVariable("IWE_FEATURE_PROBE")=="1")playableProbe=new PlayableNativeProbe();
#endif
  }
  public void Stop(){if(Model!=null)Model.Stop();StandaloneWorldIntegration.InfiniteWorld=null;owner=null;lease.Clear();IwePlayablePackage.Clear();IwePoiPackage.Clear();NativePoiSync.Clear();
#if IWE_TERRAIN_SERVER
   CityPoiRegistry.Stop();peers.Clear();resting.Clear();generation.Clear();probe=null;advancedProbe=null;playableProbe=null;cityProbe=null;
#endif
  }
  public void Fail(){failed=true;lease.Revoke();if(Model!=null)Model.Fail();}
  private static bool NativeReady(World w,int x,int z,bool client){var c=w.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(x,z));bool ready=c!=null&&c.X==x&&c.Z==z&&!c.InProgressUnloading&&!c.InProgressRegeneration&&!c.InProgressDecorating&&!c.NeedsDecoration&&(!client||c.IsCollisionMeshGenerated);if(ready&&!client)StaticBlockLodService.Observe(new ChunkCoordinate(x,z));return ready;}
  private static bool Neighbors(World w,int x,int z,bool client,int radius=1){for(int dz=-radius;dz<=radius;dz++)for(int dx=-radius;dx<=radius;dx++)if(!NativeReady(w,x+dx,z+dz,client))return false;return true;}
  public void Update(bool generationFailed)
  {
#if IWE_TERRAIN_CLIENT
   // Binding requires the verified peer identity AND the world-specific native terrain binding.
   // This runs before Owned: otherwise a null GameStartDone world can never recover.
   var candidate=GameManager.Instance.World;
   if(Model!=null&&!failed&&ClientWorldBinding.MayAttach(owner,candidate,candidate!=null&&candidate.ChunkCache!=null,CoherentTerrainMod.HasTargetBindings,IweHelloPackage.IsValidated(null),IweHelloPackage.ValidatedServerWorld,definition.Id)){owner=candidate;GameLog.Info("M6_WORLD_BOUND role=client build="+BuildIdentity.Id+" world="+definition.Id+" deferred=true");}
#endif
   if(BoundaryDiagnostics.Enabled)BoundaryDiagnostics.Trace("update",()=>DiagnosticState());
   if(!Owned(owner)||Model==null)return;
#if IWE_TERRAIN_CLIENT
   // The game only stores received trader areas and applies them while it loads a world. Places registered later need the same step.
   if(World.traderAreas!=null)owner.SetupTraders();
   if(generationFailed)Fail();
#endif
   IwePlayablePackage.Pump();IwePoiPackage.Pump();NativePoiSync.RefreshFinder();long now=clock.ElapsedMilliseconds;if(now<nextPulse)return;nextPulse=now+250;
#if IWE_TERRAIN_CLIENT
   if(!ConnectionManager.Instance.IsConnected){lease.Clear();return;}var player=owner.GetPrimaryPlayer();if(player==null||lease.Token==Guid.Empty)return;var p=player.GetBlockPosition();var c=IweInfiniteWorld.ChunkAt(new WorldPosition(p.x,p.z));int x,z;
   if(!Model.NativeWindow.TryProject(c,out x,out z)){lease.Revoke();if(now>=nextLog){nextLog=now+2000;GameLog.Info("M6_MAPPING_REQUIRED logicalPositionValid=true");}return;}
   bool ready=!failed&&Neighbors(owner,x,z,true,2)&&owner.IsChunkAreaCollidersLoaded(p.x,p.z);if(!ready)lease.Revoke();int sequence=lease.RequestReady(x,z,now);ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(2,lease.Token,lease.Revision,sequence,x,z,ready),false);
   if(now>=nextLog){nextLog=now+2000;GameLog.Info("M6_CLIENT collisionReady="+ready+" admitted="+lease.Allows(p.x,p.z,now)+" x="+p.x+" z="+p.z+" logicalPositionValid=true");}
  }
#else
   if(StandaloneWorldIntegration.ServerSessionFailed)Fail();if(!StandaloneWorldIntegration.ServerSessionReady)return;
   if(probe!=null)probe.Before(Model);if(advancedProbe!=null)advancedProbe.Before(Model);if(playableProbe!=null)playableProbe.Before(Model);if(cityProbe!=null)cityProbe.Before(Model);
   var present=new HashSet<ClientInfo>();
   foreach(var client in new List<ClientInfo>(ConnectionManager.Instance.Clients.list))
   {
    long until;if(resting.TryGetValue(client,out until)){if(now<until)continue;resting.Remove(client);}
    try{Serve(client,now,present);}
    catch(Exception error)when(FaultPolicy.Handleable(error)){present.Remove(client);if(resting.Count<64)resting[client]=now+RestMs;PeerFaults.Fault("client-service",client,error);}
   }
   foreach(var c in new List<ClientInfo>(peers.Keys))if(!present.Contains(c)){Model.RemoveActor(peers[c].Id);peers.Remove(c);}
   foreach(var c in new List<ClientInfo>(resting.Keys))if(now>=resting[c]+60000)resting.Remove(c);
   var desired=Model.Desired();generation.Keep(new HashSet<ChunkCoordinate>(desired));
   int dispatched=0,queued=0;var raw=(ChunkProviderGenerateWorldFromRaw)owner.ChunkCache.ChunkProvider;lock(((System.Collections.ICollection)raw.m_ChunkQueue.list).SyncRoot)queued=raw.m_ChunkQueue.list.Count;
   if(generation.NativeStalled(queued))ServerHealth.Current.RequireRestart("native-generation-stalled",new FaultContext("native-generation","queue:"+queued,"restart-server"),new TimeoutException("The native chunk queue has not been worked on for "+ChunkGenerationControl.NativeStallMs+" ms."));
   foreach(var c in desired)
    try{Offer(raw,c,ref dispatched);}
    // One chunk: its request waits and is limited, all other chunks go on.
    catch(Exception error)when(FaultPolicy.Handleable(error)){var state=generation.Failed(c,error);ServerHealth.Current.Report(new FaultContext("chunk-request","chunk:"+c.X+","+c.Z,state.ToString(),generation.Ledger.FailureCount(c)),error);}
   if(probe!=null)probe.After(Model,owner,raw);if(advancedProbe!=null)advancedProbe.After(Model,owner,raw);if(playableProbe!=null)playableProbe.After(Model,owner,raw);if(cityProbe!=null)cityProbe.After(Model,owner,raw);
   if(now>=nextLog){nextLog=now+2000;GameLog.Info("M6_METRIC m6Desired="+Model.DesiredCount+" m6Ready="+Model.ReadyCount+" m6Pending="+(generation.Ledger.Tally(WorkState.Queued)+generation.Ledger.Tally(WorkState.Generating))+" m6Requests="+requests+" m6BoundaryQueries="+boundaryQueries+" m6WaitingQueries="+waitingQueries+" m6RadiationQueries="+radiationQueries+" bootstrapUsedForValidity=false");}
  }
  private void Offer(ChunkProviderGenerateWorldFromRaw raw,ChunkCoordinate c,ref int dispatched)
  {
   int x,z;if(!Model.NativeWindow.TryProject(c,out x,out z))return;CityPoiRegistry.Request(raw,c);bool ready=NativeReady(owner,x,z,false);Model.Observe(c,ready);generation.Observe(c,ready);
   if(ready||failed||dispatched>=ChunkGenerationControl.RequestBudget(peers.Count))return;
   lock(((System.Collections.ICollection)raw.m_ChunkQueue.list).SyncRoot){if(raw.m_ChunkQueue.list.Count>=128||!generation.MayRequest(c))return;raw.RequestChunk(x,z);}requests++;dispatched++;
  }
  private void Serve(ClientInfo c,long now,HashSet<ClientInfo> present)
  {
    if(!IweHelloPackage.IsValidated(c))return;var player=owner.GetEntity(c.entityId) as EntityPlayer;if(player==null)return;present.Add(c);Peer peer;
    if(peers.TryGetValue(c,out peer)&&peer.Validation!=IweHelloPackage.ValidationEpoch(c)){Model.RemoveActor(peer.Id);peers.Remove(c);}
    var p=player.GetBlockPosition();if(!peers.TryGetValue(c,out peer)){if(peers.Count>=IweInfiniteWorld.MaximumActors){if(now>=nextFull){nextFull=now+30000;GameLog.Info("IWE_PLAYER_LIMIT limit="+IweInfiniteWorld.MaximumActors+" waitingEntity="+c.entityId+" movementGranted=false");}return;}peer=new Peer{Id=Guid.NewGuid().ToString("N"),Validation=IweHelloPackage.ValidationEpoch(c)};peer.Token=Model.ConnectActor(peer.Id,new WorldPosition(p.x,p.z),definition.Id,Model.Profile);peers.Add(c,peer);}
    var chunk=IweInfiniteWorld.ChunkAt(new WorldPosition(p.x,p.z));Model.SetActor(peer.Id,new WorldPosition(p.x,p.z),Math.Sign((decimal)chunk.X-peer.Previous.X),Math.Sign((decimal)chunk.Z-peer.Previous.Z));peer.Previous=chunk;
    // Beyond the native chunk range nothing is requested and no movement is granted. The position itself is left to its owner, the native server.
    int nx,nz;bool outside=!Model.NativeWindow.TryProject(chunk,out nx,out nz);if(outside!=peer.Outside){peer.Outside=outside;GameLog.Info("IWE_NATIVE_RANGE entity="+c.entityId+" outside="+outside+" x="+p.x+" z="+p.z+" limit="+NativeCoordinateWindow.NativeBlockLimit);}
    if(now-peer.LastOffer>=500){c.SendPackage(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(1,peer.Token,checked((int)Model.NativeWindow.Epoch),0,0,0,false));peer.LastOffer=now;}
    NativePoiSync.Send(c,owner,p.x,p.z,now);
  }
#endif
  private void Receive(IwePlayablePackage m,ClientInfo sender){if(BoundaryDiagnostics.Enabled)BoundaryDiagnostics.Trace("control",()=>"kind="+m.Kind+" owned="+Owned(owner)+" failed="+failed);if(!Owned(owner)||failed)return;long now=clock.ElapsedMilliseconds;
#if IWE_TERRAIN_SERVER
   Peer peer;if(sender==null||m.Kind!=2||m.Revision!=Model.NativeWindow.Epoch||!IweHelloPackage.IsValidated(sender)||!peers.TryGetValue(sender,out peer)||peer.Validation!=IweHelloPackage.ValidationEpoch(sender))return;
   var center=Model.NativeWindow.Restore(m.X,m.Z,m.Revision);if(Model.Confirm(peer.Id,m.Token,m.Revision,m.Sequence,center,m.Ready,now))sender.SendPackage(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(3,peer.Token,m.Revision,m.Sequence,m.X,m.Z,true));
#else
   if(sender!=null||!IweHelloPackage.IsValidated(null))return;if(m.Kind==1)lease.Offer(m.Token,m.Revision);else if(m.Kind==3&&m.Ready&&lease.Grant(m.Token,m.Revision,m.Sequence,m.X,m.Z,now))GameLog.Info("M6_CLIENT_CONFIRMED center="+m.X+","+m.Z);
#endif
  }
  private bool Position(Vector3 p,out WorldPosition position){position=default(WorldPosition);if(float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||float.IsInfinity(p.x)||float.IsInfinity(p.y)||float.IsInfinity(p.z)||p.y<0||p.y>=256||p.x<NativeCoordinateWindow.MinimumNativeBlock||p.x>=NativeCoordinateWindow.NativeBlockLimit||p.z<NativeCoordinateWindow.MinimumNativeBlock||p.z>=NativeCoordinateWindow.NativeBlockLimit)return false;position=new WorldPosition((long)Math.Floor(p.x),(long)Math.Floor(p.z));return true;}
  private bool Available(Vector3 p){WorldPosition pos;if(failed||!Position(p,out pos)||!Owned(owner))return false;var chunk=IweInfiniteWorld.ChunkAt(pos);int x,z;if(!Model.NativeWindow.TryProject(chunk,out x,out z))return false;long now=clock.ElapsedMilliseconds;
#if IWE_TERRAIN_SERVER
   return StandaloneWorldIntegration.ServerSessionReady&&!StandaloneWorldIntegration.ServerSessionFailed&&Model.NativeAvailability(pos,c=>NativeReady(owner,checked((int)c.X),checked((int)c.Z),false))==WorldAvailability.NativeReady;
#else
   return lease.Allows(pos.X,pos.Z,now)&&Neighbors(owner,x,z,true)&&owner.IsChunkAreaCollidersLoaded((int)pos.X,(int)pos.Z);
#endif
  }
  public static string BoundWorldId{get{var c=Current;return c==null||c.owner==null?null:c.definition.Id;}}
  public static bool SpawnPosition(World __instance,Vector3 __0,ref Vector3 __result)
  {
   var c=Current;if(c==null||!c.Owned(__instance))return true;
   // A saved flight position can exceed the native vertical voxel range. Its
   // horizontal location is still valid; do not hand it to Vanilla's finite-map clamp.
   if(float.IsNaN(__0.y)||float.IsInfinity(__0.y))return true;
   var horizontal=new Vector3(__0.x,128,__0.z);WorldPosition p;if(!c.Position(horizontal,out p))return true;
   __result=new Vector3(__0.x,Mathf.Clamp(__0.y,1,254),__0.z);
   PlayerPositionDiagnostics.Note(__result.y==__0.y?"spawn-clamp-replaced":"spawn-vertical-range-corrected",__result);return false;
  }
  internal string DiagnosticState(){var current=GameManager.Instance.World;return "owner="+(owner!=null)+" current="+(current!=null)+" same="+ReferenceEquals(owner,current)+" cache="+(current!=null&&current.ChunkCache!=null)+" terrainBound="+CoherentTerrainMod.HasTargetBindings+" validated="+IweHelloPackage.IsValidated(null)+" worldMatch="+(IweHelloPackage.ValidatedServerWorld==definition.Id)+" owned="+Owned(owner)+" failed="+failed+" offer="+(lease.Token!=Guid.Empty)+" "+IwePlayablePackage.Diagnostics;}
  internal static bool DiagnosticWorldIdentity{get{var c=Current;if(c==null)return false;
#if IWE_TERRAIN_SERVER
   var w=GameManager.Instance.World;var raw=w==null||w.ChunkCache==null?null:w.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;return raw!=null&&raw.levelName==c.definition.Name;
#else
   return IweHelloPackage.IsValidated(null)&&IweHelloPackage.ValidatedServerWorld==c.definition.Id;
#endif
  }}
  internal static bool DiagnosticScope{get{var c=Current;return c!=null&&c.Owned(GameManager.Instance.World);}}
  public static void Percent(World __instance,Vector3 __0,ref float __result){var c=Current;float original=__result;bool scoped=c!=null&&c.Owned(__instance);if(scoped){__result=c.Available(__0)?1:0;Interlocked.Increment(ref c.boundaryQueries);}if(BoundaryDiagnostics.Enabled){float result=__result;BoundaryDiagnostics.Trace("percent",()=>"position="+__0+" native="+original+" result="+result+" owned="+scoped);}}
  public static void InBounds(World __instance,Vector3 __0,ref bool __result){var c=Current;if(c==null||!c.Owned(__instance))return;WorldPosition p;__result=c.Position(__0,out p);}
  public static void Radiation(WorldBiomeProviderFromImage __instance,ref float __result){var c=Current;float original=__result;bool scoped=c!=null&&c.Owned(c.owner)&&CoherentTerrainMod.IsBoundBiome(__instance);if(scoped){__result=0;Interlocked.Increment(ref c.radiationQueries);}if(BoundaryDiagnostics.Enabled){float result=__result;BoundaryDiagnostics.Trace("radiation",()=>"native="+original+" result="+result+" owned="+scoped);}}
#if IWE_TERRAIN_CLIENT
  public static bool BoundsUpdate(EntityPlayerLocal __instance){var c=Current;bool scoped=c!=null&&c.Owned(GameManager.Instance.World);if(BoundaryDiagnostics.Enabled)BoundaryDiagnostics.Trace("bounds-update",()=>"position="+__instance.position+" originalRuns="+!scoped);if(!scoped)return true;__instance.InWorldPercent=1;__instance.InWorldLookPercent=1;return false;}
  public static void CanMove(EntityPlayerLocal __instance,ref bool __result){var c=Current;if(c!=null&&c.Owned(GameManager.Instance.World)&&__result){__result=c.Available(__instance.position+__instance.moveDirection*2);if(!__result)Interlocked.Increment(ref c.waitingQueries);}if(BoundaryDiagnostics.Enabled){bool result=__result;BoundaryDiagnostics.Trace("movement",()=>"position="+__instance.position+" allowed="+result+" owned="+(c!=null&&c.Owned(GameManager.Instance.World)));}}
#endif
 }
}
