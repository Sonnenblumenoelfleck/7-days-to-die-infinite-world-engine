using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using InfiniteWorld.Bridge;
using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 public sealed class CoherentDistantAdapter : ITileArea<float[,]>
 {
  private readonly ITileArea<float[,]> original;private readonly LodTileCache cache;
  private static readonly object gate=new object();private static readonly List<CoherentDistantAdapter> adapters=new List<CoherentDistantAdapter>();
  private static long requests;
  public CoherentDistantAdapter(ITileArea<float[,]> original,UnityDistantTerrain.Config config)
  {
   this.original=original??throw new ArgumentNullException("original");
   if(config.DataSteps<=0||config.DataTileSize<=0||config.DataTileSize%config.DataSteps!=0||config.ChunkWorldSize!=config.DataTileSize)throw new InvalidOperationException("Unsupported native LOD layout.");
   cache=new LodTileCache(CoherentTerrainMod.Source,config.ChunkWorldSize,config.DataTileSize/config.DataSteps+1,config.MaxHeight,CoherentTerrainMod.Source.Profile.CacheTiles,CoherentTerrainMod.Expansion,InfiniteNativeWorldAdapter.Enabled,(x,z)=>FinalHeight(x,z));
  }
  private static float FinalHeight(long x,long z){return AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Source.Sample(x,z).Height:CoherentTerrainMod.Source.Sample(x,z).Height;}
  public TileAreaConfig Config{get{return original.Config;}}
  public float[,] this[int x,int z]{get{Interlocked.Increment(ref requests);return cache.Get(x,z,()=>original[x,z]);}}
  public float[,] this[uint key]{get{return this[TileAreaUtils.GetTileXPos(key),TileAreaUtils.GetTileZPos(key)];}}
  public void Cleanup(){cache.Clear();original.Cleanup();lock(gate)adapters.Remove(this);}
  public static void Install(Harmony harmony)
  {
   var target=typeof(UnityDistantTerrain).GetMethod("Init",BindingFlags.Public|BindingFlags.Instance);
   if(target==null||target.GetParameters().Length!=11||target.GetParameters()[7].ParameterType!=typeof(ITileArea<float[,]>))throw new InvalidOperationException("Unknown UnityDistantTerrain.Init signature.");
   RuntimeGuard.RequirePatchTarget(target);
   harmony.Patch(target,prefix:new HarmonyMethod(typeof(CoherentDistantAdapter).GetMethod("BeforeInit")));
  }
  public static void BeforeInit(UnityDistantTerrain.Config __1,ref ITileArea<float[,]> __7)
  {
   if(CoherentTerrainMod.Source==null||!CoherentTerrainMod.HasTargetBindings)return;
   var wrapped=new CoherentDistantAdapter(__7,__1);lock(gate){if(adapters.Count>=2)throw new InvalidOperationException("Unexpected LOD provider count.");adapters.Add(wrapped);}__7=wrapped;
   GameLog.Info("COHERENT_LOD_BOUND tileSize="+__1.ChunkWorldSize+" resolution="+(__1.DataTileSize/__1.DataSteps+1)+" maxHeight="+__1.MaxHeight+" source=coherent-v2");
  }
  public static void ClearCaches(){lock(gate){foreach(var a in adapters)a.cache.Clear();adapters.Clear();}}
  public static void Report()
  {lock(gate){long hits=0,misses=0,evictions=0;int count=0;double ms=0;foreach(var a in adapters){hits+=a.cache.Hits;misses+=a.cache.Misses;evictions+=a.cache.Evictions;count+=a.cache.Count;ms=Math.Max(ms,a.cache.LastBuildMilliseconds);}GameLog.Info("COHERENT_LOD_METRIC lodTileRequests="+Interlocked.Read(ref requests)+" lodCacheTiles="+count+" lodCacheHits="+hits+" lodCacheMisses="+misses+" lodCacheEvictions="+evictions+" lodLastBuildMs="+ms.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));}}
  // Headless integration probe exercises the real game interface without allocating GPU Terrain/GameObjects.
  public static void Probe()
  {
   if(Environment.GetEnvironmentVariable("IWE_M7_LOD_PROBE")=="1")ProceduralDistantRenderer.Probe();
   var cfg=new UnityDistantTerrain.Config{DataTileSize=512,DataSteps=2,MaxHeight=256};var input=new ProbeTiles();var adapter=new CoherentDistantAdapter(input,cfg);var tile=adapter[0,0];
   for(int z=0;z<=256;z+=16)for(int x=0;x<=256;x+=16)if(tile[z,x]*256!=FinalHeight(x*2,z*2))throw new InvalidOperationException("Native LOD source differs from central height.");
   if(CoherentTerrainMod.Expansion!=null){var outside=adapter[4,0];for(int z=0;z<=256;z+=16)for(int x=0;x<=256;x+=16)if(outside[z,x]*256!=FinalHeight(2048+x*2,z*2))throw new InvalidOperationException("Outside LOD mismatch.");GameLog.Info("EXPANSION_LOD_PROBE samples=289 outsideBootstrap=true gpuTested=false");}
   if(InfiniteNativeWorldAdapter.Enabled){foreach(int tx in new[]{12,-12}){var outside=adapter[tx,tx/2];for(int z=0;z<=256;z+=16)for(int x=0;x<=256;x+=16)if(outside[z,x]*256!=FinalHeight(tx*512+x*2,tx/2*512+z*2))throw new InvalidOperationException("M6 global LOD data mismatch.");}GameLog.Info("M6_LOD_DATA_PROBE samples=578 outsideBootstrap=true nativeGraphics=false");}
   if(input.Reads!=0)throw new InvalidOperationException("Interior LOD sampled vanilla source.");adapter.Cleanup();GameLog.Info("COHERENT_LOD_PROBE samples=289 vanillaInteriorReads=0 dataOnly=true renderingTested=false");
  }
  private sealed class ProbeTiles:ITileArea<float[,]>
  {public int Reads;public TileAreaConfig Config{get{return new TileAreaConfig{tileStart=new Vector2i(-6,-6),tileEnd=new Vector2i(6,6),tileSizeInWorldUnits=512};}}public float[,] this[int x,int z]{get{Reads++;return new float[257,257];}}public float[,] this[uint key]{get{return this[0,0];}}public void Cleanup(){}}
 }
}
