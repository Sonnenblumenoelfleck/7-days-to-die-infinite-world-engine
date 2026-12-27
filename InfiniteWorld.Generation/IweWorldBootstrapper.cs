using System;using System.IO;using System.IO.Compression;using System.Text;using System.Globalization;using System.Security.Cryptography;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct BootstrapSpawn {public int X,Y,Z;public float Slope;}
 public static class IweWorldBootstrapper
 {
  public static BootstrapSpawn FindSpawn(CoherentTerrainProvider source,Func<long,long,bool> reserved=null)
  {
   int half=(int)source.Profile.MaxX;
   for(int z=-half+256;z<half-256;z+=16)for(int x=-half+256;x<half-256;x+=16)
   {
    var s=source.Sample(x,z);if(s.Biome!=ClimateBiome.Forest||s.Height<60||s.Landscape==LandscapeKind.Gorge||s.Landscape==LandscapeKind.Mountains||reserved!=null&&reserved(x,z))continue;
    float lo=s.Height,hi=s.Height;for(int dz=-3;dz<=3;dz++)for(int dx=-3;dx<=3;dx++){float h=source.Sample(x+dx,z+dz).Height;lo=Math.Min(lo,h);hi=Math.Max(hi,h);}
    if(hi-lo<=.8f)return new BootstrapSpawn{X=x,Y=(int)Math.Ceiling(hi)+2,Z=z,Slope=hi-lo};
   }
   throw new InvalidOperationException("No safe spawn candidate; refuse unsafe fallback.");
  }
  public static BootstrapSpawn FindDevelopmentSpawn(AdvancedWorldGenerator source)
  {
   if(!source.Features||source.CityDensity!=100)throw new ArgumentException("Explicit development density=100 required");SettlementPlan selected=null;decimal best=decimal.MaxValue;
   for(int cz=-4;cz<=4;cz++)for(int cx=-4;cx<=4;cx++){var city=source.Settlements.Plan(cx,cz);if(!city.Accepted||city.Kind!=SettlementKind.SmallTown)continue;decimal distance=(decimal)city.X*city.X+(decimal)city.Z*city.Z;if(distance<best){best=distance;selected=city;}}
   if(selected==null)throw new InvalidOperationException("No valid development town in bounded search");int x=checked((int)selected.X),z=checked((int)selected.Z);return new BootstrapSpawn{X=x,Z=z,Y=(int)Math.Ceiling(source.Sample(x,z).Height)+2,Slope=(float)Math.Sqrt(selected.SlopeX*selected.SlopeX+selected.SlopeZ*selected.SlopeZ)};
  }
  public static void Create(string directory,IweWorldDefinition world,CoherentProfile profile,Action<int> progress=null,bool advanced=false,bool features=false,int cityDensity=65,RegionalWorldSettings settings=null)
  {
   if(world.ProfileFingerprint!=profile.Fingerprint||world.Seed!=profile.Seed||profile.MinX!= -world.Size/2||profile.MinZ!= -world.Size/2||profile.MaxX!=world.Size/2||profile.MaxZ!=world.Size/2)throw new ArgumentException("World/profile extent mismatch.");
   if(Directory.Exists(directory)||File.Exists(directory))throw new IOException("Refusing existing world.");string temporary=directory+".building-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(temporary);
   try
   {
    var watch=System.Diagnostics.Stopwatch.StartNew();var source=new CoherentTerrainProvider(profile);var advancedSource=advanced?new AdvancedWorldGenerator(source,features,cityDensity,settings,Path.Combine(temporary,"IWE-Planning")):null;
    if(settings!=null&&settings.Traders!=null&&settings.Traders.Starter&&(advancedSource==null||advancedSource.RuralPois==null||advancedSource.RuralPois.Traders.Starter==null))throw new InvalidDataException("No reachable place for a trader within "+(TraderPlanner.StarterCells+1)*TraderPlanner.Cell+" blocks of the start. Choose another seed or create the world without the starter trader. Nothing was created.");
    var spawn=features&&cityDensity==100?FindDevelopmentSpawn(advancedSource):FindSpawn(source,source.Natural!=null&&advancedSource!=null&&advancedSource.Hydrology!=null?(x,z)=>advancedSource.Hydrology.Sample(x,z).Weight>0:(Func<long,long,bool>)null);if(features)spawn.Y=(int)Math.Ceiling(advancedSource.Sample(spawn.X,spawn.Z).Height)+2;int size=world.Size;var distribution=new long[5];var landscapes=new long[6];
    using(var raw=new BinaryWriter(new BufferedStream(File.Create(Path.Combine(temporary,"dtm.raw")))))
    using(var biome=new BinaryWriter(new BufferedStream(File.Create(Path.Combine(temporary,"biomes.rgba")))))
    {
     byte[][] colors={new byte[]{0,64,0,255},new byte[]{255,228,119,255},new byte[]{255,255,255,255},new byte[]{186,0,255,255},new byte[]{186,0,255,255}};
     if(advanced)colors[3]=new byte[]{255,168,0,255};
     for(int z=0;z<size;z++){for(int x=0;x<size;x++){var s=advanced?advancedSource.Sample(x-size/2,z-size/2):source.Sample(x-size/2,z-size/2);raw.Write((ushort)(s.Height*257f));int id=advanced?(int)advancedSource.Biome(x-size/2,z-size/2):(int)s.Biome;biome.Write(colors[id]);distribution[id]++;landscapes[(int)s.Landscape]++;}if(progress!=null&&z%128==0)progress(z*100/size);}
    }
    // PNG scanlines are top-down; Unity's Texture2D pixels and native grids are bottom-up.
    using(var input=File.OpenRead(Path.Combine(temporary,"biomes.rgba")))Png.Write(Path.Combine(temporary,"biomes.png"),size,size,row=>{var b=new byte[size*4];input.Position=(long)(size-1-row)*b.Length;int n=0;while(n<b.Length){int got=input.Read(b,n,b.Length-n);if(got==0)throw new EndOfStreamException();n+=got;}return b;});
    File.Delete(Path.Combine(temporary,"biomes.rgba"));
    foreach(string name in new[]{"splat1.png","splat2.png","splat3.png","splat4.png"})Png.Write(Path.Combine(temporary,name),size,size,row=>new byte[size*4]);
    // Native border remains explicit; no radiated biome or copied radiation raster.
    Png.Write(Path.Combine(temporary,"radiation.png"),128,128,row=>{var b=new byte[128*4];for(int x=0;x<128;x++){bool edge=x<4||x>=124||row<4||row>=124;b[x*4]=(byte)(edge?255:0);b[x*4+3]=255;}return b;});
    File.WriteAllText(Path.Combine(temporary,"map_info.xml"),"<MapInfo><property name=\"Name\" value=\""+world.Name+"\"/><property name=\"Modes\" value=\"Survival,SurvivalSP,SurvivalMP,Creative\"/><property name=\"HeightMapSize\" value=\""+size+","+size+"\"/><property name=\"Scale\" value=\"1\"/><property name=\"FixedWaterLevel\" value=\"false\"/><property name=\"RandomGeneratedWorld\" value=\"false\"/></MapInfo>\n");
    File.WriteAllText(Path.Combine(temporary,"prefabs.xml"),"<prefabs/>\n");File.WriteAllText(Path.Combine(temporary,"water_info.xml"),"<WaterSources/>\n");
    File.WriteAllText(Path.Combine(temporary,"spawnpoints.xml"),string.Format(CultureInfo.InvariantCulture,"<spawnpoints><spawnpoint position=\"{0},{1},{2}\" rotation=\"0,0,0\"/></spawnpoints>\n",spawn.X,spawn.Y,spawn.Z));
    File.WriteAllText(Path.Combine(temporary,".iwe-world"),world.Canonical);File.WriteAllText(Path.Combine(temporary,".iwe-coherent-profile"),profile.Canonical);
    if(advanced)File.WriteAllText(Path.Combine(temporary,".iwe-advanced-profile"),AdvancedWorldProfile.Canonical(profile,features,cityDensity,settings));
    File.WriteAllText(Path.Combine(temporary,"distribution.txt"),"biomes="+string.Join(",",distribution)+"\nlandscapes="+string.Join(",",landscapes)+"\n");
    File.WriteAllText(Path.Combine(temporary,"bootstrap-stats.txt"),"generationMs="+watch.Elapsed.TotalMilliseconds.ToString("F3",CultureInfo.InvariantCulture)+"\npixels="+((long)size*size).ToString(CultureInfo.InvariantCulture)+"\n");
    using(var hashes=new StreamWriter(Path.Combine(temporary,"IWE-SOURCE-SHA256")))foreach(string file in Directory.GetFiles(temporary)){if(Path.GetFileName(file)=="IWE-SOURCE-SHA256")continue;using(var sha=SHA256.Create())using(var stream=File.OpenRead(file))hashes.WriteLine(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()+"  "+Path.GetFileName(file));}
    Directory.Move(temporary,directory);if(progress!=null)progress(100);
   }catch{if(Directory.Exists(temporary))Directory.Delete(temporary,true);throw;}
  }
 }
 internal static class Png
 {
  private static uint Crc(byte[] b){uint c=0xffffffff;foreach(byte v in b){c^=v;for(int i=0;i<8;i++)c=(c&1)!=0?0xedb88320^(c>>1):c>>1;}return ~c;}
  private static void U32(Stream s,uint n){s.WriteByte((byte)(n>>24));s.WriteByte((byte)(n>>16));s.WriteByte((byte)(n>>8));s.WriteByte((byte)n);}
  private static void Chunk(Stream s,string name,byte[] data){var type=Encoding.ASCII.GetBytes(name);U32(s,(uint)data.Length);s.Write(type,0,4);s.Write(data,0,data.Length);var both=new byte[4+data.Length];Buffer.BlockCopy(type,0,both,0,4);Buffer.BlockCopy(data,0,both,4,data.Length);U32(s,Crc(both));}
  public static void Write(string path,int width,int height,Func<int,byte[]> row)
  {
   string zip=path+".z";uint a=1,b=0;
   using(var compressed=File.Create(zip))
   {compressed.WriteByte(0x78);compressed.WriteByte(0x9c);using(var deflate=new DeflateStream(compressed,CompressionMode.Compress,true))for(int y=0;y<height;y++){var pixels=row(y);if(pixels.Length!=width*4)throw new InvalidDataException();deflate.WriteByte(0);b=(b+a)%65521;foreach(byte v in pixels){a=(a+v)%65521;b=(b+a)%65521;}deflate.Write(pixels,0,pixels.Length);}U32(compressed,(b<<16)|a);}
   using(var output=File.Create(path)){var signature=new byte[]{137,80,78,71,13,10,26,10};output.Write(signature,0,8);using(var h=new MemoryStream()){U32(h,(uint)width);U32(h,(uint)height);h.Write(new byte[]{8,6,0,0,0},0,5);Chunk(output,"IHDR",h.ToArray());}using(var input=File.OpenRead(zip)){var block=new byte[65536];int read;while((read=input.Read(block,0,block.Length))>0){var data=new byte[read];Buffer.BlockCopy(block,0,data,0,read);Chunk(output,"IDAT",data);}}Chunk(output,"IEND",new byte[0]);}File.Delete(zip);
  }
 }
}
