using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum QuestRejection{None,Disabled,NoBuilding,NoQuestTags,NoTier,NoSleepers,NoRoad,OutOfReach,NoRallyMarker,Metadata}
 public sealed class QuestTarget
 {
  public readonly SettlementLot Lot;public readonly VanillaPrefabDescriptor Prefab;public readonly long Distance;
  internal QuestTarget(SettlementLot lot,VanillaPrefabDescriptor prefab,long distance){Lot=lot;Prefab=prefab;Distance=distance;}
 }
 /// <summary>
 /// Which planned buildings may be offered to the quest engine of the game, and which of them lie around a trader. IWE neither creates nor
 /// tracks quests: kinds and tiers are the tags of the original prefab, and choice, reservation, progress and rewards stay with the game.
 /// </summary>
 public static class QuestTargets
 {
  public const int Radius=2600,PerTier=24;
  public static string[] Kinds(VanillaPrefabDescriptor p){return (p.QuestTags??"").Split(',').Select(t=>t.Trim()).Where(t=>t!="").ToArray();}
  /// <summary>Checks everything known without the game. The rally marker is a block and is checked when the original prefab is loaded.</summary>
  public static QuestRejection Check(SettlementLot lot,VanillaPrefabDescriptor p,bool reachable)
  {
   if(p==null)return QuestRejection.NoBuilding;var kinds=Kinds(p);if(kinds.Length==0)return QuestRejection.NoQuestTags;if(p.Tier<1)return QuestRejection.NoTier;
   // Every kind that is cleared needs its sleepers; the game would offer a goal that is reached at once or never.
   if(p.SleeperVolumes<1&&kinds.Any(k=>k=="clear"||k=="infested"))return QuestRejection.NoSleepers;if(!reachable)return QuestRejection.NoRoad;
   long x=lot.X-p.Width/2,z=lot.Z-p.Depth/2;return x<-TraderPlanner.Reach||z<-TraderPlanner.Reach||x+p.Width>TraderPlanner.Reach||z+p.Depth>TraderPlanner.Reach?QuestRejection.OutOfReach:QuestRejection.None;
  }
  /// <summary>Whether the game may find a place when it looks for traders and quest buildings. Never in worlds without planned traders.</summary>
  public static bool Announced(RegionalWorldSettings settings,string prefab,string questTags,int tier){var t=settings.Traders;return t!=null&&(t.Find(prefab,0)!=null||t.Quests&&tier>=1&&!string.IsNullOrWhiteSpace(questTags));}
  /// <summary>Suitable buildings around a trader, nearest first and at most PerTier of each tier. The same for every request order.</summary>
  public static QuestTarget[] Around(AdvancedWorldGenerator world,SettlementLot trader,int radius=Radius)
  {
   if(radius<1||radius>4096)throw new ArgumentOutOfRangeException("radius");var found=new Dictionary<string,QuestTarget>();long seed=world.Terrain.Profile.Seed;
   Action<SettlementLot,bool> add=(lot,reachable)=>
   {
    long distance=Math.Max(Math.Abs(lot.X-trader.X),Math.Abs(lot.Z-trader.Z));if(distance>radius||found.ContainsKey(lot.Id))return;var p=VanillaPrefabCatalog.Choose(lot,seed);if(Check(lot,p,reachable)==QuestRejection.None)found.Add(lot.Id,new QuestTarget(lot,p,distance));
   };
   long cx0=CoordinateConverter.FloorDivide(trader.X-radius,4096),cx1=CoordinateConverter.FloorDivide(trader.X+radius,4096),cz0=CoordinateConverter.FloorDivide(trader.Z-radius,4096),cz1=CoordinateConverter.FloorDivide(trader.Z+radius,4096);
   for(long cz=cz0;cz<=cz1;cz++)for(long cx=cx0;cx<=cx1;cx++)
   {
    var town=world.Settlements.Plan(cx,cz);if(town.Accepted)foreach(var lot in town.Lots)if(lot.Occupied)add(lot,true);
    long x0=Math.Max(cx*4096,trader.X-radius),z0=Math.Max(cz*4096,trader.Z-radius),x1=Math.Min(cx*4096+4095,trader.X+radius),z1=Math.Min(cz*4096+4095,trader.Z+radius);if(x0>x1||z0>z1)continue;
    foreach(var place in world.RuralPois.Touching(cx*4096+2048,cz*4096+2048,x0,z0,x1,z1))if(place.Lot.Selection==null||place.Lot.Selection.Index<0)add(place.Lot,place.HasAccess);
   }
   return found.Values.GroupBy(t=>t.Prefab.Tier).SelectMany(g=>g.OrderBy(t=>t.Distance).ThenBy(t=>t.Lot.Id,StringComparer.Ordinal).Take(PerTier)).OrderBy(t=>t.Distance).ThenBy(t=>t.Lot.Id,StringComparer.Ordinal).ToArray();
  }
 }
}
