using System;
using System.Linq;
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
 public sealed partial class IweDecorationPlanner
 {
  public const string Version="decoration-anchors-v2";
  private readonly AdvancedWorldGenerator source;[ThreadStatic]private static DecorationCounts threadCounts;
  // Consume immediately after Plan on the calling thread; native workers may share a planner.
  public DecorationCounts LastCounts{get{return threadCounts??new DecorationCounts();}}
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
  private static readonly System.Collections.Generic.Dictionary<int,VegetationEntry[]> catalog=Enum.GetValues(typeof(AdvancedBiome)).Cast<AdvancedBiome>().SelectMany(b=>new[]{0,1}.Select(layer=>new{Key=(int)b*2+layer,Rows=VanillaVegetationCatalog.Entries.Where(v=>v.Biome==b&&(v.Category=="Tree")== (layer==0)).ToArray()})).ToDictionary(v=>v.Key,v=>v.Rows);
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
   long maxX=checked(minX+width),maxZ=checked(minZ+depth);if(source.Terrain.Natural!=null)return PlanNatural(minX,minZ,maxX,maxZ,layer);
   var counts=new DecorationCounts();threadCounts=counts;var options=source.Terrain.Profile.Options;
   int size=layer==DecorationLayer.Canopy?(options==null?24:12):(options==null?4:2),stream=200+(int)layer;
   var result=new List<PlannedDecoration>();
   long endX=CoordinateConverter.FloorDivide(maxX-1,size),endZ=CoordinateConverter.FloorDivide(maxZ-1,size);
   for(long cz=CoordinateConverter.FloorDivide(minZ,size);cz<=endZ;cz++)for(long cx=CoordinateConverter.FloorDivide(minX,size);cx<=endX;cx++){
    var c=At(cx,cz,size,stream);
    if(c.X<minX||c.X>=maxX||c.Z<minZ||c.Z>=maxZ)continue;Placement place;if(!Release(c,size,layer,true,counts,out place))continue;
    string id=Version+":"+source.Terrain.Profile.Seed.ToString(CultureInfo.InvariantCulture)+":"+(int)layer+":"+cx.ToString(CultureInfo.InvariantCulture)+":"+cz.ToString(CultureInfo.InvariantCulture);
    result.Add(new PlannedDecoration(id,place.Block,c.X,place.Height+1,c.Z,place.Biome,layer));
   }
   counts.Placed=result.Count;return result.ToArray();
  }
  /// <summary>
  /// Canopy trees of a square without identities. share keeps a nested 1/4^share
  /// of them by a position hash that is tested before any terrain is read.
  /// </summary>
  internal void Canopy(long minX,long minZ,int edge,int share,bool complete,System.Threading.CancellationToken token,Action<long,long,string> tree)
  {
   bool natural=source.Terrain.Natural!=null;int size=natural?CanopyCell:source.Terrain.Profile.Options==null?24:12,stream=natural?240:200;long maxX=checked(minX+edge),maxZ=checked(minZ+edge),seed=source.Terrain.Profile.Seed;ulong mask=share==0?0UL:(1UL<<(share*2))-1;var counts=new DecorationCounts();
   long endX=CoordinateConverter.FloorDivide(maxX-1,size),endZ=CoordinateConverter.FloorDivide(maxZ-1,size);
   for(long cz=CoordinateConverter.FloorDivide(minZ,size);cz<=endZ;cz++){token.ThrowIfCancellationRequested();for(long cx=CoordinateConverter.FloorDivide(minX,size);cx<=endX;cx++)
   {
    if(mask!=0&&(AdvancedWorldGenerator.Hash(cx,cz,seed,9100)&mask)!=0)continue;var c=At(cx,cz,size,stream);if(c.X<minX||c.X>=maxX||c.Z<minZ||c.Z>=maxZ)continue;Placement place;
    if(natural?Ecological(c,size,DecorationLayer.Canopy,complete,counts,out place):Release(c,size,DecorationLayer.Canopy,complete,counts,out place))tree(c.X,c.Z,place.Block);
   }}
  }
  private struct Placement{public string Block;public int Height;public AdvancedBiome Biome;}
  // One candidate of the release rules. Distant forests ask with the landscape
  // stage first and with the complete surface once roads and lots are planned.
  private bool Release(Candidate c,int size,DecorationLayer layer,bool complete,DecorationCounts counts,out Placement place)
  {
   place=new Placement();var options=source.Terrain.Profile.Options;int spacing=layer==DecorationLayer.Canopy?12:2,stream=200+(int)layer;long cx=c.CellX,cz=c.CellZ;
    counts.Candidates++;if(!Survives(c,size,stream,spacing)){counts.Spacing++;return false;}
    AdvancedBiome biome;int height;double slope;var surface=source.SurfaceAt(c.X,c.Z,complete,out biome,out height,out slope);
    if(slope>(layer==DecorationLayer.Canopy?.65:1.0)||(options==null||layer==DecorationLayer.Canopy)&&(surface==GroundMaterial.Stone||surface==GroundMaterial.SandStone)){counts.Slope++;return false;}
    if(source.Hydrology!=null&&source.Hydrology.Sample(c.X,c.Z).Wet){counts.Reserved++;return false;}
    if(complete&&source.RuralPois!=null&&source.RuralPois.Sample(c.X,c.Z).Reserved){counts.Reserved++;return false;}
    if(complete&&source.RegionalRoads!=null&&source.RegionalRoads.Sample(c.X,c.Z).Weight>0){counts.Reserved++;return false;}
    if(complete&&source.Settlements!=null&&source.Settlements.Sample(c.X,c.Z).Reserved){counts.Reserved++;return false;}
    // Correlated vegetation patches and clearings, rather than per-block coin flips.
    var terrain=source.Terrain.Sample(c.X,c.Z);
    double patch=source.Terrain.Noise(c.X,c.Z,96,210);
    double density=biome==AdvancedBiome.Desert?.32:biome==AdvancedBiome.Wasteland?.24:.55+terrain.Humidity*.3;
    VegetationEntry[] entries=null;double total=0,reference=0;if(options!=null){var all=catalog[(int)biome*2+(layer==DecorationLayer.Canopy?0:1)];reference=all.Sum(v=>v.Probability);entries=all.Where(v=>surface!=GroundMaterial.Stone&&surface!=GroundMaterial.SandStone||v.Category=="Rock").ToArray();total=entries.Sum(v=>v.Probability*options.Factor(v.Category=="Rock"?"decorationDensity":layer==DecorationLayer.Canopy?"treeDensity":"groundDensity"));if(total<=0){counts.Density++;return false;}}
    if(options!=null){double broad=source.Terrain.Noise(c.X,c.Z,512,212),local=source.Terrain.Noise(c.X,c.Z,32,213);double clear=Math.Max(0,broad-.55)*options.Factor("clearings");density=Math.Max(0,Math.Min(1,(density-clear)*options.Factor("vegetationDensity")*(total/Math.Max(.000001,reference))));patch=patch*(1-options.Factor("clustering")*.25)+local*options.Factor("clustering")*.25;}
    if(options!=null){density=Math.Max(0,Math.Min(1,density*(1.5-patch)));patch=(AdvancedWorldGenerator.Hash(cx,cz,source.Terrain.Profile.Seed,stream+900)>>11)*(1.0/9007199254740992.0);}
    if(density<=0||patch>density){counts.Density++;return false;}
    string selected;if(options==null){var palette=(layer==DecorationLayer.Canopy?CanopyBlocks:GroundBlocks)[(int)biome];selected=palette[(int)((c.Priority>>32)%(ulong)palette.Length)];}else{
     double choose=((c.Priority>>11)*(1.0/9007199254740992.0))*total;selected=entries[entries.Length-1].BlockName;foreach(var entry in entries){choose-=entry.Probability*(options.Factor(entry.Category=="Rock"?"decorationDensity":layer==DecorationLayer.Canopy?"treeDensity":"groundDensity"));if(choose<0){selected=entry.BlockName;break;}}
    }
    place.Block=selected;place.Height=height;place.Biome=biome;return true;
  }
 }
}
