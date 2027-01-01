using System;using System.Globalization;using System.IO;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// How much the caches of the distant view may take, in bytes. They follow the computer: not everybody has the memory and the disk of the one this was
 /// written for. Everything kept here can be made again, so a small limit costs time and never anything else.
 /// </summary>
 public sealed class CacheLimits
 {
  private const long Mega=1048576;
  /// <summary>Arrays for meshes that wait to be used again; landscape tiles kept in memory; files of near meshes, landscape tiles and block lists.</summary>
  public readonly long Arrays,TileMemory,Meshes,Tiles,Blocks;
  /// <summary>memory and freeDisk in bytes, 0 if unknown. wanted: IWE_LOD_DISK_CACHE_MB, all files together, or null.</summary>
  public CacheLimits(long memory,long freeDisk,string wanted=null)
  {
   Arrays=memory<=0?64*Mega:Clamp(memory/256,16*Mega,128*Mega);TileMemory=memory<=0?160*Mega:Clamp(memory/32,48*Mega,160*Mega);long disk=1024*Mega,n;
   if(wanted!=null&&long.TryParse(wanted,NumberStyles.None,CultureInfo.InvariantCulture,out n))disk=Clamp(n,128,16384)*Mega;
   // Never more than a tenth of what is free, so that the game can still save.
   if(freeDisk>0)disk=Math.Min(disk,Math.Max(64*Mega,freeDisk/10));Meshes=disk/2;Tiles=disk/4;Blocks=disk/4;
  }
  private static long Clamp(long v,long low,long high){return Math.Max(low,Math.Min(high,v));}
  private static volatile CacheLimits current=new CacheLimits(0,0);public static CacheLimits Current{get{return current;}}
  /// <summary>Once per world, before the caches open. Free space counts what the caches hold already as used.</summary>
  public static void Measure(long memory,string folder)
  {
   long free=0;try{free=new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace;}catch(Exception e)when(e is IOException||e is ArgumentException||e is UnauthorizedAccessException||e is NotSupportedException){}
   current=new CacheLimits(memory,free,Environment.GetEnvironmentVariable("IWE_LOD_DISK_CACHE_MB"));
  }
  public override string ToString(){return "cacheLimitsMb=arrays:"+Arrays/Mega+",tileMemory:"+TileMemory/Mega+",meshFiles:"+Meshes/Mega+",tileFiles:"+Tiles/Mega+",blockFiles:"+Blocks/Mega;}
 }
}
