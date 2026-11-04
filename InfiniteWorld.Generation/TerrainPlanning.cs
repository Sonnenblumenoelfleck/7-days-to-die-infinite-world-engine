using System;
using System.Diagnostics;
using System.Threading.Tasks;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public interface ITerrainGenerator {string Version{get;} byte Height(long x,long z,long seed);}
 public interface IBiomeGenerator {string Version{get;} byte Biome(long x,long z,long seed);}
 public interface IWorldFeaturePlanner {string Version{get;} byte Features(long x,long z,long seed);}
 public sealed class HeightTerrainGenerator : ITerrainGenerator
 {public string Version{get{return "height-fixture-v1";}}public byte Height(long x,long z,long seed){return BoundaryHeightFixture.Height(x,z,seed);}}
 public sealed class ClimateBiomeGenerator : IBiomeGenerator
 {
  public string Version{get{return "climate-cells-v1";}}
  // Symbolic planning IDs, never assumed to equal native BiomeDefinition IDs.
  public byte Biome(long x,long z,long seed){unchecked{ulong h=(ulong)CoordinateConverter.FloorDivide(x,4096)*0x9e3779b97f4a7c15UL ^ (ulong)CoordinateConverter.FloorDivide(z,4096)*0xbf58476d1ce4e5b9UL ^ (ulong)seed;h^=h>>31;return (byte)(1+h%2);}}
 }
 public sealed class GlobalFeaturePlanner : IWorldFeaturePlanner
 {
  public string Version{get{return "reserved-grid-v1";}}
  // Reserved connected corridors only: no claim to generated roads, rivers or cities.
  public byte Features(long x,long z,long seed){int phase=(int)((ulong)seed&1023);return (byte)(((CoordinateConverter.PositiveRemainder(x,1024)+phase)%1024<4||(CoordinateConverter.PositiveRemainder(z,1024)+phase)%1024<4)?1:0);}
 }
 public sealed class TerrainPlanGenerator : IWorldGenerator
 {
  private readonly WorldConfiguration config;private readonly CoordinateConverter coordinates;
  private readonly ITerrainGenerator terrain;private readonly IBiomeGenerator biome;private readonly IWorldFeaturePlanner features;private readonly Action<string> metric;
  public string Version{get{return "terrain-plan-v1/"+terrain.Version+"/"+biome.Version+"/"+features.Version;}}
  public TerrainPlanGenerator(WorldConfiguration config,ITerrainGenerator terrain=null,IBiomeGenerator biome=null,IWorldFeaturePlanner features=null,Action<string> metric=null)
  {this.config=config??throw new ArgumentNullException("config");if(config.RegionSize>512)throw new ArgumentException("Plan regions are limited to 512 blocks.");coordinates=new CoordinateConverter(config);this.terrain=terrain??new HeightTerrainGenerator();this.biome=biome??new ClimateBiomeGenerator();this.features=features??new GlobalFeaturePlanner();this.metric=metric;}
  public Task<WorldRegion> GenerateAsync(RegionCoordinate region,long seed)
  {
   var timer=Stopwatch.StartNew();var origin=coordinates.FromRegion(region,0,0);int edge=config.RegionSize+1,count=checked(edge*edge);var payload=new byte[checked(8+count*3)];payload[0]=73;payload[1]=87;payload[2]=84;payload[3]=49;payload[4]=(byte)config.RegionSize;payload[5]=(byte)(config.RegionSize>>8);
   for(int z=0;z<edge;z++)for(int x=0;x<edge;x++){long gx=checked(origin.X+x),gz=checked(origin.Z+z);int i=z*edge+x;payload[8+i]=terrain.Height(gx,gz,seed);payload[8+count+i]=biome.Biome(gx,gz,seed);payload[8+count*2+i]=features.Features(gx,gz,seed);}
   timer.Stop();if(metric!=null)try{metric("GENERATION_LOGICAL logicalTerrainMs="+timer.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" bytes="+payload.Length);}catch{}
   return Task.FromResult(new WorldRegion(region,seed,Version,payload));
  }
 }
 public sealed class TimedGenerationPersistence : IWorldPersistenceProvider
 {
  private readonly IWorldPersistenceProvider inner;private readonly Action<string> metric;
  public TimedGenerationPersistence(IWorldPersistenceProvider inner,Action<string> metric){this.inner=inner??throw new ArgumentNullException("inner");this.metric=metric;}
  public Task<WorldRegion> LoadAsync(RegionCoordinate region){return inner.LoadAsync(region);}
  public async Task SaveAsync(WorldRegion region){var timer=Stopwatch.StartNew();await inner.SaveAsync(region).ConfigureAwait(false);if(metric!=null)try{metric("GENERATION_PLAN_SAVE generationPersistMs="+timer.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));}catch{}}
 }
}
