using System;using System.IO;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 public static class AdvancedWorldAdapter
 {
  public static AdvancedWorldGenerator Source{get;private set;}
  public static bool Enabled{get{return Source!=null;}}
  [ThreadStatic]private static long lastX,lastZ;[ThreadStatic]private static AdvancedColumn column;
  private static long writes,plans,planTicks;
  public static AdvancedColumn Column(long x,long z){if(column==null||x!=lastX||z!=lastZ){long start=System.Diagnostics.Stopwatch.GetTimestamp();column=Source.Column(x,z);Interlocked.Increment(ref plans);Interlocked.Add(ref planTicks,System.Diagnostics.Stopwatch.GetTimestamp()-start);lastX=x;lastZ=z;}return column;}
  public static void Install(string root,IweWorldDefinition definition,CoherentTerrainProvider terrain)
  {
   string marker=Path.Combine(root,".iwe-advanced-profile");bool enabled=Environment.GetEnvironmentVariable("IWE_ADVANCED_WORLD")=="1";if(File.Exists(marker)!=enabled)throw new InvalidOperationException("M8 marker/activation mismatch; never apply materials to an older world.");if(!enabled)return;
   if(definition==null||RuntimeGuard.Current.Build!=10||Environment.GetEnvironmentVariable("IWE_INFINITE_WORLD")!="1")throw new InvalidOperationException("M8 requires independent b10 infinite-world test mode.");
   string canonical=AdvancedWorldProfile.Canonical(terrain.Profile);if(File.ReadAllText(marker)!=canonical||File.ReadAllText(Path.Combine(root,"runtime/Data/Worlds",definition.Name,".iwe-advanced-profile"))!=canonical)throw new InvalidOperationException("M8 generator implementation/profile mismatch; new world required.");
   string user=Path.Combine(root,"userdata"),saved=Path.Combine(user,"IWE/advanced-profile.lock");
   if(!File.Exists(saved)&&(Directory.GetFiles(user,"*.7rg",SearchOption.AllDirectories).Length>0||Directory.GetFiles(user,"*.sqlite",SearchOption.AllDirectories).Length>0))throw new InvalidOperationException("Existing non-M8 save detected; migration prohibited.");
   string locked=canonical+"world="+definition.Id+"\n";if(File.Exists(saved)&&File.ReadAllText(saved)!=locked)throw new InvalidOperationException("Saved M8 world identity/profile differs.");Directory.CreateDirectory(Path.GetDirectoryName(saved));if(!File.Exists(saved))File.WriteAllText(saved,locked);Source=new AdvancedWorldGenerator(terrain);
   StandaloneWorldIntegration.GeneratorFactory=config=>new TerrainPlanGenerator(config,new CoherentHeightGenerator(terrain),new AdvancedBiomeGenerator(Source));GameLog.Info("M8_ARMED version="+AdvancedWorldProfile.Version+" fingerprint="+AdvancedWorldProfile.Fingerprint(terrain.Profile)+" existingChunksUntouched=true");
  }
  public static BlockValue[] ResolveBlocks(){var result=new BlockValue[AdvancedWorldGenerator.BlockNames.Length];for(int i=0;i<result.Length;i++){result[i]=Block.GetBlockValue(AdvancedWorldGenerator.BlockNames[i],false);if(result[i].isair||!result[i].Block.shape.IsTerrain())throw new InvalidOperationException("Missing verified b10 terrain block: "+AdvancedWorldGenerator.BlockNames[i]);}if(result[(int)GroundMaterial.Sand].Block.blockMaterial.id!="Msand")throw new InvalidOperationException("Native sand material differs from verified b10 definition.");return result;}
  public static void Write(Chunk chunk,int x,int y,int z,BlockValue original,BlockValue[] blocks)
  {if(original.isair||!original.Block.shape.IsTerrain())return;var c=Column(checked(chunk.X*16+x),checked(chunk.Z*16+z));if(y<0||y>c.Height)return;chunk.SetBlockRaw(x,y,z,blocks[(int)c.At(y)]);Interlocked.Increment(ref writes);}
  public static void Report(){if(Enabled)GameLog.Info("M8_MATERIAL_METRIC terrainBlockWrites="+Interlocked.Read(ref writes)+" columnPlans="+Interlocked.Read(ref plans)+" materialPlanMs="+(Interlocked.Read(ref planTicks)*1000.0/System.Diagnostics.Stopwatch.Frequency).ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" hydrologyInstalled=false roadsInstalled=false poisInstalled=false");}
 }
}
