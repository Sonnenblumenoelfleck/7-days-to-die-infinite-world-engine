using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum LandscapeKind { Plains,Hills,Highland,Mountains,Valley,Gorge }
 public enum ClimateBiome { Forest,Desert,Snow,Burnt }
 public sealed class CoherentProfile
 {
  public const string Algorithm="coherent-v2";
  public readonly long Seed,MinX,MinZ,MaxX,MaxZ;
  public readonly string Shape,Fingerprint;
  public readonly int CacheTiles;public readonly WorldgenOptions Options;
  public CoherentProfile(long seed,long minX=0,long minZ=0,long maxX=2048,long maxZ=2048,string shape="balanced-v2",int cacheTiles=24,WorldgenOptions options=null)
  {
   if(shape!="balanced-v2"&&shape!="highlands-v2"&&shape!=NaturalTerrain.Shape)throw new ArgumentException("Unknown landscape profile.");
   if(shape==NaturalTerrain.Shape?options==null:options!=null&&options.HasNaturalSettings)throw new ArgumentException("natural-v1 needs world options; its additional options are not valid for older landscapes.");
   if(minX%512!=0||minZ%512!=0||maxX%512!=0||maxZ%512!=0||minX>=maxX||minZ>=maxZ||minX< -2560||minZ< -2560||maxX>2560||maxZ>2560)throw new ArgumentException("4A admits only complete 512-block regions inside the verified finite test map.");
   if(cacheTiles<1||cacheTiles>64)throw new ArgumentException("LOD cache budget must be 1..64 tiles.");
   Options=options;Seed=seed;MinX=minX;MinZ=minZ;MaxX=maxX;MaxZ=maxZ;Shape=shape;CacheTiles=cacheTiles;
   using(var sha=SHA256.Create())Fingerprint=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Canonical))).Replace("-","").ToLowerInvariant();
  }
  public string Canonical{get{return string.Format(CultureInfo.InvariantCulture,"IWE-COHERENT-2\nseed={0}\nminX={1}\nminZ={2}\nmaxX={3}\nmaxZ={4}\nshape={5}\ncacheTiles={6}\n",Seed,MinX,MinZ,MaxX,MaxZ,Shape,CacheTiles)+(Options==null?"":"options="+Options.Canonical+"\n");}}
  public bool Contains(long x,long z){return x>=MinX&&x<MaxX&&z>=MinZ&&z<MaxZ;}
  public bool ContainsEdge(long x,long z){return x>=MinX&&x<=MaxX&&z>=MinZ&&z<=MaxZ;}
  public static CoherentProfile Parse(string text)
  {
   var lines=text.Replace("\r","").Split('\n');if(lines.Length<2||lines[0]!="IWE-COHERENT-2"||text.Length>2048)throw new ArgumentException("Invalid coherent profile header/size.");var fields=new Dictionary<string,string>();
   for(int i=1;i<lines.Length;i++){if(lines[i].Length==0)continue;var p=lines[i].Split('=');if(p.Length!=2||fields.ContainsKey(p[0]))throw new ArgumentException("Duplicate/invalid profile entry.");fields.Add(p[0],p[1]);}
   if(fields.Count!=7&&fields.Count!=8||fields.Count==8&&!fields.ContainsKey("options"))throw new ArgumentException("Exactly seven profile entries required.");
   return new CoherentProfile(long.Parse(fields["seed"],CultureInfo.InvariantCulture),long.Parse(fields["minX"],CultureInfo.InvariantCulture),long.Parse(fields["minZ"],CultureInfo.InvariantCulture),long.Parse(fields["maxX"],CultureInfo.InvariantCulture),long.Parse(fields["maxZ"],CultureInfo.InvariantCulture),fields["shape"],int.Parse(fields["cacheTiles"],CultureInfo.InvariantCulture),fields.ContainsKey("options")?new WorldgenOptions(fields["options"]):null);
  }
 }
 public struct TerrainSample
 {
  public readonly float Height,Temperature,Humidity;public readonly ClimateBiome Biome;public readonly LandscapeKind Landscape;
  public TerrainSample(float height,float temperature,float humidity,ClimateBiome biome,LandscapeKind landscape){Height=height;Temperature=temperature;Humidity=humidity;Biome=biome;Landscape=landscape;}
  public byte HeightByte{get{return (byte)(Height+.5f);}}
  public string SurfaceBlock{get{switch(Biome){case ClimateBiome.Desert:return "terrDesertGround";case ClimateBiome.Snow:return "terrSnow";case ClimateBiome.Burnt:return "terrBurntForestGround";default:return "terrForestGround";}}}
 }
 /// <summary>All height, density, biome and LOD adapters share this immutable sampler. No world-size arrays.</summary>
 public sealed class CoherentTerrainProvider
 {
  public readonly CoherentProfile Profile;
  /// <summary>Null for every release landscape, whose results must never change.</summary>
  public readonly NaturalTerrain Natural;
  public CoherentTerrainProvider(CoherentProfile profile){Profile=profile??throw new ArgumentNullException("profile");if(profile.Shape==NaturalTerrain.Shape)Natural=new NaturalTerrain(profile.Seed,profile.Options);}
  public TerrainPlanGenerator CreatePlanGenerator(WorldConfiguration config){if(config.Seed!=Profile.Seed)throw new ArgumentException("Plan seed differs from coherent profile.");return new TerrainPlanGenerator(config,new CoherentHeightGenerator(this),new CoherentBiomeGenerator(this));}
  private static double Point(long x,long z,long seed,int channel)
  {unchecked{ulong n=(ulong)x*0x9e3779b97f4a7c15UL ^ (ulong)z*0xbf58476d1ce4e5b9UL ^ (ulong)seed ^ ((ulong)channel*0x94d049bb133111ebUL);n=(n^(n>>30))*0xbf58476d1ce4e5b9UL;n=(n^(n>>27))*0x94d049bb133111ebUL;n^=n>>31;return (n>>11)*(1.0/9007199254740992.0);}}
  public double Noise(long x,long z,int scale,int channel)
  {
   long gx=CoordinateConverter.FloorDivide(x,scale),gz=CoordinateConverter.FloorDivide(z,scale);double a=(double)CoordinateConverter.PositiveRemainder(x,scale)/scale,b=(double)CoordinateConverter.PositiveRemainder(z,scale)/scale;
   a=a*a*a*(a*(a*6-15)+10);b=b*b*b*(b*(b*6-15)+10);
   double p=Point(gx,gz,Profile.Seed,channel)*(1-a)+Point(gx+1,gz,Profile.Seed,channel)*a,q=Point(gx,gz+1,Profile.Seed,channel)*(1-a)+Point(gx+1,gz+1,Profile.Seed,channel)*a;return p*(1-b)+q*b;
  }
  private static double Smooth(double low,double high,double x){double t=Math.Max(0,Math.Min(1,(x-low)/(high-low)));return t*t*(3-2*t);}
  /// <summary>Ground before water and infrastructure; (float) of it equals Sample(x,z).Height, without climate and biome work.</summary>
  public double Ground(long x,long z)
  {
   if(Natural!=null)return Natural.HeightAt(x,z);
   var o=Profile.Options;bool high=Profile.Shape=="highlands-v2";double mountainFrequency=o==null?1:o.Factor("mountainFrequency"),hillFrequency=o==null?1:o.Factor("hillFrequency");
   double continent=Noise(x,z,2048,1),mass=Smooth(.30,.75,Noise(x,z,(int)(1024/mountainFrequency),2)),ridge=1-Math.Abs(Noise(x,z,256,3)*2-1),hills=(Noise(x,z,(int)(128/hillFrequency),4)-.5)*2;
   double valley=1-Smooth(.02,.14,Math.Abs(Noise(x,z,1024,5)*2-1));double gorge=1-Smooth(.005,.045,Math.Abs(Noise(x,z,512,6)*2-1));
   double h=(high?78:52)+continent*36+hills*18+mass*ridge*ridge*(high?100:88)-valley*22-gorge*14+Noise(x,z,64,7)*3;
   if(o!=null){h+=mass*ridge*ridge*(high?100:88)*(o.Factor("mountainHeight")-1)+hills*18*(o.Factor("roughness")-1)-valley*22*(o.Factor("valleyDepth")-1);h=64+(h-64)*o.Factor("heightVariation");}
   return (float)Math.Max(32,Math.Min(224,h));
  }
  public float Height(long x,long z){return (float)Ground(x,z);}
  internal static TerrainSample Describe(NaturalPoint p,AdvancedBiome kind){return new TerrainSample((float)p.Height,(float)Math.Max(0,Math.Min(1,p.Temperature)),(float)Math.Max(0,Math.Min(1,p.Humidity)),kind==AdvancedBiome.Desert?ClimateBiome.Desert:kind==AdvancedBiome.Snow?ClimateBiome.Snow:kind==AdvancedBiome.Forest?ClimateBiome.Forest:ClimateBiome.Burnt,NaturalTerrain.Landscape(p));}
  public TerrainSample Sample(long x,long z)
  {
   if(Natural!=null){var p=Natural.Sample(x,z);return Describe(p,Natural.Biome(x,z,p,Profile.Options));}
   var o=Profile.Options;double mountainFrequency=o==null?1:o.Factor("mountainFrequency"),hillFrequency=o==null?1:o.Factor("hillFrequency");
   double continent=Noise(x,z,2048,1),mass=Smooth(.30,.75,Noise(x,z,(int)(1024/mountainFrequency),2)),ridge=1-Math.Abs(Noise(x,z,256,3)*2-1),hills=(Noise(x,z,(int)(128/hillFrequency),4)-.5)*2;
   double valley=1-Smooth(.02,.14,Math.Abs(Noise(x,z,1024,5)*2-1));double gorge=1-Smooth(.005,.045,Math.Abs(Noise(x,z,512,6)*2-1));
   double h=(Profile.Shape=="highlands-v2"?78:52)+continent*36+hills*18+mass*ridge*ridge*(Profile.Shape=="highlands-v2"?100:88)-valley*22-gorge*14+Noise(x,z,64,7)*3;
   if(o!=null){h+=mass*ridge*ridge*(Profile.Shape=="highlands-v2"?100:88)*(o.Factor("mountainHeight")-1)+hills*18*(o.Factor("roughness")-1)-valley*22*(o.Factor("valleyDepth")-1);h=64+(h-64)*o.Factor("heightVariation");}
   h=Math.Max(32,Math.Min(224,h));long climateX=x,climateZ=z;int climateScale=o==null?1024:1024*o["biomeScale"]/100;double t=Math.Max(0,Math.Min(1,Noise(climateX,climateZ,climateScale,8)*.7+Noise(climateX,climateZ,climateScale/2,9)*.3-(h-80)/350)),wet=Noise(climateX,climateZ,climateScale,10)*.65+Noise(climateX,climateZ,climateScale/2,11)*.35;
   ClimateBiome biome=t<.32||h>175?ClimateBiome.Snow:t>.57&&wet<.48?ClimateBiome.Desert:t>.40&&wet<.39?ClimateBiome.Burnt:ClimateBiome.Forest;
   LandscapeKind land=gorge>.7?LandscapeKind.Gorge:valley>.7?LandscapeKind.Valley:mass>.7?LandscapeKind.Mountains:mass>.4?LandscapeKind.Highland:Math.Abs(hills)>.35?LandscapeKind.Hills:LandscapeKind.Plains;
   return new TerrainSample((float)h,(float)t,(float)wet,biome,land);
  }
  // Exact vertical convention from TerrainFromRaw.fillDensityInBlock: h+0.5 then two fractional boundary densities.
  public static sbyte Density(float height,int y,bool terrain)
  {float p=height+.5f;int n=(int)p;if(y<n)return -128;if(y>n+1)return 127;float f=p-n;int d=y==n?(int)(-128*f):(int)(127*(1-f));return (sbyte)(d==0?(terrain?-1:1):d);}
 }
 public sealed class CoherentHeightGenerator : ITerrainGenerator
 {private readonly CoherentTerrainProvider source;public CoherentHeightGenerator(CoherentTerrainProvider source){this.source=source;}public string Version{get{return "coherent-height/"+source.Profile.Fingerprint;}}public byte Height(long x,long z,long seed){if(seed!=source.Profile.Seed)throw new ArgumentException("Seed mismatch.");return source.Sample(x,z).HeightByte;}}
 public sealed class CoherentBiomeGenerator : IBiomeGenerator
 {private readonly CoherentTerrainProvider source;public CoherentBiomeGenerator(CoherentTerrainProvider source){this.source=source;}public string Version{get{return "coherent-biome/"+source.Profile.Fingerprint;}}public byte Biome(long x,long z,long seed){if(seed!=source.Profile.Seed)throw new ArgumentException("Seed mismatch.");return (byte)source.Sample(x,z).Biome;}}
}
