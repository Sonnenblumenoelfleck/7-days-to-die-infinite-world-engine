using System;using HarmonyLib;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Bridge;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 public static class NativePoiSync
 {
  internal static FastTags<TagGroup.Global> QuestTagsForMetadata(string text){return string.IsNullOrWhiteSpace(text)?FastTags<TagGroup.Global>.none:FastTags<TagGroup.Global>.Parse(text);}
  internal static FastTags<TagGroup.Poi> PoiTagsForMetadata(string text){return string.IsNullOrWhiteSpace(text)?FastTags<TagGroup.Poi>.none:FastTags<TagGroup.Poi>.Parse(text);}
#if IWE_TERRAIN_SERVER
  private sealed class Peer{public Guid Validation;public long Last;public long Sequence;public readonly Dictionary<string,string> Sent=new Dictionary<string,string>();}
  private static readonly Dictionary<ClientInfo,Peer> peers=new Dictionary<ClientInfo,Peer>();
  public static void Install(){}
  public static void RefreshFinder(){}
  public static void Clear(){peers.Clear();}
  public static void Send(ClientInfo client,World world,long x,long z,long now)
  {
   if(!IweHelloPackage.IsValidated(client)||!AdvancedWorldAdapter.Enabled||!AdvancedWorldAdapter.Source.Features)return;Peer peer;if(!peers.TryGetValue(client,out peer)){if(peers.Count>=IweInfiniteWorld.MaximumActors){foreach(var old in peers.Keys.Where(c=>!ConnectionManager.Instance.Clients.list.Contains(c)).ToArray())peers.Remove(old);if(peers.Count>=IweInfiniteWorld.MaximumActors)return;}peer=new Peer();peers.Add(client,peer);}if(peer.Validation!=IweHelloPackage.ValidationEpoch(client)){peer.Validation=IweHelloPackage.ValidationEpoch(client);peer.Sent.Clear();peer.Last=0;}if(now-peer.Last<1000)return;peer.Last=now;int sent=0;var window=CityPoiRegistry.Nearby(x,z,4096).Take(256).ToDictionary(p=>p.Id);
   foreach(string id in peer.Sent.Keys.Where(id=>!window.ContainsKey(id)).Take(16).ToArray()){client.SendPackage(NetPackageManager.GetPackage<IwePoiPackage>().Setup(new PoiMetadataFrame{Id=id,Removed=true,Revision=++peer.Sequence,RegistryVersion=CityPoiRegistry.Version}));peer.Sent.Remove(id);sent++;}
   foreach(var frame in window.Values){if(sent>=32)break;string key;if(peer.Sent.TryGetValue(frame.Id,out key)&&key==frame.ContentKey)continue;var update=frame.Copy();update.Revision=++peer.Sequence;update.RegistryVersion=CityPoiRegistry.Version;client.SendPackage(NetPackageManager.GetPackage<IwePoiPackage>().Setup(update));peer.Sent[frame.Id]=frame.ContentKey;sent++;}
   if(sent>0)GameLog.Info("PP4_POI_SYNC_SENT count="+sent+" publicMetadataOnly=true validatedPeer=true");
  }
#else
  private sealed class LodIdentity{public string Id;}
  private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PrefabInstance,LodIdentity> lodIdentities=new System.Runtime.CompilerServices.ConditionalWeakTable<PrefabInstance,LodIdentity>();
  private static DynamicPrefabDecorator owner;private static readonly Dictionary<string,PrefabInstance> entries=new Dictionary<string,PrefabInstance>();private static readonly Queue<string> fifo=new Queue<string>();public static int Count{get{return entries.Count;}}
  public static void Install(){IwePoiPackage.Received=Apply;if(RuntimeGuard.Enabled(GameCapability.PoiMenu))PatchMenu();}
  private static void PatchMenu(){var target=typeof(XUiC_PoiList).GetMethod("OnOpen");RuntimeGuard.RequirePatchTarget(target);new Harmony("iwe.pp6.dynamic-poi-list").Patch(target,prefix:new HarmonyMethod(typeof(NativePoiSync).GetMethod("ListOpening")));var teleport=typeof(XUiC_PoiTeleportMenu).GetMethod("EntryPressed");RuntimeGuard.RequirePatchTarget(teleport);new Harmony("iwe.pp6.poi-entrance").Patch(teleport,prefix:new HarmonyMethod(typeof(NativePoiSync).GetMethod("TeleportEntry")));}
  // The native menu/console remains responsible for access permissions. Retain
  // EntityPlayer.Teleport (and its native respawn/network path); only adapt the
  // position of replicated IWE entries, whose bounding box may be underground.
  public static bool TeleportEntry(XUiC_PoiTeleportMenu __instance,XUiC_PoiList.PoiListEntry __0){if(!InfiniteNativeWorldAdapter.DiagnosticScope||__0==null||__0.prefabInstance==null)return true;var instance=__0.prefabInstance;if(!entries.Values.Contains(instance))return true;var descriptor=VanillaPrefabCatalog.Entries.FirstOrDefault(p=>p.Name==instance.location.Name&&p.Rotation==instance.rotation);if(descriptor==null)return true;var player=__instance.xui.playerUI.entityPlayer;if(player==null)return false;int facing=(descriptor.Rotation+descriptor.North-2)&3;long x=instance.boundingBoxPosition.x+descriptor.Width/2,z=instance.boundingBoxPosition.z+descriptor.Depth/2;if(facing==0)z=instance.boundingBoxPosition.z-3;else if(facing==1)x=instance.boundingBoxPosition.x-3;else if(facing==2)z=(long)instance.boundingBoxPosition.z+descriptor.Depth+3;else x=(long)instance.boundingBoxPosition.x+descriptor.Width+3;var y=AdvancedWorldAdapter.Source.Column(x,z).Height+3;player.Teleport(new UnityEngine.Vector3(checked((int)x),y,checked((int)z)),45f);GameLog.Info("PP6_NATIVE_MENU_TELEPORT prefab="+descriptor.Name+" destination="+x+","+y+","+z+" nativeRespawn=true");return false;}
  public static void ListOpening(XUiC_PoiList __instance){if(!InfiniteNativeWorldAdapter.DiagnosticScope)return;__instance.openedBefore=false;__instance.MinTier=10;__instance.MaxTier=0;__instance.RebuildList(false);__instance.openedBefore=true;finderDirty=false;TeleporterVersion=ClientVersion;FinderRefreshes++;var menu=__instance.xui==null?null:__instance.xui.GetChildByType<XUiC_PoiTeleportMenu>();if(menu!=null&&menu.cbxFilterTier!=null)menu.cbxFilterTier.Max=__instance.MaxTier;}
  public static long ClientVersion,TeleporterVersion,ServerVersion;
  private static bool finderDirty;public static int FinderRefreshes;
  public static void Clear(){entries.Clear();fifo.Clear();owner=null;finderDirty=false;FinderRefreshes=0;ClientVersion=TeleporterVersion=ServerVersion=0;}
  public static void RefreshFinder(){if(!finderDirty)return;var world=GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();var ui=player==null?null:LocalPlayerUI.GetUIForPrimaryPlayer();if(ui==null||ui.xui==null||!ui.xui.IsReady)return;if(!ui.windowManager.IsWindowOpen(XUiC_PoiTeleportMenu.ID))return;try{var list=ui.xui.GetChildByType<XUiC_PoiList>();if(list!=null){ListOpening(list);var menu=ui.xui.GetChildByType<XUiC_PoiTeleportMenu>();if(menu!=null&&menu.cbxFilterTier!=null)menu.cbxFilterTier.Max=list.MaxTier;TeleporterVersion=ClientVersion;}}catch(Exception error){new GameLog().Error("PP4_FINDER_UI_REFRESH_FAILED",error);}}
  public static bool Apply(PoiMetadataFrame frame)
  {
   if(!InfiniteNativeWorldAdapter.DiagnosticScope)return false;var decorator=GameManager.Instance.GetDynamicPrefabDecorator();if(decorator==null)return false;if(!object.ReferenceEquals(owner,decorator)){Clear();owner=decorator;}if(frame.Revision>0&&frame.Revision<=ClientVersion)return true;ClientVersion=Math.Max(ClientVersion,frame.Revision);ServerVersion=frame.RegistryVersion;
   PrefabInstance previous;if(frame.Removed){if(entries.TryGetValue(frame.Id,out previous)){owner.RemoveWorldPrefab(previous);entries.Remove(frame.Id);finderDirty=true;}return true;}
   if(entries.TryGetValue(frame.Id,out previous)){if(previous.boundingBoxPosition!=new Vector3i(checked((int)frame.X),frame.Y,checked((int)frame.Z))||previous.rotation!=frame.Rotation||previous.prefab.DifficultyTier!=frame.Tier||previous.location.Name!=frame.Prefab||!previous.prefab.tags.Equals(PoiTagsForMetadata(frame.Tags))||!previous.prefab.questTags.Equals(QuestTagsForMetadata(frame.QuestTags))||previous.boundingBoxSize!=new Vector3i(frame.Width,frame.Height,frame.Depth)){owner.RemoveWorldPrefab(previous);entries.Remove(frame.Id);}}

   if(frame.X<NativeCoordinateWindow.MinimumNativeBlock||frame.Z<NativeCoordinateWindow.MinimumNativeBlock||(decimal)frame.X+frame.Width>NativeCoordinateWindow.NativeBlockLimit||(decimal)frame.Z+frame.Depth>NativeCoordinateWindow.NativeBlockLimit)throw new InvalidOperationException("POI frame needs an unavailable coordinate projection");
   var position=new Vector3i(checked((int)frame.X),frame.Y,checked((int)frame.Z));var list=new List<PrefabInstance>();owner.GetWorldPrefabs(list);
   // Native initial metadata may already contain this instance with a different
   // local ID. Reuse it rather than duplicating the finder/entry area.
   var matching=list.Where(p=>p.boundingBoxPosition==position&&p.location.Name==frame.Prefab).ToArray();PrefabInstance instance=matching.FirstOrDefault();foreach(var duplicate in matching.Skip(1))owner.RemoveWorldPrefab(duplicate);
   if(instance==null){var prefab=new Prefab(new Vector3i(frame.Width,frame.Height,frame.Depth));prefab.DifficultyTier=frame.Tier;prefab.Tags=PoiTagsForMetadata(frame.Tags);prefab.questTags=QuestTagsForMetadata(frame.QuestTags);prefab.location=PathAbstractions.PrefabsSearchPaths.GetLocation(frame.Prefab,null,null);instance=new PrefabInstance(owner.GetNextId(),prefab.location,position,frame.Rotation,prefab,0);owner.AddWorldPrefab(instance,false);}
   if(instance.prefab.DifficultyTier!=frame.Tier||instance.boundingBoxSize!=new Vector3i(frame.Width,frame.Height,frame.Depth)||instance.rotation!=frame.Rotation)throw new InvalidOperationException("Native/client public POI metadata mismatch");
   if(!entries.ContainsKey(frame.Id)){if(entries.Count==512){while(fifo.Count>0){string key=fifo.Dequeue();PrefabInstance old;if(entries.TryGetValue(key,out old)){owner.RemoveWorldPrefab(old);entries.Remove(key);break;}}}fifo.Enqueue(frame.Id);}entries[frame.Id]=instance;lodIdentities.GetOrCreateValue(instance).Id=frame.Id;if(fifo.Count>1024){fifo.Clear();foreach(string id in entries.Keys.OrderBy(k=>k,StringComparer.Ordinal))fifo.Enqueue(id);}owner.SortPrefabs();finderDirty=true;
   var center=new UnityEngine.Vector3(position.x+frame.Width*.5f,position.y+1,position.z+frame.Depth*.5f);if(GameManager.Instance.World.GetPOIAtPosition(center,null,null)!=instance)throw new InvalidOperationException("Client World.GetPOIAtPosition cannot see replicated POI");GameLog.Info("PP4_CLIENT_POI_REGISTERED id="+frame.Id+" prefab="+frame.Prefab+" tier="+frame.Tier+" worldQuery=true finderList=true difficultySource=nativePrefabTick");return true;
  }
  internal static KeyValuePair<string,PrefabInstance>[] LodInstances(){return entries.ToArray();}
  internal static string GlobalLodId(PrefabInstance instance){LodIdentity identity;return instance!=null&&lodIdentities.TryGetValue(instance,out identity)?identity.Id:null;}
  internal static bool OwnsPrefab(PrefabInstance instance){LodIdentity identity;return instance!=null&&lodIdentities.TryGetValue(instance,out identity);}
  public static string Describe(){var world=GameManager.Instance.World;var p=world==null?null:world.GetPrimaryPlayer();var poi=p==null?null:p.prefab;return "POI client metadata="+entries.Count+" serverVersion="+ServerVersion+" clientVersion="+ClientVersion+" teleporterVersion="+TeleporterVersion+" finderRefreshes="+FinderRefreshes+" packetsApplied="+IwePoiPackage.Applied+" pending="+IwePoiPackage.Pending+" lastAppliedUtc="+IwePoiPackage.LastAppliedUtc+" dropped="+IwePoiPackage.Dropped+" currentNativePOI="+(poi==null?"none":poi.location.Name+" tier="+poi.prefab.DifficultyTier+" tags="+poi.prefab.tags+" bounds="+poi.boundingBoxPosition+"/"+poi.boundingBoxSize+" rotation="+poi.rotation)+"; loot/sleeper/quest activation: Not instrumented";}
#endif
 }
}
