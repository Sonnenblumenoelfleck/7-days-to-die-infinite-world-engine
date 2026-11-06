using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 public static class NativePoiSync
 {
  internal static FastTags<TagGroup.Global> QuestTagsForMetadata(string text){return string.IsNullOrWhiteSpace(text)?FastTags<TagGroup.Global>.none:FastTags<TagGroup.Global>.Parse(text);}
  internal static FastTags<TagGroup.Poi> PoiTagsForMetadata(string text){return string.IsNullOrWhiteSpace(text)?FastTags<TagGroup.Poi>.none:FastTags<TagGroup.Poi>.Parse(text);}
#if IWE_TERRAIN_SERVER
  private sealed class Peer{public Guid Validation;public long Last;public readonly HashSet<string> Sent=new HashSet<string>();}
  private static readonly Dictionary<ClientInfo,Peer> peers=new Dictionary<ClientInfo,Peer>();
  public static void Install(){}
  public static void RefreshFinder(){}
  public static void Clear(){peers.Clear();}
  public static void Send(ClientInfo client,World world,long x,long z,long now)
  {
   if(!IweHelloPackage.IsValidated(client)||!AdvancedWorldAdapter.Enabled||!AdvancedWorldAdapter.Source.Features)return;Peer peer;if(!peers.TryGetValue(client,out peer)){if(peers.Count>=16){foreach(var old in peers.Keys.Where(c=>!ConnectionManager.Instance.Clients.list.Contains(c)).ToArray())peers.Remove(old);if(peers.Count>=16)return;}peer=new Peer();peers.Add(client,peer);}if(peer.Validation!=IweHelloPackage.ValidationEpoch(client)){peer.Validation=IweHelloPackage.ValidationEpoch(client);peer.Sent.Clear();peer.Last=0;}if(now-peer.Last<1000)return;peer.Last=now;if(peer.Sent.Count>=512)peer.Sent.Clear();int sent=0;
   foreach(var frame in CityPoiRegistry.Nearby(x,z)){if(peer.Sent.Contains(frame.Id))continue;client.SendPackage(NetPackageManager.GetPackage<IwePoiPackage>().Setup(frame));peer.Sent.Add(frame.Id);if(++sent==8)break;}
   if(sent>0)GameLog.Info("PP4_POI_SYNC_SENT count="+sent+" publicMetadataOnly=true validatedPeer=true");
  }
#else
  private static DynamicPrefabDecorator owner;private static readonly Dictionary<string,PrefabInstance> entries=new Dictionary<string,PrefabInstance>();private static readonly Queue<string> fifo=new Queue<string>();public static int Count{get{return entries.Count;}}
  public static void Install(){IwePoiPackage.Received=Apply;}
  private static bool finderDirty;public static int FinderRefreshes;
  public static void Clear(){entries.Clear();fifo.Clear();owner=null;finderDirty=false;FinderRefreshes=0;}
  public static void RefreshFinder(){if(!finderDirty)return;var world=GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();var ui=player==null?null:LocalPlayerUI.GetUIForPrimaryPlayer();if(ui==null||ui.xui==null||!ui.xui.IsReady)return;finderDirty=false;if(!ui.windowManager.IsWindowOpen(XUiC_PoiTeleportMenu.ID))return;try{var list=ui.xui.GetChildByType<XUiC_PoiList>();if(list!=null){list.RebuildList(false);FinderRefreshes++;}}catch(Exception error){new GameLog().Error("PP4_FINDER_UI_REFRESH_FAILED",error);}}
  public static bool Apply(PoiMetadataFrame frame)
  {
   if(!InfiniteNativeWorldAdapter.DiagnosticScope)return false;var decorator=GameManager.Instance.GetDynamicPrefabDecorator();if(decorator==null)return false;if(!object.ReferenceEquals(owner,decorator)){Clear();owner=decorator;}
   if(frame.X<NativeCoordinateWindow.MinimumNativeBlock||frame.Z<NativeCoordinateWindow.MinimumNativeBlock||(decimal)frame.X+frame.Width>NativeCoordinateWindow.NativeBlockLimit||(decimal)frame.Z+frame.Depth>NativeCoordinateWindow.NativeBlockLimit)throw new InvalidOperationException("POI frame needs an unavailable coordinate projection");
   var position=new Vector3i(checked((int)frame.X),frame.Y,checked((int)frame.Z));var list=new List<PrefabInstance>();owner.GetWorldPrefabs(list);
   // Native initial metadata may already contain this instance with a different
   // local ID. Reuse it rather than duplicating the finder/entry area.
   var matching=list.Where(p=>p.boundingBoxPosition==position&&p.location.Name==frame.Prefab).ToArray();PrefabInstance instance=matching.FirstOrDefault();foreach(var duplicate in matching.Skip(1))owner.RemoveWorldPrefab(duplicate);
   if(instance==null){var prefab=new Prefab(new Vector3i(frame.Width,frame.Height,frame.Depth));prefab.DifficultyTier=frame.Tier;prefab.Tags=PoiTagsForMetadata(frame.Tags);prefab.questTags=QuestTagsForMetadata(frame.QuestTags);prefab.location=PathAbstractions.PrefabsSearchPaths.GetLocation(frame.Prefab,null,null);instance=new PrefabInstance(owner.GetNextId(),prefab.location,position,frame.Rotation,prefab,0);owner.AddWorldPrefab(instance,false);}
   if(instance.prefab.DifficultyTier!=frame.Tier||instance.boundingBoxSize!=new Vector3i(frame.Width,frame.Height,frame.Depth)||instance.rotation!=frame.Rotation)throw new InvalidOperationException("Native/client public POI metadata mismatch");
   if(!entries.ContainsKey(frame.Id)){if(entries.Count==512){string key=fifo.Dequeue();owner.RemoveWorldPrefab(entries[key]);entries.Remove(key);}fifo.Enqueue(frame.Id);}entries[frame.Id]=instance;owner.SortPrefabs();finderDirty=true;
   var center=new UnityEngine.Vector3(position.x+frame.Width*.5f,position.y+1,position.z+frame.Depth*.5f);if(GameManager.Instance.World.GetPOIAtPosition(center,null,null)!=instance)throw new InvalidOperationException("Client World.GetPOIAtPosition cannot see replicated POI");GameLog.Info("PP4_CLIENT_POI_REGISTERED id="+frame.Id+" prefab="+frame.Prefab+" tier="+frame.Tier+" worldQuery=true finderList=true difficultySource=nativePrefabTick");return true;
  }
  public static string Describe(){var world=GameManager.Instance.World;var p=world==null?null:world.GetPrimaryPlayer();var poi=p==null?null:p.prefab;return "POI client metadata="+entries.Count+" finderRefreshes="+FinderRefreshes+" packetsApplied="+IwePoiPackage.Applied+" dropped="+IwePoiPackage.Dropped+" currentNativePOI="+(poi==null?"none":poi.location.Name+" tier="+poi.prefab.DifficultyTier+" tags="+poi.prefab.tags+" bounds="+poi.boundingBoxPosition+"/"+poi.boundingBoxSize+" rotation="+poi.rotation)+"; loot/sleeper/quest activation: Not instrumented";}
#endif
 }
}
