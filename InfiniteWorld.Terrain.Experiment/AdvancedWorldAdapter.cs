using System;using System.IO;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 public static class AdvancedWorldAdapter
 {
  public static AdvancedWorldGenerator Source{get;private set;}
  public static bool Enabled{get{return Source!=null;}}
  [ThreadStatic]private static long lastX,lastZ;[ThreadStatic]private static AdvancedColumn column;[ThreadStatic]private static AdvancedWorldGenerator columnSource;
  private static long writes,plans,planTicks;
  // Ground of the chunk this thread is generating, complete before its first block is written.
  // A planning error therefore leaves no half-written chunk, and equal columns are planned once.
  private sealed class ChunkGround{public AdvancedWorldGenerator Source;public int X,Z;public readonly TerrainSample[] Samples=new TerrainSample[256];public readonly AdvancedColumn[] Columns=new AdvancedColumn[256];}
  [ThreadStatic]private static ChunkGround ground;
  public static TerrainSample[] BeginChunk(int chunkX,int chunkZ)
  {
   ground=null;var source=Source;if(source==null)return null;var next=new ChunkGround{Source=source,X=chunkX,Z=chunkZ};
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)
   {
    long gx=chunkX*16L+x,gz=chunkZ*16L+z;var sample=source.Sample(gx,gz);var planned=source.Column(gx,gz);
    if(!(sample.Height>=0&&sample.Height<=255)||planned==null||planned.Height<0||planned.Height>255)throw new InvalidDataException("Implausible terrain plan at "+gx+","+gz);
    next.Samples[z*16+x]=sample;next.Columns[z*16+x]=planned;
   }
   Interlocked.Add(ref plans,256);ground=next;return next.Samples;
  }
  public static void EndChunk(){ground=null;}
  private static int Planned(long x,long z){var g=ground;if(g==null||!object.ReferenceEquals(g.Source,Source))return -1;long dx=x-g.X*16L,dz=z-g.Z*16L;return dx<0||dx>15||dz<0||dz>15?-1:(int)(dz*16+dx);}
  internal static bool PlannedSample(long x,long z,out TerrainSample sample){int i=Planned(x,z);sample=i<0?default(TerrainSample):ground.Samples[i];return i>=0;}
  public static AdvancedColumn Column(long x,long z){int known=Planned(x,z);if(known>=0)return ground.Columns[known];var source=Source;if(source==null)throw new InvalidOperationException("Advanced world source is not installed.");if(column==null||!object.ReferenceEquals(columnSource,source)||x!=lastX||z!=lastZ){long start=System.Diagnostics.Stopwatch.GetTimestamp();column=source.Column(x,z);columnSource=source;Interlocked.Increment(ref plans);Interlocked.Add(ref planTicks,System.Diagnostics.Stopwatch.GetTimestamp()-start);lastX=x;lastZ=z;}return column;}
  public static void Install(string root,IweWorldDefinition definition,CoherentTerrainProvider terrain)
  {
   string marker=Path.Combine(root,".iwe-advanced-profile");bool enabled=Environment.GetEnvironmentVariable("IWE_ADVANCED_WORLD")=="1";if(File.Exists(marker)!=enabled)throw new InvalidOperationException("M8 marker/activation mismatch; never apply materials to an older world.");if(!enabled)return;
   if(definition==null||RuntimeGuard.Current.Build!=10||Environment.GetEnvironmentVariable("IWE_INFINITE_WORLD")!="1")throw new InvalidOperationException("M8 requires independent b10 infinite-world test mode.");
   bool features=Environment.GetEnvironmentVariable("IWE_WORLD_FEATURES")=="1";int density=AdvancedWorldProfile.CityDensity(File.ReadAllText(marker));var settings=RegionalWorldSettings.FromProfile(File.ReadAllText(marker));string canonical=AdvancedWorldProfile.Canonical(terrain.Profile,features,density,settings);if(File.ReadAllText(marker)!=canonical||File.ReadAllText(Path.Combine(root,"runtime/Data/Worlds",definition.Name,".iwe-advanced-profile"))!=canonical)throw new InvalidOperationException("M8 generator implementation/profile mismatch; new world required.");
   string user=Path.Combine(root,"userdata"),saved=Path.Combine(user,"IWE/advanced-profile.lock");
   if(!File.Exists(saved)&&(Directory.GetFiles(user,"*.7rg",SearchOption.AllDirectories).Length>0||Directory.GetFiles(user,"*.sqlite",SearchOption.AllDirectories).Length>0))throw new InvalidOperationException("Existing non-M8 save detected; migration prohibited.");
   string locked=canonical+"world="+definition.Id+"\n";if(File.Exists(saved)&&File.ReadAllText(saved)!=locked)throw new InvalidOperationException("Saved M8 world identity/profile differs.");Directory.CreateDirectory(Path.GetDirectoryName(saved));if(!File.Exists(saved))AtomicFile.WriteText(saved,locked);Source=new AdvancedWorldGenerator(terrain,features,density,settings,Path.Combine(root,"runtime/Data/Worlds",definition.Name,"IWE-Planning"));
   StandaloneWorldIntegration.GeneratorFactory=config=>new TerrainPlanGenerator(config,new AdvancedHeightGenerator(Source),new AdvancedBiomeGenerator(Source));GameLog.Info("M8_ARMED version="+AdvancedWorldProfile.Version+" fingerprint="+AdvancedWorldProfile.Fingerprint(terrain.Profile,features,density,settings)+" existingChunksUntouched=true");
  }
  public static BlockValue[] ResolveBlocks(){var result=new BlockValue[AdvancedWorldGenerator.BlockNames.Length];for(int i=0;i<result.Length;i++){result[i]=Block.GetBlockValue(AdvancedWorldGenerator.BlockNames[i],false);if(result[i].isair||!result[i].Block.shape.IsTerrain())throw new InvalidOperationException("Missing verified b10 terrain block: "+AdvancedWorldGenerator.BlockNames[i]);}if(result[(int)GroundMaterial.Sand].Block.blockMaterial.id!="Msand")throw new InvalidOperationException("Native sand material differs from verified b10 definition.");return result;}
  public static void Write(Chunk chunk,int x,int y,int z,BlockValue original,BlockValue[] blocks)
  {if(original.isair||!original.Block.shape.IsTerrain())return;var c=Column(checked(chunk.X*16+x),checked(chunk.Z*16+z));if(y<0||y>c.Height)return;chunk.SetBlockRaw(x,y,z,blocks[(int)c.At(y)]);
   // b10 MeshGeneratorMC2 copies IsTopSoil into BuildVertex.bTopSoil.
   // VoxelMeshTerrain.GetColorForTexId then ignores the actual block texture
   // and selects the finite world's splatmap. IWE columns have authoritative
   // block materials instead. Set the SAME persistent column bit used by
   // native prefab placement/block changes, before the first mesh is built.
   // This is generation/reset only; loaded saves and vanilla worlds are untouched.
   if(y==c.Height)chunk.SetTopSoilBroken(x,z);
   Interlocked.Increment(ref writes);}
  public static void Report(){if(Enabled)GameLog.Info("M8_MATERIAL_METRIC terrainBlockWrites="+Interlocked.Read(ref writes)+" columnPlans="+Interlocked.Read(ref plans)+" materialPlanMs="+(Interlocked.Read(ref planTicks)*1000.0/System.Diagnostics.Stopwatch.Frequency).ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" hydrologyInstalled="+(Source.Hydrology!=null)+" roadsInstalled="+Source.Features+" originalPrefabAdapterEnabled="+Source.Features+" registeredVanillaPoiCount=NotInstrumented");}
 }
}
