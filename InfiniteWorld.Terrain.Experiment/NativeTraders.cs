#if IWE_TERRAIN_SERVER
using System;using System.Collections.Generic;using System.Linq;using System.Reflection;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Connects planned trader places with the trader areas of the game. Trader, dialogue, stock, prices, opening hours, protection and quests are
 /// entirely those of the game: they come from the original prefab and its area.
 /// Members that the reviewed references do not prove are looked up by name and used only if their form is exactly the expected one.
 /// </summary>
 internal static class NativeTraders
 {
  private sealed class Areas:ITraderAreas
  {
   private readonly Func<World> world;private MethodInfo set,setup;private ConstructorInfo create;private bool resolved;
   public Areas(Func<World> world){this.world=world;}
   private static Vector3i Center(TraderPlace p){return new Vector3i(p.X+p.Width/2,p.Y+p.Height/2,p.Z+p.Depth/2);}
   public bool Present(TraderPlace p){var w=world();return w!=null&&w.GetTraderAreaAt(Center(p))!=null;}
   public void Refresh(){var w=world();if(w!=null)w.SetupTraders();}
   private void Resolve()
   {
    if(resolved)return;resolved=true;var v=typeof(Vector3i);
    set=typeof(World).GetMethod("SetWorldAreas",BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static,null,new[]{typeof(List<TraderArea>)},null);
    create=typeof(TraderArea).GetConstructors().FirstOrDefault(c=>{var a=c.GetParameters();return a.Length==4&&a[0].ParameterType==v&&a[1].ParameterType==v&&a[2].ParameterType==v&&Volumes(a[3].ParameterType)!=null;});
    setup=typeof(NetPackageWorldAreas).GetMethods().FirstOrDefault(m=>m.Name=="Setup"&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType.IsAssignableFrom(typeof(List<TraderArea>)));
    GameLog.Info("IWE_TRADER_BINDING setAreas="+(set!=null)+" createArea="+(create!=null)+" clientAreas="+(setup!=null));
   }
   private static FieldInfo Field(string name,Type type){var f=typeof(Prefab).GetField(name);return f!=null&&(type==null||type.IsAssignableFrom(f.FieldType))?f:null;}
   private static FieldInfo Volumes(Type type){return Field("TeleportVolumes",type);}
   public bool Add(TraderPlace p)
   {
    Resolve();var w=world();var protect=Field("TraderAreaProtect",typeof(Vector3i));if(w==null||set==null||create==null||protect==null)return false;var place=CityPoiRegistry.Find(p.Id);if(place==null)return false;
    var volumes=Volumes(create.GetParameters()[3].ParameterType).GetValue(place.prefab);if(volumes==null)return false;
    var area=(TraderArea)create.Invoke(new[]{(object)place.boundingBoxPosition,place.boundingBoxSize,protect.GetValue(place.prefab),volumes});
    // A new list: readers of the old one are not disturbed.
    var all=w.TraderAreas==null?new List<TraderArea>():new List<TraderArea>(w.TraderAreas);all.Add(area);set.Invoke(set.IsStatic?null:w,new object[]{all});return true;
   }
   public void Publish()
   {
    Resolve();var w=world();if(w==null||w.TraderAreas==null)return;var clients=ConnectionManager.Instance.Clients.list.ToArray();if(clients.Length==0)return;if(setup==null)throw new MissingMethodException("NetPackageWorldAreas","Setup");
    foreach(var client in clients){var package=setup.Invoke(NetPackageManager.GetPackage<NetPackageWorldAreas>(),new object[]{new List<TraderArea>(w.TraderAreas)})as NetPackage;if(package==null)throw new InvalidOperationException("NetPackageWorldAreas.Setup returned nothing");client.SendPackage(package);}
   }
  }
  private static readonly TraderActivation activation=new TraderActivation(new Areas(()=>GameManager.Instance.World),(id,attempt,e)=>ServerHealth.Current.Report(new FaultContext("trader-area","place:"+id,"retry-later",attempt),e));
  private static readonly VisitedPlaces visited=new VisitedPlaces();private static long nextVisit;
  public static void Open(){activation.Clear();visited.Clear();nextVisit=0;ServerHealth.Current.Gauge("tradersWaiting",()=>activation.Waiting);ServerHealth.Current.Gauge("tradersActive",()=>activation.Active);ServerHealth.Current.Gauge("tradersFaulty",()=>activation.Faulty);}
  public static void Close(){activation.Clear();visited.Clear();}
  public static void Registered(string id,PrefabInstance p){activation.Registered(new TraderPlace(id,p.boundingBoxPosition.x,p.boundingBoxPosition.y,p.boundingBoxPosition.z,p.boundingBoxSize.x,p.boundingBoxSize.y,p.boundingBoxSize.z));}
  public static void Removed(string id){activation.Removed(id);}
  /// <summary>Game thread, after the world has started.</summary>
  public static void Pump(long now)
  {
   var source=AdvancedWorldAdapter.Source;var world=GameManager.Instance.World;if(world==null||source==null||source.Settings.Traders==null)return;activation.Pump(now);
   if(!source.Settings.Traders.Quests||now<nextVisit)return;nextVisit=now+1000;var players=world.Players.list.Select(p=>{var at=p.GetBlockPosition();return new KeyValuePair<long,long>(at.x,at.z);}).ToArray();
   var near=players.SelectMany(p=>CityPoiRegistry.Nearby(p.Key,p.Value,160)).Where(f=>CityPoiRegistry.IsQuestPlace(f.Id)).Select(f=>new VisitedPlaces.Area{Id=f.Id,X=f.X,Z=f.Z,Width=f.Width,Depth=f.Depth});
   foreach(var a in visited.Update(players,near))for(long cz=CoordinateConverter.FloorDivide(a.Z,16);cz<=CoordinateConverter.FloorDivide(a.Z+a.Depth-1,16);cz++)for(long cx=CoordinateConverter.FloorDivide(a.X,16);cx<=CoordinateConverter.FloorDivide(a.X+a.Width-1,16);cx++)StaticBlockLodService.Renew(new ChunkCoordinate(cx,cz));
  }
 }
}
#endif
