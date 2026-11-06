using System;
using System.Collections.Generic;
using System.Globalization;
using InfiniteWorld.Core;

namespace InfiniteWorld.Generation
{
 public enum DecorationLayer { Canopy, Ground }
 public sealed class PlannedDecoration
 {
  public readonly string Id, BlockName;
  public readonly long X,Z;
  public readonly int Y;
  public readonly AdvancedBiome Biome;
  public readonly DecorationLayer Layer;
  internal PlannedDecoration(string id,string block,long x,int y,long z,AdvancedBiome biome,DecorationLayer layer)
  {Id=id;BlockName=block;X=x;Y=y;Z=z;Biome=biome;Layer=layer;}
 }

 /// <summary>
 /// Pure, bounded-work anchor planning. No native placement or reload mutation.
 /// Symmetric priority thinning provides spacing across query/region boundaries.
 /// Callers own anchors in their half-open rectangle; native multiblock footprints
 /// must be resolved and reserved by the eventual native placement adapter.
 /// </summary>
 public sealed class IweDecorationPlanner
 {
  public const string Version="decoration-anchors-v1";
  private readonly AdvancedWorldGenerator source;
  private static readonly string[][] CanopyBlocks={
   new[]{"treeMountainPine12m","treeMountainPine19m"},
   new[]{"treeCactus01","treeCactus02"},
   new[]{"treeWinterPine13m","treeWinterPine19m"},
   new[]{"treeBurntMaple01","treeBurntMaple02"}};
  private static readonly string[][] GroundBlocks={
   new[]{"treeShortGrass","plantShrub","plantedGoldenrod3Harvest"},
   new[]{"treeBrownGrassDiagonal","plantShrubDead"},
   new[]{"treeSnowyGrassDiagonal","plantShrubSnow"},
   new[]{"treeBrownGrassDiagonal","plantShrubDead","rubblePileBricksSmall"}};
  public IweDecorationPlanner(AdvancedWorldGenerator source){this.source=source??throw new ArgumentNullException("source");}
  private struct Candidate {public long X,Z,CellX,CellZ;public ulong Priority;}
  private Candidate At(long cx,long cz,int size,int stream)
  {
   ulong h=AdvancedWorldGenerator.Hash(cx,cz,source.Terrain.Profile.Seed,stream);
   return new Candidate{X=checked(cx*size+(long)(h%(ulong)size)),Z=checked(cz*size+(long)((h>>16)%(ulong)size)),CellX=cx,CellZ=cz,Priority=h};
  }
  private static bool Before(Candidate a,Candidate b)
  {return a.Priority<b.Priority||a.Priority==b.Priority&&(a.CellX<b.CellX||a.CellX==b.CellX&&a.CellZ<b.CellZ);}
  private bool Survives(Candidate c,int size,int stream,int spacing)
  {
   for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){
    if(dx==0&&dz==0)continue;
    var other=At(checked(c.CellX+dx),checked(c.CellZ+dz),size,stream);
    decimal x=(decimal)c.X-other.X,z=(decimal)c.Z-other.Z;
    if(x*x+z*z<spacing*spacing&&Before(other,c))return false;
   }
   return true;
  }
  public PlannedDecoration[] Plan(long minX,long minZ,int width,int depth,DecorationLayer layer)
  {
   if(width<1||width>512||depth<1||depth>512)throw new ArgumentOutOfRangeException("query size");
   if(layer!=DecorationLayer.Canopy&&layer!=DecorationLayer.Ground)throw new ArgumentOutOfRangeException("layer");
   long maxX=checked(minX+width),maxZ=checked(minZ+depth);
   int size=layer==DecorationLayer.Canopy?24:4,spacing=layer==DecorationLayer.Canopy?12:2,stream=200+(int)layer;
   var result=new List<PlannedDecoration>();
   long endX=CoordinateConverter.FloorDivide(maxX-1,size),endZ=CoordinateConverter.FloorDivide(maxZ-1,size);
   for(long cz=CoordinateConverter.FloorDivide(minZ,size);cz<=endZ;cz++)for(long cx=CoordinateConverter.FloorDivide(minX,size);cx<=endX;cx++){
    var c=At(cx,cz,size,stream);
    if(c.X<minX||c.X>=maxX||c.Z<minZ||c.Z>=maxZ||!Survives(c,size,stream,spacing))continue;
    var column=source.Column(c.X,c.Z);
    if(column.Slope>(layer==DecorationLayer.Canopy?.65:1.0)||column.Surface==GroundMaterial.Stone||column.Surface==GroundMaterial.SandStone)continue;
    if(source.Infrastructure!=null&&source.Infrastructure.Sample(c.X,c.Z).Reserved)continue;
    if(source.RegionalRoads!=null&&source.RegionalRoads.Sample(c.X,c.Z).Weight>0)continue;
    if(source.Settlements!=null&&source.Settlements.Sample(c.X,c.Z).Reserved)continue;
    // Correlated vegetation patches and clearings, rather than per-block coin flips.
    var terrain=source.Terrain.Sample(c.X,c.Z);
    double patch=source.Terrain.Noise(c.X,c.Z,96,210);
    double density=column.Biome==AdvancedBiome.Desert?.32:column.Biome==AdvancedBiome.Wasteland?.24:.55+terrain.Humidity*.3;
    if(patch>density)continue;
    var palette=(layer==DecorationLayer.Canopy?CanopyBlocks:GroundBlocks)[(int)column.Biome];
    string id=Version+":"+source.Terrain.Profile.Seed.ToString(CultureInfo.InvariantCulture)+":"+(int)layer+":"+cx.ToString(CultureInfo.InvariantCulture)+":"+cz.ToString(CultureInfo.InvariantCulture);
    result.Add(new PlannedDecoration(id,palette[(int)((c.Priority>>32)%(ulong)palette.Length)],c.X,column.Height+1,c.Z,column.Biome,layer));
   }
   return result.ToArray();
  }
 }
}
