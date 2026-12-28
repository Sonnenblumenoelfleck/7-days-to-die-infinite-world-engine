#if IWE_TERRAIN_SERVER
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Connects planned trader places with the trader areas of the game. Trader, dialogue, stock, prices, opening hours, protection and quests are
 /// entirely those of the game: they come from the original prefab and its area.
 /// </summary>
 internal static class NativeTraders
 {
  private sealed class Areas:ITraderAreas
  {
   private readonly Func<World> world;
   public Areas(Func<World> world){this.world=world;}
   private static Vector3i Center(TraderPlace p){return new Vector3i(p.X+p.Width/2,p.Y+p.Height/2,p.Z+p.Depth/2);}
   private DynamicPrefabDecorator Decorator(){var w=world();return w==null||w.ChunkCache==null||w.ChunkCache.ChunkProvider==null?null:w.ChunkCache.ChunkProvider.GetDynamicPrefabDecorator();}
   public bool Present(TraderPlace p){var w=world();return w!=null&&w.GetTraderAreaAt(Center(p))!=null;}
   // The areas are entered directly. World.SetupTraders would first remove every area together with the trader who owns it.
   public void Refresh(){}
   public bool Add(TraderPlace p)
   {
    // The same step with the same values as when the game reads a trader prefab from the prefab list of a world.
    var decorator=Decorator();PrefabInstance place;lock(buildings)buildings.TryGetValue(p.Id,out place);if(decorator==null||place==null||place.prefab==null||!place.prefab.bTraderArea)return false;
    decorator.AddTrader(new TraderArea(place.boundingBoxPosition,place.boundingBoxSize,place.prefab.TraderAreaProtect,place.prefab.TeleportVolumeList));return true;
   }
   public void Publish()
   {
    var w=world();if(w==null||w.TraderAreas==null)return;
    foreach(var client in ConnectionManager.Instance.Clients.list.ToArray())client.SendPackage(NetPackageManager.GetPackage<NetPackageWorldAreas>().Setup(new List<TraderArea>(w.TraderAreas)));
   }
  }
  private static readonly TraderActivation activation=new TraderActivation(new Areas(()=>GameManager.Instance.World),(id,attempt,e)=>ServerHealth.Current.Report(new FaultContext("trader-area","place:"+id,"retry-later",attempt),e));
  private static readonly VisitedPlaces visited=new VisitedPlaces();private static long nextVisit,questPlaces;
  // The building comes with the registration. The registry itself lists it a moment later, and the game thread may ask in between.
  private static readonly Dictionary<string,PrefabInstance> buildings=new Dictionary<string,PrefabInstance>();
  private static void Clear(){activation.Clear();visited.Clear();lock(buildings)buildings.Clear();}
  public static void Open(){Clear();nextVisit=0;questPlaces=0;ServerHealth.Current.Gauge("tradersWaiting",()=>activation.Waiting);ServerHealth.Current.Gauge("tradersActive",()=>activation.Active);ServerHealth.Current.Gauge("tradersFaulty",()=>activation.Faulty);}
  public static void Close(){Clear();}
  public static void Registered(string id,PrefabInstance p){lock(buildings)buildings[id]=p;activation.Registered(new TraderPlace(id,p.boundingBoxPosition.x,p.boundingBoxPosition.y,p.boundingBoxPosition.z,p.boundingBoxSize.x,p.boundingBoxSize.y,p.boundingBoxSize.z));}
  public static void Removed(string id){activation.Removed(id);lock(buildings)buildings.Remove(id);}
  /// <summary>Game thread, after the world has started.</summary>
  public static void Pump(long now)
  {
   var source=AdvancedWorldAdapter.Source;var world=GameManager.Instance.World;if(world==null||source==null||source.Settings.Traders==null)return;activation.Pump(now);
   // The game collects the quest buildings of a trader once and keeps the list. Here buildings are registered and released while the server runs, so the list is made again after a change.
   long version=CityPoiRegistry.Version;if(version!=questPlaces&&now>=nextVisit){questPlaces=version;var quests=QuestEventManager.Current;quests.TraderPrefabList.Clear();quests.tierPrefabList.Clear();}
   if(now<nextVisit)return;nextVisit=now+1000;if(!source.Settings.Traders.Quests)return;var players=world.Players.list.Select(p=>{var at=p.GetBlockPosition();return new KeyValuePair<long,long>(at.x,at.z);}).ToArray();
   var near=players.SelectMany(p=>CityPoiRegistry.Nearby(p.Key,p.Value,160)).Where(f=>CityPoiRegistry.IsQuestPlace(f.Id)).Select(f=>new VisitedPlaces.Area{Id=f.Id,X=f.X,Z=f.Z,Width=f.Width,Depth=f.Depth});
   foreach(var a in visited.Update(players,near))for(long cz=CoordinateConverter.FloorDivide(a.Z,16);cz<=CoordinateConverter.FloorDivide(a.Z+a.Depth-1,16);cz++)for(long cx=CoordinateConverter.FloorDivide(a.X,16);cx<=CoordinateConverter.FloorDivide(a.X+a.Width-1,16);cx++)StaticBlockLodService.Renew(new ChunkCoordinate(cx,cz));
  }
 }
}
#endif
