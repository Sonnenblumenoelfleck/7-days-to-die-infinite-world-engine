using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum SettlementCharacter:byte{General,Farming,Suburb,Industrial,Mountain,Desert,Riverside,Outpost}
 /// <summary>Highway: between larger towns. Country: the usual narrow paved road. Track: dirt, into wild country.</summary>
 public enum RoadClass:byte{Highway,Country,Track}
 public struct LandmarkSite{public NaturalTerrain.LandmarkKind Kind;public long X,Z;public string Id{get{return "landmark-v1:"+Kind+":"+X+":"+Z;}}}
 /// <summary>
 /// Character of regions, version 1. It belongs to the world option regionCharacter of natural-v1. Without this option nothing here is used, and
 /// the option is written into a profile only if it is on. Existing worlds therefore keep identity and landscape.
 /// Every answer depends on seed and cell only, never on the order in which regions are visited.
 /// </summary>
 public static class RegionalCharacter
 {
  public const string Version="region-character-v1",Option="regionCharacter";
  public static bool Enabled(CoherentTerrainProvider terrain){return terrain.Natural!=null&&terrain.Profile.Options!=null&&terrain.Profile.Options[Option]==1;}
  /// <summary>Connected areas of about 12 km that stay nearly empty. Never around the start.</summary>
  public static bool Wild(long seed,long cx,long cz)
  {
   if(Math.Abs((decimal)cx)<=1&&Math.Abs((decimal)cz)<=1)return false;return AdvancedWorldGenerator.Hash(CoordinateConverter.FloorDivide(cx,3),CoordinateConverter.FloorDivide(cz,3),seed,2101)%100<16;
  }
  /// <summary>Uses the first draw of the neighbours only, not their final kind. So no region has to wait for another.</summary>
  internal static SettlementCharacter Of(CoherentTerrainProvider terrain,HydrologyPlanner water,long cx,long cz,ulong hash,Func<long,long,SettlementKind> drawn,out SettlementKind kind)
  {
   long seed=terrain.Profile.Seed;var own=kind=drawn(cx,cz);if(Wild(seed,cx,cz)){kind=SettlementKind.Hamlet;return SettlementCharacter.Outpost;}
   double low=255,high=0,mean=0;int desert=0;for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++){long px=checked(cx*4096+2048+x*640),pz=checked(cz*4096+2048+z*640);double h=terrain.Height(px,pz);low=Math.Min(low,h);high=Math.Max(high,h);mean+=h/25;if(AdvancedWorldGenerator.SampleBiome(terrain,px,pz)==AdvancedBiome.Desert)desert++;}
   int pick=(int)((hash>>50)%100);
   if(high-low>105||mean>128){if(kind>SettlementKind.SmallTown)kind=SettlementKind.SmallTown;return SettlementCharacter.Mountain;}
   if(desert>=13){if(kind>SettlementKind.MediumTown)kind=SettlementKind.MediumTown;return SettlementCharacter.Desert;}
   if(own<SettlementKind.MediumTown)foreach(var d in new[]{new{X=1,Z=0},new{X=-1,Z=0},new{X=0,Z=1},new{X=0,Z=-1}})if(!Wild(seed,cx+d.X,cz+d.Z)&&drawn(cx+d.X,cz+d.Z)==SettlementKind.LargeCity){kind=SettlementKind.SmallTown;return SettlementCharacter.Suburb;}
   if(own>=SettlementKind.SmallTown&&own<=SettlementKind.MediumTown&&pick<22)return SettlementCharacter.Industrial;
   if(own<=SettlementKind.SmallTown&&high-low<80&&pick>=45){if(kind>SettlementKind.Village)kind=SettlementKind.Village;return SettlementCharacter.Farming;}
   if(water!=null){var c=water.Plan(cx,cz);if(!c.IsDry&&c.Reaches.Count>0)return SettlementCharacter.Riverside;}
   return SettlementCharacter.General;
  }
  /// <summary>Extent across the main street. Towns in valleys and at rivers are long and narrow.</summary>
  public static double Breadth(SettlementCharacter c){return c==SettlementCharacter.Mountain?.56:c==SettlementCharacter.Riverside?.66:c==SettlementCharacter.Farming?.62:c==SettlementCharacter.Desert?.80:.92;}
  /// <summary>Share of building ground in use, compared with an ordinary town.</summary>
  public static double Built(SettlementCharacter c){return c==SettlementCharacter.Desert?.74:c==SettlementCharacter.Mountain?.84:c==SettlementCharacter.Farming?.80:c==SettlementCharacter.Outpost?.65:c==SettlementCharacter.Suburb?1.04:1;}
  /// <summary>Share of dirt among the side streets.</summary>
  public static double Dirt(SettlementCharacter c){return c==SettlementCharacter.Farming||c==SettlementCharacter.Outpost?.85:c==SettlementCharacter.Desert||c==SettlementCharacter.Mountain?.5:0;}
  /// <summary>District for a block. radius: 0 centre, 1 edge. along: position along the main street towards the industrial end, -1 to 1.</summary>
  public static SettlementZone Zone(SettlementCharacter c,SettlementKind kind,SettlementZone usual,double radius,double along,bool main,bool industrySide)
  {
   switch(c)
   {
    case SettlementCharacter.Suburb:return main&&radius<.34?SettlementZone.Commercial:radius<.45?SettlementZone.MediumDensityResidential:radius<.95?SettlementZone.LowDensityResidential:SettlementZone.Outskirts;
    case SettlementCharacter.Industrial:return industrySide&&along>-.35?SettlementZone.Industrial:usual==SettlementZone.Outskirts&&along>0?SettlementZone.Industrial:usual;
    case SettlementCharacter.Farming:return radius<.34?SettlementZone.MixedUse:!industrySide&&radius<.52?SettlementZone.Residential:SettlementZone.Outskirts;
    case SettlementCharacter.Outpost:return radius<.4?SettlementZone.MixedUse:SettlementZone.Outskirts;
    case SettlementCharacter.Mountain:return usual==SettlementZone.Industrial&&along<.7?SettlementZone.Outskirts:usual;
    default:return usual;
   }
  }
  public static RoadClass Road(SettlementPlan a,SettlementPlan b,long seed)
  {
   bool wild=a.Character==SettlementCharacter.Outpost&&b.Character==SettlementCharacter.Outpost||!a.Accepted&&!b.Accepted&&(Wild(seed,a.CellX,a.CellZ)||Wild(seed,b.CellX,b.CellZ));if(wild)return RoadClass.Track;
   return a.Accepted&&b.Accepted&&Math.Max((int)a.Kind,(int)b.Kind)>=(int)SettlementKind.MediumTown&&Math.Min((int)a.Kind,(int)b.Kind)>=(int)SettlementKind.SmallTown?RoadClass.Highway:RoadClass.Country;
  }
  /// <summary>Blocks from the middle of the road to its edge.</summary>
  public static int HalfWidth(RoadClass c){return c==RoadClass.Highway?6:c==RoadClass.Country?4:3;}
  /// <summary>Landmarks of natural-v1 whose centre lies in the area.</summary>
  public static List<LandmarkSite> Landmarks(CoherentTerrainProvider terrain,long minX,long minZ,long maxX,long maxZ)
  {
   var result=new List<LandmarkSite>();if(terrain.Natural==null)return result;const int cell=NaturalTerrain.LandmarkCell;if((decimal)maxX-minX>65536||(decimal)maxZ-minZ>65536)throw new ArgumentOutOfRangeException("maxX");
   for(long gz=CoordinateConverter.FloorDivide(minZ,cell);gz<=CoordinateConverter.FloorDivide(maxZ,cell);gz++)for(long gx=CoordinateConverter.FloorDivide(minX,cell);gx<=CoordinateConverter.FloorDivide(maxX,cell);gx++)
   {long x,z;var kind=terrain.Natural.LandmarkAt(checked(gx*cell+cell/2),checked(gz*cell+cell/2),out x,out z);if(kind!=NaturalTerrain.LandmarkKind.None&&x>=minX&&x<=maxX&&z>=minZ&&z<=maxZ)result.Add(new LandmarkSite{Kind=kind,X=x,Z=z});}
   return result;
  }
 }
}
