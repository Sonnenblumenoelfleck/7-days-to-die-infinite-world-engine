using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum AdvancedBiome:byte { Forest,Desert,Snow,Wasteland,Burnt }
 public enum GroundMaterial:byte { ForestGround,Dirt,Stone,Sand,SandStone,Snow,Gravel,DestroyedStone,DestroyedGrass,Bedrock,Iron,Lead,Coal,Nitrate,Oil,Asphalt,BurntGround }
 public static class AdvancedWorldProfile
 {
  public const string Version="advanced-materials-pp14-v5-surface-contracts",NaturalVersion="natural-terrain-v1";
  public static bool HasFeatures(string canonical){return canonical.Contains("\nfeatures="+IweInfrastructurePlanner.Version+"\n");}
  public static int CityDensity(string canonical){foreach(string line in canonical.Split('\n'))if(line.StartsWith("cityDensity=")){int n;if(!int.TryParse(line.Substring(12),out n)||n<0||n>100)throw new ArgumentException("Invalid persisted city density");return n;}return 65;}
  public static string Canonical(CoherentProfile profile,bool features=false,int cityDensity=65,RegionalWorldSettings settings=null){string text=Landscape(profile,features,cityDensity,settings);if(settings==null||settings.Traders==null)return text;if(!features)throw new ArgumentException("Traders need towns and roads");return text+settings.Traders.Canonical;}
  // Unchanged for all worlds without traders.
  private static string Landscape(CoherentProfile profile,bool features,int cityDensity,RegionalWorldSettings settings){return "IWE-ADVANCED-1\nversion="+(profile.Shape==NaturalTerrain.Shape?NaturalVersion:Version)+"\nseed="+profile.Seed.ToString(CultureInfo.InvariantCulture)+"\nbase="+profile.Fingerprint+"\nimplementation="+(profile.Shape==NaturalTerrain.Shape?BuildIdentity.NaturalGenerationId:BuildIdentity.AdvancedGenerationId)+"\nplanFormat=2\nhydrology="+(features&&profile.Options!=null&&(profile.Options["riverDensity"]>0||profile.Options["dryRiverbeds"]==1||profile.Options["lakeFrequency"]>0)?(profile.Shape==NaturalTerrain.Shape?HydrologyPlanner.NaturalVersion:HydrologyPlanner.Version):"disabled")+"\nroads="+(features?RegionalRoadPlanner.Version:"disabled")+"\npoiAccess="+(features?RuralPoiPlanner.Version:"disabled")+"\npois="+(features?"native-full-catalog-v4":"disabled")+"\ncatalog="+VanillaPrefabCatalog.CatalogFingerprint+"\ncityDensity="+cityDensity+"\nregionalSettings="+(settings??RegionalWorldSettings.Default).Canonical+"\nsettlements="+(features?IweSettlementPlanner.Version:"disabled")+"\nvegetation="+(features?(profile.Options==null?"native-models-v1":profile.Shape==NaturalTerrain.Shape?IweDecorationPlanner.NaturalVersion:"vanilla-b10-biome-catalog-v2"):"native-unverified")+"\n"+(features?"features="+IweInfrastructurePlanner.Version+"\n":"");}
  public static string HandshakeIdentity(CoherentProfile profile,bool features=false,int cityDensity=65,RegionalWorldSettings settings=null){return "m8a1:"+Fingerprint(profile,features,cityDensity,settings)+":"+IweInfiniteWorld.GeneratorIdentity;}
  public static string Fingerprint(CoherentProfile profile,bool features=false,int cityDensity=65,RegionalWorldSettings settings=null){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Canonical(profile,features,cityDensity,settings)))).Replace("-","").ToLowerInvariant();}
 }
 public struct OreInterval{public int Low,High;public GroundMaterial Material;}
 public sealed class AdvancedColumn
 {
  public readonly AdvancedBiome Biome;public readonly int Height,SurfaceDepth,SoilDepth;public readonly double Slope;public readonly GroundMaterial Surface,Subsoil,Rock;private readonly OreInterval[] ores;private readonly GroundMaterial baseSurface;private readonly GroundMaterial? topOverride;
  internal AdvancedColumn(AdvancedBiome biome,int height,int cover,int soil,double slope,GroundMaterial surface,GroundMaterial subsoil,GroundMaterial rock,OreInterval[] ores,GroundMaterial? topOverride=null){this.baseSurface=surface;this.topOverride=topOverride;Biome=biome;Height=height;SurfaceDepth=cover;SoilDepth=soil;Slope=slope;Surface=topOverride??surface;Subsoil=subsoil;Rock=rock;this.ores=ores;}
  public GroundMaterial At(int y){if(y<0||y>Height)throw new ArgumentOutOfRangeException("y");if(y<3)return GroundMaterial.Bedrock;int depth=Height-y;if(depth==0&&topOverride.HasValue)return topOverride.Value;if(depth<SurfaceDepth)return baseSurface;if(depth<SurfaceDepth+SoilDepth)return Subsoil;if(depth>=12)foreach(var ore in ores)if(y>=ore.Low&&y<=ore.High)return ore.Material;return Rock;}
 }
 /// <summary>Versioned material/biome policy. Does not change coherent-v2 height geometry or saved chunks.</summary>
 public sealed class AdvancedWorldGenerator
 {
  public readonly HydrologyPlanner Hydrology;public readonly RegionalWorldSettings Settings;public readonly int CityDensity;public readonly CoherentTerrainProvider Terrain;public readonly IweInfrastructurePlanner Infrastructure;public readonly IweSettlementPlanner Settlements;public readonly RuralPoiPlanner RuralPois;public readonly RegionalRoadPlanner RegionalRoads;public bool Features{get{return Infrastructure!=null;}}
  public static readonly string[] BlockNames={"terrForestGround","terrDirt","terrStone","terrSand","terrSandStone","terrSnow","terrGravel","terrDestroyedStone","terrDestroyedGrass","terrBedrock","terrOreIron","terrOreLead","terrOreCoal","terrOrePotassiumNitrate","terrOreOilDeposit","terrAsphalt","terrBurntForestGround"};
  public AdvancedWorldGenerator(CoherentTerrainProvider terrain,bool features=false,int cityDensity=65,RegionalWorldSettings settings=null,string planningCache=null){if(cityDensity<0||cityDensity>100)throw new ArgumentOutOfRangeException("cityDensity");Settings=settings??RegionalWorldSettings.Default;CityDensity=cityDensity;Terrain=terrain??throw new ArgumentNullException("terrain");if(features){if(terrain.Profile.Options!=null&&(terrain.Profile.Options["riverDensity"]>0||terrain.Profile.Options["dryRiverbeds"]==1||terrain.Profile.Options["lakeFrequency"]>0))Hydrology=new HydrologyPlanner(terrain,terrain.Profile.Options["riverDensity"],terrain.Profile.Options["riverSize"],terrain.Profile.Options["lakeFrequency"],terrain.Profile.Options["dryRiverbeds"]==1,terrain.Profile.Options["lakeSize"],terrain.Profile.Options["largeLakeFrequency"]);Infrastructure=new IweInfrastructurePlanner(terrain,Settings);Settlements=new IweSettlementPlanner(terrain,cityDensity,Settings,Hydrology);RegionalRoads=new RegionalRoadPlanner(terrain,Settlements,Settings,Hydrology,planningCache,AdvancedWorldProfile.Fingerprint(terrain.Profile,true,cityDensity,Settings));RuralPois=new RuralPoiPlanner(terrain,Settlements,RegionalRoads,Settings,Hydrology);}}
  public static GroundMaterial PlotGround(AdvancedBiome biome){return biome==AdvancedBiome.Desert?GroundMaterial.Sand:biome==AdvancedBiome.Snow?GroundMaterial.Snow:biome==AdvancedBiome.Burnt?GroundMaterial.BurntGround:biome==AdvancedBiome.Wasteland?GroundMaterial.DestroyedGrass:GroundMaterial.ForestGround;}
  public TerrainSample Sample(long x,long z){return SampleSurface(x,z,true);}
  public TerrainSample SampleMacroSurface(long x,long z){return SampleSurface(x,z,false);}
  private TerrainSample SampleSurface(long x,long z,bool includeRural){SurfacePoint s;Survey(x,z,includeRural?SurfaceStage.Complete:SurfaceStage.Regional,out s);return s.Sample;}
  /// <summary>Landscape: ground and water. Regional: plus settlements and main roads. Complete: plus places outside settlements.</summary>
  internal enum SurfaceStage:byte{Landscape,Regional,Complete}
  // Everything known about one column's surface. Blocks, plants and distant
  // geometry read the same survey, so they cannot disagree.
  internal struct SurfacePoint
  {
   public TerrainSample Ground,Sample;public NaturalPoint Natural;public AdvancedBiome Biome;public HydrologySample Water;public SettlementSample City,Rural;public RegionalRoadSample Road;
  }
  internal void Survey(long x,long z,SurfaceStage stage,out SurfacePoint s)
  {
   s=new SurfacePoint();double ground;if(Terrain.Natural!=null){s.Natural=Terrain.Natural.Sample(x,z);s.Biome=Terrain.Natural.Biome(x,z,s.Natural,Terrain.Profile.Options);s.Ground=CoherentTerrainProvider.Describe(s.Natural,s.Biome);ground=s.Natural.Height;}else{s.Ground=Terrain.Sample(x,z);ground=s.Ground.Height;}
   s.Sample=s.Ground;if(Infrastructure==null)return;double height=s.Ground.Height;
   if(Hydrology!=null){s.Water=Hydrology.Sample(x,z,ground);if(s.Water.Weight>0)height+=s.Water.Weight*(s.Water.BedHeight-height);}
   if(stage!=SurfaceStage.Landscape)
   {
    s.City=Settlements.Sample(x,z);if(s.City.Weight>0)height+=s.City.Weight*(s.City.Height-height);var lot=s.City.Lot;
    // The physical arterial deck owns its surface after broad city smoothing.
    // Original lot foundations remain authoritative within their footprints.
    s.Road=RegionalRoads.Sample(x,z);double roadDelta=s.Road.Bridge?0:(s.Road.Height-height)*s.Road.Weight;if(Terrain.Profile.Options!=null)roadDelta=Math.Max(-12,Math.Min(4,roadDelta));height+=roadDelta;
    if(stage==SurfaceStage.Complete){s.Rural=RuralPois.Sample(x,z);height+=(s.Rural.Height-height)*s.Rural.Weight;if(s.Rural.Lot!=null)lot=s.Rural.Lot;}
    if(lot!=null&&lot.Occupied){var prefab=VanillaPrefabCatalog.Choose(lot,Terrain.Profile.Seed);int offset;GroundMaterial? material;if(prefab.At(lot,x,z,out offset,out material))height=lot.GroundY+offset;}
   }
   s.Sample=new TerrainSample((float)height,s.Ground.Temperature,s.Ground.Humidity,s.Ground.Biome,s.Ground.Landscape);
  }
  private static double Smooth(double lo,double hi,double v){double a=Math.Max(0,Math.Min(1,(v-lo)/(hi-lo)));return a*a*(3-2*a);}
  public AdvancedBiome Biome(long x,long z){return SampleBiome(Terrain,x,z);}
  public static AdvancedBiome SampleBiome(CoherentTerrainProvider Terrain,long x,long z)
  {
   if(Terrain.Natural!=null)return Terrain.Natural.Biome(x,z,Terrain.Natural.Sample(x,z),Terrain.Profile.Options);
   var s=Terrain.Sample(x,z);double snow=Math.Max(1-Smooth(.28,.38,s.Temperature),Smooth(168,184,s.Height));double desert=Smooth(.51,.61,s.Temperature)*(1-Smooth(.43,.52,s.Humidity));double waste=Smooth(.36,.46,s.Temperature)*(1-Smooth(.34,.42,s.Humidity));
   var options=Terrain.Profile.Options;if(options!=null){double forest=Math.Max(.01,1-snow-desert-waste)*options.Factor("forestWeight"),sw=snow*options.Factor("snowWeight"),de=desert*options.Factor("desertWeight"),wa=waste*options.Factor("wastelandWeight"),bu=waste*options.Factor("burntWeight");double choose=Terrain.Noise(x,z,128,100)*(forest+sw+de+wa+bu);if((choose-=sw)<0)return AdvancedBiome.Snow;if((choose-=de)<0)return AdvancedBiome.Desert;if((choose-=bu)<0)return AdvancedBiome.Burnt;if((choose-=wa)<0)return AdvancedBiome.Wasteland;return AdvancedBiome.Forest;}
   double pick=Terrain.Noise(x,z,64,100);if(pick<snow)return AdvancedBiome.Snow;pick=(pick-snow)/Math.Max(.000001,1-snow);if(pick<desert)return AdvancedBiome.Desert;pick=(pick-desert)/Math.Max(.000001,1-desert);return pick<waste?AdvancedBiome.Wasteland:AdvancedBiome.Forest;
  }
  public AdvancedColumn Column(long x,long z){return SurfaceColumn(x,z,true);}
  public AdvancedColumn MacroSurfaceColumn(long x,long z){return SurfaceColumn(x,z,false);}
  // Rocks, soils and paving of a surveyed column. Paving is left out where the
  // caller draws roads itself with their real width.
  private struct SurfaceLayers{public GroundMaterial Surface,Subsoil,Rock;public GroundMaterial? Prefab;public int Cover,Soil;}
  internal GroundMaterial SurfaceMaterial(ref SurfacePoint s,long x,long z,double slope,bool paving){var layers=Layers(ref s,x,z,slope,paving);return layers.Prefab??layers.Surface;}
  /// <summary>Ground slope before water and construction, as used for all surface materials.</summary>
  internal double GroundSlope(long x,long z){double dx=(Terrain.Height(checked(x+2),z)-Terrain.Height(checked(x-2),z))/4,dz=(Terrain.Height(x,checked(z+2))-Terrain.Height(x,checked(z-2)))/4;return Math.Sqrt(dx*dx+dz*dz);}
  /// <summary>Column(x,z) without its underground layers.</summary>
  internal GroundMaterial SurfaceAt(long x,long z,bool complete,out AdvancedBiome biome,out int height,out double slope){SurfacePoint s;Survey(x,z,complete?SurfaceStage.Complete:SurfaceStage.Landscape,out s);if(Terrain.Natural==null)s.Biome=Biome(x,z);slope=GroundSlope(x,z);biome=s.Biome;height=s.Sample.HeightByte;return SurfaceMaterial(ref s,x,z,slope,true);}
  private SurfaceLayers Layers(ref SurfacePoint s,long x,long z,double slope,bool paving)
  {
   var biome=s.Biome;var ground=s.Sample;double geology=Terrain.Natural!=null?0:Terrain.Noise(x,z,96,101);int cover=1,soil=3+(int)(ground.Humidity*4);GroundMaterial surface=GroundMaterial.ForestGround,subsoil=GroundMaterial.Dirt,rock=GroundMaterial.Stone;
   switch(biome){case AdvancedBiome.Desert:surface=GroundMaterial.Sand;subsoil=GroundMaterial.SandStone;rock=GroundMaterial.SandStone;cover=4+(int)(Terrain.Noise(x,z,64,102)*6);soil=8;break;
    case AdvancedBiome.Snow:surface=GroundMaterial.Snow;cover=1+(int)(Terrain.Noise(x,z,96,103)*3);break;
    case AdvancedBiome.Burnt:surface=GroundMaterial.BurntGround;cover=2;soil=3;break;
    case AdvancedBiome.Wasteland:surface=Terrain.Noise(x,z,32,104)<.5?GroundMaterial.DestroyedStone:GroundMaterial.DestroyedGrass;cover=2;soil=2;break;}
   if(Terrain.Natural!=null){}else if(slope>1.1){surface=biome==AdvancedBiome.Desert?GroundMaterial.SandStone:GroundMaterial.Stone;cover=1;soil=0;}else if(biome==AdvancedBiome.Forest&&ground.Landscape==LandscapeKind.Valley&&geology>.64){surface=GroundMaterial.Gravel;cover=2;}
   if(Terrain.Natural!=null)NaturalSurface(s.Natural,x,z,slope,biome,ref surface,ref subsoil,ref cover,ref soil);
   // Keep biome soils across floodplains. Local gravel patches belong only to
   // the channel/immediate shore, before infrastructure/parcel material priority.
   if(Hydrology!=null){var bank=s.Water;if(bank.Weight>0&&bank.WaterDistance> -4&&biome!=AdvancedBiome.Desert&&Terrain.Noise(x,z,64,1475)>(biome==AdvancedBiome.Snow?.75:.58)){surface=biome==AdvancedBiome.Snow?GroundMaterial.Stone:GroundMaterial.Gravel;subsoil=GroundMaterial.Gravel;cover=2;}}
   GroundMaterial? prefabSurface=null;
   if(paving&&s.Road.Asphalt&&!s.Road.Bridge){surface=GroundMaterial.Asphalt;subsoil=GroundMaterial.Gravel;cover=2;soil=3;prefabSurface=null;}
   if(paving&&s.Road.Dirt){surface=GroundMaterial.Dirt;subsoil=GroundMaterial.Gravel;cover=2;soil=3;prefabSurface=null;}
   if(Settlements!=null){var city=s.City;if(paving&&city.Road){surface=city.DirtRoad?GroundMaterial.Dirt:GroundMaterial.Asphalt;subsoil=GroundMaterial.Gravel;cover=2;soil=3;prefabSurface=null;}if(city.Lot!=null&&city.Lot.Occupied){surface=PlotGround(biome);subsoil=GroundMaterial.Gravel;cover=2;soil=3;var prefab=VanillaPrefabCatalog.Choose(city.Lot,Terrain.Profile.Seed);int offset;GroundMaterial? material;prefabSurface=null;if(prefab.At(city.Lot,x,z,out offset,out material))prefabSurface=material;}}
   if(RuralPois!=null){var rural=s.Rural;if(paving&&rural.Road&&!s.Road.Asphalt){surface=GroundMaterial.Dirt;subsoil=GroundMaterial.Gravel;cover=2;soil=3;prefabSurface=null;}if(rural.Lot!=null){if(!rural.Road)surface=PlotGround(biome);var prefab=VanillaPrefabCatalog.Choose(rural.Lot,Terrain.Profile.Seed);int offset;GroundMaterial? material;if(prefab.At(rural.Lot,x,z,out offset,out material)){surface=PlotGround(biome);prefabSurface=material;}}}

   return new SurfaceLayers{Surface=surface,Subsoil=subsoil,Rock=rock,Cover=cover,Soil=soil,Prefab=prefabSurface};
  }
  private AdvancedColumn SurfaceColumn(long x,long z,bool includeRural){SurfacePoint s;return SurfaceColumn(x,z,includeRural,out s);}
  private static readonly OreInterval[] noOres=new OreInterval[0];[ThreadStatic]private static List<OreInterval> foundOres;
  /// <summary>The column together with the survey it was made from, for callers that need both.</summary>
  internal AdvancedColumn SurfaceColumn(long x,long z,bool includeRural,out SurfacePoint s)
  {
   Survey(x,z,includeRural?SurfaceStage.Complete:SurfaceStage.Regional,out s);if(Terrain.Natural==null)s.Biome=Biome(x,z);var biome=s.Biome;double slope=GroundSlope(x,z);var layers=Layers(ref s,x,z,slope,true);
   var intervals=foundOres??(foundOres=new List<OreInterval>());intervals.Clear();long cx=CoordinateConverter.FloorDivide(x,128),cz=CoordinateConverter.FloorDivide(z,128);
   for(int az=-1;az<=1;az++)for(int ax=-1;ax<=1;ax++)for(int k=0;k<3;k++){
    long cellX=checked(cx+ax),cellZ=checked(cz+az);ulong hash=Hash(cellX,cellZ,Terrain.Profile.Seed,k);long ox=checked(cellX*128+(long)(hash%128)),oz=checked(cellZ*128+(long)((hash>>8)%128));
    double rx=8+(hash>>16)%12,rz=8+(hash>>24)%12,ry=3+(hash>>32)%7;double a=CoordinateConverter.Difference(x,ox)/rx,b=CoordinateConverter.Difference(z,oz)/rz,remaining=1-a*a-b*b;if(remaining<=0)continue;double half=ry*Math.Sqrt(remaining);int cy=8+(int)((hash>>40)%48);int kind=(int)((hash>>48)%5);if(kind==4&&biome!=AdvancedBiome.Desert)kind=0;
    intervals.Add(new OreInterval{Low=Math.Max(3,(int)Math.Ceiling(cy-half)),High=(int)Math.Floor(cy+half),Material=(GroundMaterial)((int)GroundMaterial.Iron+kind)});
   }
   return new AdvancedColumn(biome,s.Sample.HeightByte,layers.Cover,layers.Soil,slope,layers.Surface,layers.Subsoil,layers.Rock,intervals.Count==0?noOres:intervals.ToArray(),layers.Prefab);
  }
  // natural-v1: rock where soil cannot hold, scree below it, thin alpine ground.
  private void NaturalSurface(NaturalPoint p,long x,long z,double slope,AdvancedBiome biome,ref GroundMaterial surface,ref GroundMaterial subsoil,ref int cover,ref int soil)
  {
   double patch=Terrain.Natural.Noise(x,z,46,2060),limit=.74+patch*.14-p.Ruggedness*.10;bool desert=biome==AdvancedBiome.Desert;soil=Math.Max(1,(int)(soil*(1-Math.Min(.8,slope))+p.Wetness*3));
   if(slope>limit){surface=desert?GroundMaterial.SandStone:GroundMaterial.Stone;cover=1;soil=0;}
   else if(p.Relief>.35&&slope>limit-.17&&!desert){surface=GroundMaterial.Gravel;subsoil=GroundMaterial.Stone;cover=1;}
   else if(p.Relief>.35&&p.Temperature<.10&&patch>(biome==AdvancedBiome.Snow?.34:.02)){surface=patch>.45?GroundMaterial.Stone:GroundMaterial.Gravel;subsoil=GroundMaterial.Stone;cover=1;soil=1;}
  }
  public static ulong Hash(long x,long z,long seed,int stream){unchecked{ulong n=(ulong)x*0x9e3779b97f4a7c15UL^(ulong)z*0xbf58476d1ce4e5b9UL^(ulong)seed^(ulong)stream*0x94d049bb133111ebUL;n=(n^(n>>30))*0xbf58476d1ce4e5b9UL;n=(n^(n>>27))*0x94d049bb133111ebUL;return n^(n>>31);}}
 }
 public sealed class AdvancedHeightGenerator:ITerrainGenerator
 {private readonly AdvancedWorldGenerator source;public AdvancedHeightGenerator(AdvancedWorldGenerator source){this.source=source;}public string Version{get{return "advanced-height/"+AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,source.Features,source.CityDensity,source.Settings);}}public byte Height(long x,long z,long seed){if(seed!=source.Terrain.Profile.Seed)throw new ArgumentException("Seed mismatch");return source.Sample(x,z).HeightByte;}}
 public sealed class AdvancedBiomeGenerator:IBiomeGenerator
 {private readonly AdvancedWorldGenerator source;public AdvancedBiomeGenerator(AdvancedWorldGenerator source){this.source=source;}public string Version{get{return AdvancedWorldProfile.Version+"/"+AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,source.Features,source.CityDensity,source.Settings);}}public byte Biome(long x,long z,long seed){if(seed!=source.Terrain.Profile.Seed)throw new ArgumentException("Seed mismatch");return(byte)source.Biome(x,z);}}
}
