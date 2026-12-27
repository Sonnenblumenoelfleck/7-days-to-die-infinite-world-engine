// Digest of everything a release world derives from its generator. The same file
// compiles against the PP15 release sources, where the reference was recorded.
using System;using System.IO;using System.Linq;using System.Security.Cryptography;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class LegacyGeneratorDigest
{
 static BinaryWriter w;static void V(double v){w.Write((long)Math.Round(v*4096));}static void S(string v){w.Write(v??"");}
 static readonly long[][] sites={new long[]{0,0},new long[]{10000,5000},new long[]{-50000,-50000},new long[]{100000,100000},new long[]{1L<<40,-(1L<<40)}};
 static readonly string[] options={null,"","riverDensity:100,lakeSize:150,largeLakeFrequency:60,heightVariation:140,mountainFrequency:150,biomeScale:60,burntWeight:120","dryRiverbeds:1,riverDensity:0,hillFrequency:60,valleyDepth:170,clustering:180,treeDensity:170"};
 static CoherentTerrainProvider Terrain(int variant,string shape){return new CoherentTerrainProvider(new CoherentProfile(variant==2?-77:414141,-512,-512,512,512,shape,24,Options(variant,shape)==null?null:new WorldgenOptions(Options(variant,shape))));}
 // natural-v1 always has options; its first two variants are the defaults and changed erosion.
 static string Options(int variant,string shape){return shape!="natural-v1"||variant>1?options[variant]:variant==0?"":"erosion:120";}
 static string shape="balanced-v2";
 static AdvancedWorldGenerator World(int variant){var t=Terrain(variant,shape);return new AdvancedWorldGenerator(t,true,65,t.Profile.Options==null?null:t.Profile.Options.Regional());}
 static void Fields(int variant)
 {
  foreach(string s0 in shape=="balanced-v2"?new[]{"balanced-v2","highlands-v2"}:new[]{shape}){var t=Terrain(variant,s0);S(t.Profile.Fingerprint);S(t.Profile.Canonical);var g=new AdvancedWorldGenerator(t);
   foreach(var site in sites)for(int z=-40;z<40;z++)for(int x=-40;x<40;x++){long px=site[0]+x*37,pz=site[1]+z*41;var s=t.Sample(px,pz);V(s.Height);V(s.Temperature);V(s.Humidity);w.Write((byte)s.Biome);w.Write((byte)s.Landscape);w.Write((byte)g.Biome(px,pz));if((x&7)==0&&(z&7)==0){var c=g.Column(px,pz);for(int y=0;y<=c.Height;y++)w.Write((byte)c.At(y));}}}
 }
 static void Water(int variant)
 {
  var t=Terrain(variant,shape);var h=variant==0&&shape!="natural-v1"?new HydrologyPlanner(t,100):new AdvancedWorldGenerator(t,true).Hydrology;foreach(var site in sites)for(int dz=0;dz<2;dz++)for(int dx=0;dx<2;dx++){long cx=CoordinateConverter.FloorDivide(site[0],4096)+dx,cz=CoordinateConverter.FloorDivide(site[1],4096)+dz;var p=h.Plan(cx,cz);S(p.Id);V(p.LakeHeight);V(p.LakeRadius);foreach(var r in p.Reaches){S(r.Id);w.Write(r.X0);w.Write(r.Z0);w.Write(r.X1);w.Write(r.Z1);V(r.Water0);V(r.Water1);V(r.Width);V(r.Depth);}for(int z=0;z<128;z++)for(int x=0;x<128;x++){var s=h.Sample(cx*4096+x*32,cz*4096+z*32);w.Write(s.Wet);V(s.WaterHeight);V(s.BedHeight);V(s.Weight);V(Math.Max(-5000,s.WaterDistance));S(s.ReachId);}}
 }
 static void Structures(int variant)
 {
  var g=World(variant);S(AdvancedWorldProfile.Canonical(g.Terrain.Profile,true,65,g.Settings).Replace(BuildIdentity.AdvancedGenerationId,"id")
#if NATURAL
   .Replace(BuildIdentity.NaturalGenerationId,"id")
#endif
  );foreach(var site in sites.Take(3)){long cx=CoordinateConverter.FloorDivide(site[0],4096),cz=CoordinateConverter.FloorDivide(site[1],4096);for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){var p=g.Settlements.Plan(cx+dx,cz+dz);S(p.Id);w.Write(p.Accepted);w.Write(p.X);w.Write(p.Z);w.Write((byte)p.Kind);V(p.ReferenceHeight);foreach(var lot in p.Lots){w.Write(lot.Occupied);w.Write(lot.GroundY);var f=VanillaPrefabCatalog.Choose(lot,g.Terrain.Profile.Seed);S(f==null?null:f.Name+f.Rotation);}}}
  foreach(bool north in new[]{false,true}){var r=g.RegionalRoads.Edge(0,0,north);S(r.Rejection);for(int i=0;i<r.X.Length;i++){w.Write(r.X[i]);w.Write(r.Z[i]);V(r.Y[i]);}}
 }
 static void Plants(int variant)
 {
  // Vegetation and columns without infrastructure exercise every ecology path
  // quickly; the structures section covers their reservations.
  var g=new AdvancedWorldGenerator(Terrain(variant,shape));var p=new IweDecorationPlanner(g);foreach(var site in sites)foreach(DecorationLayer layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground})for(int k=0;k<4;k++)foreach(var d in p.Plan(site[0]+k*900,site[1]-k*700,layer==DecorationLayer.Canopy?384:96,layer==DecorationLayer.Canopy?384:96,layer)){S(d.Id);S(d.BlockName);w.Write(d.X);w.Write(d.Z);w.Write(d.Y);}
 }
 static void Main(string[] args)
 {
  using(var sha=SHA256.Create()){using(var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write))using(w=new BinaryWriter(stream)){int variant=int.Parse(args[1]);if(args.Length>2)shape=args[2];switch(args[0]){case "fields":Fields(variant);break;case "water":Water(variant);break;case "structures":Structures(variant);break;case "plants":Plants(variant);break;default:throw new ArgumentException(args[0]);}}
   Console.WriteLine(BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant());}
 }
}
