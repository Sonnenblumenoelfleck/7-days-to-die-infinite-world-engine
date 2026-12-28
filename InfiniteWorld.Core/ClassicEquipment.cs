using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>Places of the classic system. Hats and helmets share one place, as in the reference; armour and clothing have places of their own and are worn together.</summary>
 public enum ClassicSlot{Head,Eyes,Shirt,Overcoat,Chest,Hands,Legs,Feet}
 public enum ClassicWeight{None,Light,Heavy}
 public struct ClassicStats
 {
  /// <summary>Armour, critical resistance, noise and stamina in percent; mobility negative when slower; cold and heat in degrees; waterproof 0 to 1.</summary>
  public double Armor,Critical,Mobility,Stamina,Noise,Cold,Heat,Waterproof;public int Durability;
 }
 public sealed class ClassicItem
 {
  /// <summary>Name given by IWE. The names and numbers of the old game are not known here and not imitated.</summary>
  public readonly string Id;public readonly ClassicSlot Slot;public readonly ClassicWeight Weight;public readonly string Set,ScrapsTo,RepairedWith;internal readonly ClassicStats Low,High;public readonly IReadOnlyList<KeyValuePair<string,int[]>> Recipe;
  internal ClassicItem(string id,ClassicSlot slot,ClassicWeight weight,string set,ClassicStats low,ClassicStats high,string scraps,string repair,params KeyValuePair<string,int[]>[] recipe){Id=id;Slot=slot;Weight=weight;Set=set;Low=low;High=high;ScrapsTo=scraps;RepairedWith=repair;Recipe=recipe;}
  /// <summary>The source names the lowest and the highest quality only. The four between are placed evenly: a decision of IWE, not history.</summary>
  public ClassicStats At(int quality)
  {
   if(quality<1||quality>6)throw new ArgumentOutOfRangeException(nameof(quality));double t=(quality-1)/5d;Func<double,double,double> mix=(a,b)=>a+(b-a)*t;
   return new ClassicStats{Armor=mix(Low.Armor,High.Armor),Critical=mix(Low.Critical,High.Critical),Mobility=mix(Low.Mobility,High.Mobility),Stamina=mix(Low.Stamina,High.Stamina),Noise=mix(Low.Noise,High.Noise),Cold=mix(Low.Cold,High.Cold),Heat=mix(Low.Heat,High.Heat),Waterproof=mix(Low.Waterproof,High.Waterproof),Durability=(int)Math.Round(mix(Low.Durability,High.Durability))};
  }
  public int Needs(string material,int quality){if(quality<1||quality>6)throw new ArgumentOutOfRangeException(nameof(quality));foreach(var r in Recipe)if(r.Key==material)return r.Value[Math.Min(quality,r.Value.Length)-1];return 0;}
 }
 /// <summary>
 /// classic-equipment-v1: what the classic pieces are worth, taken from the public pages about items removed in version 1.0 (see M8_PP23_EQUIPMENT.md).
 /// Rules and numbers only. No item, place or window in the game is made from them yet; that needs the equipment classes of the installed game.
 /// </summary>
 public static class ClassicCatalogue
 {
  private static KeyValuePair<string,int[]> R(string material,params int[] count){return new KeyValuePair<string,int[]>(material,count);}
  private static ClassicStats A(double armor,double critical,double mobility,double stamina,double noise,int durability){return new ClassicStats{Armor=armor,Critical=critical,Mobility=mobility,Stamina=stamina,Noise=noise,Durability=durability};}
  private static ClassicStats C(double cold,double heat,double waterproof){return new ClassicStats{Cold=cold,Heat=heat,Waterproof=waterproof};}
  public static readonly IReadOnlyDictionary<string,ClassicItem> Items=Build();
  private static Dictionary<string,ClassicItem> Build()
  {
   var all=new Dictionary<string,ClassicItem>(StringComparer.Ordinal);var pieces=new[]{new{n="Helmet",s=ClassicSlot.Head},new{n="Chest",s=ClassicSlot.Chest},new{n="Gloves",s=ClassicSlot.Hands},new{n="Legs",s=ClassicSlot.Legs},new{n="Boots",s=ClassicSlot.Feet}};
   Action<string,ClassicWeight,ClassicStats,ClassicStats,string,string,Func<string,KeyValuePair<string,int[]>[]>> set=(name,weight,low,high,scrap,repair,recipe)=>{foreach(var p in pieces)all.Add("iweClassic"+name+p.n,new ClassicItem("iweClassic"+name+p.n,p.s,weight,name,low,high,scrap,repair,recipe(p.n)));};
   set("Padded",ClassicWeight.Light,A(5.1,4.1,0,0,0,75),A(7.3,4.1,0,0,0,150),"clothFragment","clothFragment",p=>new[]{R("clothFragment",50),R("ductTape",1)});
   set("Leather",ClassicWeight.Light,A(5.3,4.3,-4,-5.6,10,110),A(10.2,5.3,-4,-5.6,10,225),"leather","repairKit",p=>new[]{R("leather",5,7,10,12,15,17),R("ductTape",1,1,2,2,3,3),R("sewingKit",p=="Legs"?2:1)});
   set("Military",ClassicWeight.Light,A(6.2,5,-4,-5.6,10,200),A(12.2,6.1,-4,-5.6,10,400),"militaryArmorParts","repairKit",p=>new[]{R("militaryArmorParts",1,2,3,4,5,6),R("militaryFiber",1,2,3,4,5,6),R("scrapPolymers",2,4,6,8,10,12),R("ductTape",1,2,3,4,5,6),R("sewingKit",2)});
   set("Scrap",ClassicWeight.Heavy,A(7.5,5.4,-6,-9,20,175),A(10.7,5.4,-6,-9,20,350),"iron","repairKit",p=>new[]{R("iron",50,75,100,125,150,175),R("leather",2,3,4,5,6,7),R("ductTape",1,1,2,2,3,3)});
   set("Iron",ClassicWeight.Heavy,A(7.3,5.5,-6,-9,20,200),A(14,6.8,-6,-9,20,400),"iron","repairKit",p=>new[]{R("forgedIron",15,22,30,37,45,52),R("leather",5,7,10,12,15,17),R("ductTape",1,1,2,2,3,3),R("sewingKit",1)});
   set("Steel",ClassicWeight.Heavy,A(8.2,6.1,-6,-9,20,250),A(16,7.6,-6,-9,20,500),"steelArmorParts","repairKit",p=>new[]{R("steelArmorParts",1,2,3,4,5,6),R("forgedSteel",10,20,30,40,50,60),R("leather",2,4,6,8,10,12),R("ductTape",2,4,6,8,10,12),R("sewingKit",2)});
   Action<string,ClassicSlot,ClassicStats,ClassicStats> wear=(name,slot,low,high)=>all.Add("iweClassic"+name,new ClassicItem("iweClassic"+name,slot,ClassicWeight.None,null,low,high,null,null));
   wear("PufferCoat",ClassicSlot.Overcoat,C(21.5,1.5,.45),C(26.5,2.5,.45));wear("LeatherDuster",ClassicSlot.Overcoat,C(13.5,17.5,.55),C(17.5,22.5,.55));wear("CowboyHat",ClassicSlot.Head,C(2.8,10.5,.15),C(5.2,14.3,.15));wear("FootballHelmet",ClassicSlot.Head,C(0,0,.15),C(0,0,.15));wear("SkiGoggles",ClassicSlot.Eyes,C(0,0,0),C(0,0,0));wear("AviatorGoggles",ClassicSlot.Eyes,C(0,0,0),C(0,0,0));wear("PlantFiberShirt",ClassicSlot.Shirt,C(2,1.5,0),C(2,2.5,0));return all;
  }
 }
 public struct ClassicPiece
 {
  public readonly string Id;public readonly int Quality,Damage;public ClassicPiece(string id,int quality,int damage){Id=id;Quality=quality;Damage=damage;}
  public ClassicItem Item{get{ClassicItem i;return Id!=null&&ClassicCatalogue.Items.TryGetValue(Id,out i)?i:null;}}
  public bool Valid{get{var i=Item;return i!=null&&Quality>=1&&Quality<=6&&Damage>=0&&(i.Low.Durability==0?Damage==0:Damage<=i.At(Quality).Durability);}}
 }
 /// <summary>What one character wears. A piece is always in exactly one place: here, or returned to the caller.</summary>
 public sealed class ClassicLoadout
 {
  private readonly Dictionary<ClassicSlot,ClassicPiece> worn=new Dictionary<ClassicSlot,ClassicPiece>();
  public ClassicPiece? this[ClassicSlot slot]{get{ClassicPiece p;return worn.TryGetValue(slot,out p)?p:(ClassicPiece?)null;}}
  /// <summary>False changes nothing. A piece that was worn before is given back; without room for it the exchange does not happen.</summary>
  public bool Wear(ClassicSlot slot,ClassicPiece piece,bool roomForOld,out ClassicPiece? old,out string problem)
  {
   old=null;problem=!piece.Valid?"unknown-or-damaged":piece.Item.Slot!=slot?"wrong-slot":worn.ContainsKey(slot)&&!roomForOld?"no-room":null;if(problem!=null)return false;old=this[slot];worn[slot]=piece;return true;
  }
  public bool TakeOff(ClassicSlot slot,bool room,out ClassicPiece? piece){piece=room?this[slot]:null;return piece.HasValue&&worn.Remove(slot);}
  /// <summary>Sum of all pieces. A worn-out piece protects no more but keeps its weight and its noise.</summary>
  public ClassicStats Total()
  {
   var sum=new ClassicStats();foreach(var p in worn.Values){var s=p.Item.At(p.Quality);bool broken=s.Durability>0&&p.Damage>=s.Durability;if(!broken){sum.Armor+=s.Armor;sum.Critical+=s.Critical;}sum.Mobility+=s.Mobility;sum.Stamina+=s.Stamina;sum.Noise+=s.Noise;sum.Cold+=s.Cold;sum.Heat+=s.Heat;sum.Waterproof=Math.Min(1,sum.Waterproof+s.Waterproof);}return sum;
  }
 }
}
