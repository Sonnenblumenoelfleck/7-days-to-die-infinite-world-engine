using System;
using System.Collections.Generic;
using System.Globalization;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Ecological placement for natural-v1. It decides where the verified Vanilla
 // models of each biome grow; the catalog itself and native placement rules are
 // unchanged. Planning is generation-only: saved chunks and felled trees are
 // never revisited.
 public sealed partial class IweDecorationPlanner
 {
  public const string NaturalVersion="natural-ecology-v1";
  private const int CanopyCell=10,CanopySpacing=7;
  public struct Habitat{public double Canopy,Ground,Quality,Warmth,Moisture,Alpine;}
  private sealed class Traits{public double Stature;public bool Broadleaf,Dead,Rock,Grass;}
  private static readonly Dictionary<string,Traits> traits=Describe();
  private static Dictionary<string,Traits> Describe()
  {
   var result=new Dictionary<string,Traits>(StringComparer.Ordinal);foreach(var v in VanillaVegetationCatalog.Entries){if(result.ContainsKey(v.BlockName))continue;string n=v.BlockName;var t=new Traits{Rock=v.Category=="Rock",Grass=v.Category=="Grass",Broadleaf=n.Contains("Oak")||n.Contains("Maple")||n.Contains("Azalea"),Dead=n.Contains("Dead")||n.Contains("Dry")||n.Contains("Stump"),Stature=n.Contains("Lrg")?.75:n.Contains("Sml")?.25:.5};
    if(n.EndsWith("m",StringComparison.Ordinal)){int i=n.Length-1;while(i>0&&char.IsDigit(n[i-1]))i--;int metres;if(int.TryParse(n.Substring(i,n.Length-1-i),NumberStyles.None,CultureInfo.InvariantCulture,out metres))t.Stature=Math.Min(1,metres/48.0);}result.Add(n,t);}return result;
  }
  private static double Between(double low,double high,double v){return NaturalTerrain.Smooth(low,high,v);}
  /// <summary>Potential plant cover before spacing, roads, water and lots. shore is the distance to open water, or a large value.</summary>
  public Habitat Describe(long x,long z,NaturalPoint p,AdvancedBiome biome,double shore)
  {
   var noise=source.Terrain.Natural;var options=source.Terrain.Profile.Options;double group=options.Factor("clustering"),clear=options.Factor("clearings"),bank=shore<0?0:Math.Max(0,1-shore/70)*options.Factor("riparianVegetation");
   double moisture=Math.Max(0,Math.Min(1,p.Humidity+.22*p.Wetness+.25*bank));
   // Stands of several hundred metres, thickets inside them, and open glades.
   double stand=noise.Noise(x,z,560,2050)*.62+noise.Noise(x,z,170,2051)*.40+noise.Noise(x,z,52,2052)*.22,glade=Between(.18,.46,noise.Noise(x,z,340,2053)+noise.Noise(x,z,90,2054)*.30)*Math.Min(1,clear);
   double cover=Between(-.42,.40,stand*group+(moisture-.55)*1.7+(1-group)*.1);
   // The tree line is a temperature limit and therefore varies with region,
   // exposure and local noise instead of following one contour.
   double limit=.085-(options.Factor("treeLine")-1)*.30+noise.Noise(x,z,230,2055)*.030,alpine=1-Between(limit,limit+.115,p.Temperature-Math.Max(-.04,Math.Min(.04,p.SlopeZ*-.05)));
   double hold=1-Between(.42,.78,p.Slope),exposed=1-.35*p.Relief*(1-p.Wetness);
   double share=biome==AdvancedBiome.Forest?.86:biome==AdvancedBiome.Snow?.62:biome==AdvancedBiome.Burnt?.40:biome==AdvancedBiome.Wasteland?.13:.045;
   double tree=share*cover*(1-glade*.93)*(1-alpine)*hold*exposed;if(biome==AdvancedBiome.Desert)tree+=.30*bank*hold;else tree+=.22*bank*share*(1-alpine)*hold;
   double herb=biome==AdvancedBiome.Forest?.80:biome==AdvancedBiome.Snow?.42:biome==AdvancedBiome.Burnt?.30:biome==AdvancedBiome.Wasteland?.20:.13,tuft=Between(-.35,.35,noise.Noise(x,z,64,2056)+noise.Noise(x,z,17,2057)*.5+(moisture-.5));
   double ground=herb*(.30+.70*tuft)*(1-.40*Math.Min(1,tree*1.2))*(1-.80*alpine)*(1-Between(.55,1.0,p.Slope))*(1+.45*bank);
   return new Habitat{Canopy=Math.Max(0,Math.Min(1,tree)),Ground=Math.Max(0,Math.Min(1,ground)),Quality=Math.Max(0,Math.Min(1,cover*.55+moisture*.45))*(1-.8*alpine)*(1-.5*p.Slope),Warmth=p.Temperature,Moisture=moisture,Alpine=alpine};
  }
  private static double Suitability(VegetationEntry entry,Traits t,Habitat h,NaturalPoint p,bool rock)
  {
   if(t.Rock)return .4+2.4*p.Ruggedness+3*p.Slope+(rock?2:0);if(rock)return 0;if(entry.Category!="Tree")return t.Grass?1:.35+1.3*h.Moisture*(1-h.Alpine);
   // Tall timber on deep moist soil, small and dead trees where growth is poor.
   double size=1-Math.Min(.94,Math.Abs(t.Stature-(.18+.80*h.Quality))*1.9),fit=size*size;if(t.Dead)fit*=.12+1.1*(1-h.Quality)*(1-h.Quality);if(t.Broadleaf&&entry.Biome==AdvancedBiome.Forest)fit*=3.2*Between(.38,.60,h.Warmth)*(.35+.9*h.Moisture);return Math.Max(.001,fit);
  }
  private static double Unit(ulong hash){return (hash>>11)*(1.0/9007199254740992.0);}
  private PlannedDecoration[] PlanNatural(long minX,long minZ,long maxX,long maxZ,DecorationLayer layer)
  {
   bool canopy=layer==DecorationLayer.Canopy;int size=canopy?CanopyCell:2,stream=canopy?240:241;long seed=source.Terrain.Profile.Seed;var counts=new DecorationCounts();threadCounts=counts;var result=new List<PlannedDecoration>();long endX=CoordinateConverter.FloorDivide(maxX-1,size),endZ=CoordinateConverter.FloorDivide(maxZ-1,size);
   for(long cz=CoordinateConverter.FloorDivide(minZ,size);cz<=endZ;cz++)for(long cx=CoordinateConverter.FloorDivide(minX,size);cx<=endX;cx++)
   {
    var c=At(cx,cz,size,stream);Placement place;if(c.X<minX||c.X>=maxX||c.Z<minZ||c.Z>=maxZ||!Ecological(c,size,layer,true,counts,out place))continue;
    result.Add(new PlannedDecoration(NaturalVersion+":"+seed.ToString(CultureInfo.InvariantCulture)+":"+(int)layer+":"+cx.ToString(CultureInfo.InvariantCulture)+":"+cz.ToString(CultureInfo.InvariantCulture),place.Block,c.X,place.Height+1,c.Z,place.Biome,layer));
   }
   counts.Placed=result.Count;return result.ToArray();
  }
  // One candidate of natural-v1; complete=false leaves roads, settlements and places out.
  private bool Ecological(Candidate c,int size,DecorationLayer layer,bool complete,DecorationCounts counts,out Placement place)
  {
    place=new Placement();bool canopy=layer==DecorationLayer.Canopy;int spacing=canopy?CanopySpacing:2,stream=canopy?240:241;long seed=source.Terrain.Profile.Seed,cx=c.CellX,cz=c.CellZ;var options=source.Terrain.Profile.Options;double amount=options.Factor("vegetationDensity")*options.Factor(canopy?"treeDensity":"groundDensity");
    counts.Candidates++;if(!Survives(c,size,stream,spacing)){counts.Spacing++;return false;}
    double pick=Unit(AdvancedWorldGenerator.Hash(cx,cz,seed,stream+900));var p=source.Terrain.Natural.Sample(c.X,c.Z);if(p.Slope>(canopy?.80:1.1)){counts.Slope++;return false;}
    double shore=100000;if(source.Hydrology!=null){var water=source.Hydrology.Sample(c.X,c.Z);if(water.Wet||water.WaterDistance>-1.5){counts.Reserved++;return false;}shore=-water.WaterDistance;}
    var biome=source.Terrain.Natural.Biome(c.X,c.Z,p,options);var habitat=Describe(c.X,c.Z,p,biome,shore);double density=canopy?habitat.Canopy:habitat.Ground;
    // Cheap ecology first: most candidates never reach the infrastructure lookups.
    double rockShare=canopy?0:.012*(1+3*p.Ruggedness+3*p.Slope)*options.Factor("decorationDensity");if(pick>=Math.Min(1,density*amount+rockShare)){counts.Density++;return false;}
    if(complete&&(source.RegionalRoads!=null&&source.RegionalRoads.Sample(c.X,c.Z).Weight>0||source.Settlements!=null&&source.Settlements.Sample(c.X,c.Z).Reserved||source.RuralPois!=null&&source.RuralPois.Sample(c.X,c.Z).Reserved)){counts.Reserved++;return false;}
    AdvancedBiome kind;int height;double slope;var surface=source.SurfaceAt(c.X,c.Z,complete,out kind,out height,out slope);bool rock=surface==GroundMaterial.Stone||surface==GroundMaterial.SandStone;if(canopy&&rock){counts.Slope++;return false;}
    var rows=catalog[(int)kind*2+(canopy?0:1)];double total=0;var weights=new double[rows.Length];bool stones=!canopy&&pick>=density*amount;for(int i=0;i<rows.Length;i++){var t=traits[rows[i].BlockName];if(!canopy&&t.Rock!=(stones||rock))continue;total+=weights[i]=rows[i].Probability*Suitability(rows[i],t,habitat,p,rock)*(t.Rock?options.Factor("decorationDensity"):1);}if(total<=0){counts.Density++;return false;}
    double choose=Unit(AdvancedWorldGenerator.Hash(cx,cz,seed,stream+901))*total;int selected=-1;for(int i=0;i<rows.Length;i++){if(weights[i]<=0)continue;selected=i;if((choose-=weights[i])<0)break;}
    place.Block=rows[selected].BlockName;place.Height=height;place.Biome=kind;return true;
  }
 }
}
