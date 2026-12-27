using System;using System.Collections.Generic;using System.Globalization;using System.Linq;
namespace InfiniteWorld.Generation
{
 // Immutable, canonical configuration. Null on legacy coherent-v2 profiles.
 public sealed class WorldgenOptions
 {
  public sealed class Spec {public readonly string Key,Group;public readonly int Min,Max,Default;public Spec(string key,string group,int min,int max,int value){Key=key;Group=group;Min=min;Max=max;Default=value;}}
  public static readonly Spec[] Schema={
   new Spec("riverDensity","Hydrology",0,100,65),new Spec("riverSize","Hydrology",25,200,100),new Spec("lakeFrequency","Hydrology",0,100,100),new Spec("dryRiverbeds","Hydrology",0,1,0),new Spec("lakeSize","Hydrology",25,200,100),new Spec("largeLakeFrequency","Hydrology",0,100,20),
   new Spec("heightVariation","Terrain",25,175,100),new Spec("mountainHeight","Terrain",0,175,100),new Spec("mountainFrequency","Terrain",25,200,100),new Spec("hillFrequency","Terrain",25,200,100),new Spec("roughness","Terrain",0,200,100),new Spec("valleyDepth","Terrain",0,175,100),
   new Spec("biomeScale","Biomes",25,400,100),new Spec("forestWeight","Biomes",1,200,100),new Spec("snowWeight","Biomes",0,200,100),new Spec("desertWeight","Biomes",0,200,100),new Spec("burntWeight","Biomes",0,200,55),new Spec("wastelandWeight","Biomes",0,200,75),
   new Spec("vegetationDensity","Vegetation",0,200,100),new Spec("treeDensity","Vegetation",0,200,100),new Spec("groundDensity","Vegetation",0,200,100),new Spec("decorationDensity","Vegetation",0,200,100),new Spec("clustering","Vegetation",0,200,100),new Spec("clearings","Vegetation",0,200,100),
   new Spec("cityDensity","Settlements",0,100,65),new Spec("villageFrequency","Settlements",0,200,100),new Spec("urbanDensity","Settlements",0,100,85),
   new Spec("wildernessDensity","POIs",0,100,45),new Spec("ruralDensity","POIs",0,100,50),new Spec("farmFrequency","POIs",0,200,100),new Spec("minimumPoiSpacing","POIs",128,512,256),
   new Spec("roadConnectivity","Roads",0,100,100),new Spec("accessRoadFrequency","Roads",0,100,75),
   // natural-v1 only. Omitted from the canonical text at their defaults, so that
   // every profile written by an earlier release keeps its exact fingerprint.
   new Spec("erosion","Natural",0,200,100),new Spec("mountainSharpness","Natural",0,200,100),new Spec("treeLine","Natural",50,150,100),new Spec("riparianVegetation","Natural",0,200,100),new Spec(RegionalCharacter.Option,"Natural",0,1,0)};
  public bool HasNaturalSettings{get{return Schema.Any(s=>s.Group=="Natural"&&values[s.Key]!=s.Default);}}
  private readonly Dictionary<string,int> values;public int this[string key]{get{return values[key];}}public double Factor(string key){return this[key]/100.0;}
  public WorldgenOptions(string canonical=""){values=Schema.ToDictionary(s=>s.Key,s=>s.Default);var seen=new HashSet<string>();foreach(string pair in canonical.Split(',')){if(pair.Length==0)continue;var p=pair.Split(':');int n;var spec=Schema.FirstOrDefault(s=>s.Key==p[0]);if(p.Length!=2||spec==null||!seen.Add(p[0])||!int.TryParse(p[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<spec.Min||n>spec.Max)throw new ArgumentException("Invalid worldgen setting: "+pair);values[p[0]]=n;}}
  public string Canonical{get{return string.Join(",",Schema.Where(s=>s.Group!="Natural"||values[s.Key]!=s.Default).OrderBy(s=>s.Key,StringComparer.Ordinal).Select(s=>s.Key+":"+values[s.Key].ToString(CultureInfo.InvariantCulture)).ToArray());}}
  public RegionalWorldSettings Regional(string sizes="20,30,25,20,5"){return new RegionalWorldSettings(sizes,this["villageFrequency"],this["ruralDensity"],this["urbanDensity"],this["roadConnectivity"]);}
 }
}
