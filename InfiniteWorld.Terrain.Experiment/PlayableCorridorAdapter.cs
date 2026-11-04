using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using InfiniteWorld.Core;
using InfiniteWorld.Bridge;
using HarmonyLib;
using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Unity-thread finite corridor, server grants plus independently rechecked client colliders.</summary>
 public sealed class PlayableCorridorAdapter
 {
  public static PlayableCorridorAdapter Current{get;private set;}
  private readonly string worldId,profile;private readonly Stopwatch clock=new Stopwatch();private World owner;
  private PlayableAreaAuthority authority;private readonly PlayableClientLease lease=new PlayableClientLease();
#if IWE_TERRAIN_SERVER
  private sealed class Peer {public string Id;public Guid Token,Validation;public long LastOffer;}
  private readonly Dictionary<ClientInfo,Peer> peers=new Dictionary<ClientInfo,Peer>();private volatile Tuple<ClientInfo,Peer>[] authorizedPeers=new Tuple<ClientInfo,Peer>[0];private int requestCursor;private bool planned,probeSaved;private long requests;private readonly byte[] attempts=new byte[216];
#else
  private int lastReadySequence;
#endif
  private long nextPulse,nextLog;private long boundaryOverrides,radiationOverrides;private bool fatal;
#if IWE_TERRAIN_SERVER
  private PlayableAreaState lastState;private long denials;
#endif
  private PlayableCorridorAdapter(string world,string fingerprint){worldId=world;profile=fingerprint;}
  public static void Install(string root,IweWorldDefinition definition,Harmony harmony)
  {
   bool enabled=Environment.GetEnvironmentVariable("IWE_PLAYABLE_CORRIDOR")=="1";string file=Path.Combine(root,".iwe-playable");
   if(File.Exists(file)!=enabled)throw new InvalidOperationException("Playable marker and explicit activation must agree.");
   string mode=enabled?PlayableAreaAuthority.Configuration:"disabled";string saved=Path.Combine(root,"userdata/IWE/playable-mode.lock");
   if(File.Exists(saved)&&File.ReadAllText(saved)!=mode)throw new InvalidOperationException("Saved playable mode differs; use a fresh world.");
   if(!enabled){if(!File.Exists(saved))File.WriteAllText(saved,mode);return;}
   if(definition==null||definition.Size!=4096||RuntimeGuard.Current.Build!=10||CoherentTerrainMod.Expansion==null||File.ReadAllText(file)!=mode)throw new InvalidOperationException("Playable corridor requires the reviewed independent b10 expansion world.");
   // Only the exact synthetic border written by the IWE bootstrapper may be replaced.
   using(var sha=SHA256.Create())using(var stream=File.OpenRead(Path.Combine(root,"runtime/Data/Worlds",definition.Name,"radiation.png")))if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!="b044152915ed6e34cd342174a7d462451ea9089d252ea369c566dfa50ba27ffe")throw new InvalidOperationException("Radiation raster differs from the reviewed artificial border; corridor disabled.");
   IwePlayablePackage.RequireDiscovery();Current=new PlayableCorridorAdapter(definition.Id,definition.ProfileFingerprint);IwePlayablePackage.Received=Current.Receive;
   Patch(harmony,typeof(World),"InBoundsForPlayersPercent",new[]{typeof(Vector3)},"Percent");Patch(harmony,typeof(World),"IsPositionInBounds",new[]{typeof(Vector3)},"InBounds");Patch(harmony,typeof(WorldBiomeProviderFromImage),"GetRadiationAt",new[]{typeof(int),typeof(int)},"Radiation");
   if(!File.Exists(saved))File.WriteAllText(saved,mode);
   GameLog.Info("PLAYABLE_ARMED corridor=1888..2112,-64..64 defaultAdmission=closed runtime=b10");
  }
  private static void Patch(Harmony harmony,Type type,string name,Type[] args,string handler){var target=type.GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,args,null);RuntimeGuard.RequirePatchTarget(target);harmony.Patch(target,postfix:new HarmonyMethod(typeof(PlayableCorridorAdapter).GetMethod(handler)));}
  public void Start(World world){Stop();owner=world;if(world==null)return;authority=new PlayableAreaAuthority(true,worldId,profile);clock.Restart();nextPulse=nextLog=0;fatal=false;
#if IWE_TERRAIN_SERVER
   lastState=PlayableAreaState.Unknown;
#endif
  }
  private bool Owned(World world){if(world==null||world.ChunkCache==null||!CoherentTerrainMod.HasTargetBindings)return false;
#if IWE_TERRAIN_SERVER
   var p=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;return p!=null&&p.levelName==CoherentTerrainMod.WorldName;
#else
   return object.ReferenceEquals(GameManager.Instance.World,world)&&IweHelloPackage.IsValidated(null)&&IweHelloPackage.ValidatedServerWorld==worldId;
#endif
  }
  public void Stop(){if(authority!=null)authority.Stop();owner=null;lease.Clear();IwePlayablePackage.Clear();
#if IWE_TERRAIN_SERVER
   peers.Clear();authorizedPeers=new Tuple<ClientInfo,Peer>[0];requestCursor=0;planned=false;probeSaved=false;requests=0;Array.Clear(attempts,0,attempts.Length);
#endif
  }
  public void Fail(){fatal=true;lease.Revoke();if(authority!=null)authority.Observe(new ChunkCoordinate[0],true);}
  private static bool NativeReady(World world,int x,int z,bool client)
  {var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(x,z));return chunk!=null&&chunk.X==x&&chunk.Z==z&&!chunk.InProgressUnloading&&!chunk.InProgressRegeneration&&!chunk.InProgressDecorating&&!chunk.NeedsDecoration&&(!client||chunk.IsCollisionMeshGenerated);}
  private static bool Neighbors(World world,int x,int z,bool client,int radius=1){for(int dz=-radius;dz<=radius;dz++)for(int dx=-radius;dx<=radius;dx++)if(!NativeReady(world,x+dx,z+dz,client))return false;return true;}
  public void Update(bool generationFailed)
  {
   if(owner==null||!Owned(owner))return;if(generationFailed)Fail();IwePlayablePackage.Pump();long now=clock.ElapsedMilliseconds;if(now<nextPulse)return;nextPulse=now+250;
#if IWE_TERRAIN_SERVER
   if(StandaloneWorldIntegration.ServerSessionFailed)Fail();if(!StandaloneWorldIntegration.ServerSessionReady)return;
   bool demand=Environment.GetEnvironmentVariable("IWE_PLAYABLE_PROBE")=="1";var present=new HashSet<ClientInfo>();
   foreach(var c in ConnectionManager.Instance.Clients.list){if(!IweHelloPackage.IsValidated(c))continue;present.Add(c);var p=owner.GetEntity(c.entityId) as EntityPlayer;if(p==null)continue;var pos=p.GetBlockPosition();if(pos.x>=1760&&pos.x<2200&&pos.z>=-160&&pos.z<160)demand=true;
    Peer peer;if(peers.TryGetValue(c,out peer)&&peer.Validation!=IweHelloPackage.ValidationEpoch(c)){authority.Disconnect(peer.Id);peers.Remove(c);}
    if(!peers.TryGetValue(c,out peer)){if(peers.Count>=16)continue;peer=new Peer{Id=Guid.NewGuid().ToString("N"),Validation=IweHelloPackage.ValidationEpoch(c)};peer.Token=authority.Connect(peer.Id,worldId,profile);peers.Add(c,peer);}
    if(now-peer.LastOffer>=500){c.SendPackage(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(1,peer.Token,authority.Revision,0,0,0,false));peer.LastOffer=now;}
   }
   foreach(var c in new List<ClientInfo>(peers.Keys))if(!present.Contains(c)){authority.Disconnect(peers[c].Id);peers.Remove(c);GameLog.Info("PLAYABLE_CLIENT_REVOKED reason=disconnect");}
   var snapshot=new List<Tuple<ClientInfo,Peer>>();foreach(var item in peers)snapshot.Add(Tuple.Create(item.Key,item.Value));authorizedPeers=snapshot.ToArray();
   if(demand&&!fatal){if(!planned){authority.Plan();planned=true;GameLog.Info("PLAYABLE_PREPARING requiredChunks=160 wholeLogicalRegion=false");}var provider=(ChunkProviderGenerateWorldFromRaw)owner.ChunkCache.ChunkProvider;
    // Two-ring prefetch (216 chunks); inner halo (160) must finish. At most three requests per key.
    for(int i=0;i<16;i++){int index=requestCursor;requestCursor=(requestCursor+1)%216;int x=116+index%18,z=-6+index/18;if(!NativeReady(owner,x,z,false)&&attempts[index]<3){provider.RequestChunk(x,z);attempts[index]++;requests++;}}
   }
   var observed=new List<ChunkCoordinate>();if(planned)for(int z=-5;z<=4;z++)for(int x=117;x<=132;x++)if(NativeReady(owner,x,z,false))observed.Add(new ChunkCoordinate(x,z));authority.Observe(observed,fatal);
   var state=authority.State(now);
   if(state==PlayableAreaState.Ready&&!probeSaved&&Environment.GetEnvironmentVariable("IWE_PLAYABLE_PROBE")=="1"){probeSaved=true;((ChunkProviderGenerateWorldFromRaw)owner.ChunkCache.ChunkProvider).SaveAll();float originalBoundary=owner.InBoundsForPlayersPercent(new Vector3(2049,64,1));if(originalBoundary!=0)throw new InvalidOperationException("Unconfirmed client unexpectedly bypassed the native boundary.");GameLog.Info("PLAYABLE_NATIVE_READY readyChunks=160 nativeSaveRequested=true noClientGrant=true outsideBoundary="+originalBoundary+" survivalTested=false");}
if(state!=lastState){GameLog.Info("PLAYABLE_STATE state="+state+" readyChunks="+authority.ReadyChunks+" requiredChunks=160 regionComplete=false");lastState=state;}
   if(now>=nextLog){nextLog=now+2000;GameLog.Info("PLAYABLE_METRIC playableNativeReady="+authority.ReadyChunks+" playableRequired=160 playableGrantedChunks="+authority.PlayableChunks(now)+" playableActive="+(state==PlayableAreaState.Playable?1:0)+" playableRequests="+requests+" playableDenied="+denials+" playableBoundaryOverrides="+boundaryOverrides+" playableRadiationOverrides="+radiationOverrides+" state="+state+" region4ReadyChunks="+authority.RegionReadyChunks(4,0)+" regionRequiredChunks=1024");}
#else
   if(!ConnectionManager.Instance.IsConnected||!IweHelloPackage.IsValidated(null)){lease.Clear();return;}
   var player=owner.GetPrimaryPlayer();if(player==null||lease.Token==Guid.Empty)return;var pos=player.GetBlockPosition();bool ready=PlayableAreaAuthority.Contains(pos.x,pos.z)&&Neighbors(owner,World.toChunkXZ(pos.x),World.toChunkXZ(pos.z),true,2)&&owner.IsChunkAreaCollidersLoaded(pos.x,pos.z);
   if(!ready)lease.Revoke();lastReadySequence=lease.RequestReady(World.toChunkXZ(pos.x),World.toChunkXZ(pos.z),now);ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(2,lease.Token,lease.Revision,lastReadySequence,World.toChunkXZ(pos.x),World.toChunkXZ(pos.z),ready),false);
   if(now>=nextLog){nextLog=now+2000;GameLog.Info("PLAYABLE_CLIENT_LOCAL collisionReady="+ready+" granted="+lease.Allows(pos.x,pos.z,now)+" x="+pos.x+" z="+pos.z+" boundaryOverrides="+boundaryOverrides+" radiationOverrides="+radiationOverrides);}
#endif
  }
  private void Receive(IwePlayablePackage message,ClientInfo sender)
  {
   if(owner==null||fatal||!Owned(owner))return;long now=clock.ElapsedMilliseconds;
#if IWE_TERRAIN_SERVER
   Peer peer;if(sender==null||!IweHelloPackage.IsValidated(sender)||message.Kind!=2||!peers.TryGetValue(sender,out peer)||peer.Validation!=IweHelloPackage.ValidationEpoch(sender))return;
   var player=owner.GetEntity(sender.entityId) as EntityPlayer;if(player==null)return;var pos=player.GetBlockPosition();bool near=Math.Abs((long)World.toChunkXZ(pos.x)-message.X)<=2&&Math.Abs((long)World.toChunkXZ(pos.z)-message.Z)<=2;
   bool allowed=authority.Confirm(peer.Id,message.Token,message.Revision,message.Sequence,message.X,message.Z,message.Ready&&near,now);
   if(allowed){sender.SendPackage(NetPackageManager.GetPackage<IwePlayablePackage>().Setup(3,peer.Token,authority.Revision,message.Sequence,message.X,message.Z,true));}
   else denials++;
#else
   if(sender!=null||!IweHelloPackage.IsValidated(null))return;
   if(message.Kind==1)lease.Offer(message.Token,message.Revision);
   else if(message.Kind==3&&message.Ready&&lease.Grant(message.Token,message.Revision,message.Sequence,message.X,message.Z,now))GameLog.Info("PLAYABLE_CLIENT_CONFIRMED center="+message.X+","+message.Z+" lifetimeMs<=1500");
#endif
  }
  private bool Allows(World world,Vector3 position)
  {
   if(fatal||owner==null||!object.ReferenceEquals(world,owner)||float.IsNaN(position.y)||float.IsInfinity(position.y)||float.IsNaN(position.x)||float.IsNaN(position.z)||float.IsInfinity(position.x)||float.IsInfinity(position.z)||position.x<PlayableAreaAuthority.MinX||position.x>=PlayableAreaAuthority.MaxX||position.z<PlayableAreaAuthority.MinZ||position.z>=PlayableAreaAuthority.MaxZ||position.y<0||position.y>=256)return false;
   int x=(int)Math.Floor(position.x),z=(int)Math.Floor(position.z);long now=clock.ElapsedMilliseconds;
#if IWE_TERRAIN_SERVER
   if(!StandaloneWorldIntegration.ServerSessionReady||StandaloneWorldIntegration.ServerSessionFailed)return false;
   foreach(var pair in authorizedPeers)if(IweHelloPackage.IsValidated(pair.Item1)&&pair.Item2.Validation==IweHelloPackage.ValidationEpoch(pair.Item1)&&authority.Allows(pair.Item2.Id,x,z,now)&&Neighbors(owner,World.toChunkXZ(x),World.toChunkXZ(z),false))return true;return false;
#else
   return IweHelloPackage.IsValidated(null)&&lease.Allows(x,z,now)&&Neighbors(owner,World.toChunkXZ(x),World.toChunkXZ(z),true)&&owner.IsChunkAreaCollidersLoaded(x,z);
#endif
  }
  public static void Percent(World __instance,Vector3 __0,ref float __result){var c=Current;if(c!=null&&__result<1&&c.Allows(__instance,__0)){__result=1;if(Interlocked.Increment(ref c.boundaryOverrides)==1)GameLog.Info("PLAYABLE_BOUNDARY_REPLACED source=InBoundsForPlayersPercent x="+__0.x+" z="+__0.z);}}
  public static void InBounds(World __instance,Vector3 __0,ref bool __result){var c=Current;if(c!=null&&!__result&&c.Allows(__instance,__0)){__result=true;Interlocked.Increment(ref c.boundaryOverrides);}}
  public static void Radiation(WorldBiomeProviderFromImage __instance,int __0,int __1,ref float __result){var c=Current;if(c!=null&&__result>0&&CoherentTerrainMod.IsBoundBiome(__instance)&&c.Allows(c.owner,new Vector3(__0,64,__1))){__result=0;if(Interlocked.Increment(ref c.radiationOverrides)==1)GameLog.Info("PLAYABLE_RADIATION_REPLACED source=synthetic-bootstrap-raster x="+__0+" z="+__1);}}
 }
}
