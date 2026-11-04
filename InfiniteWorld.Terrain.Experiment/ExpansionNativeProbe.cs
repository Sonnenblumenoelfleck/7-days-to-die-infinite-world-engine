using System;
using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Explicit offline test only. Never requests chunks on behalf of real players.</summary>
 public sealed class ExpansionNativeProbe
 {
#if IWE_TERRAIN_SERVER
  private bool requested,finished;
#endif
  public void Update()
  {
#if IWE_TERRAIN_SERVER
   if(finished||Environment.GetEnvironmentVariable("IWE_EXPANSION_PROBE")!="1")return;
   var world=GameManager.Instance.World;if(world==null)return;
   var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;
   if(provider==null||provider.levelName!=CoherentTerrainMod.WorldName||!CoherentTerrainMod.HasTargetBindings)return;
   if(!requested){for(int z=-2;z<=2;z++)for(int x=126;x<=131;x++)provider.RequestChunk(x,z);requested=true;GameLog.Info("EXPANSION_REQUEST nativeChunks=30 source=offline-probe playerAdmission=closed");return;}
   var a=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(128,0));var b=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(129,0));
   if(a==null||b==null||a.NeedsDecoration||b.NeedsDecoration)return;
   if(object.ReferenceEquals(a,b)||a.X!=128||a.Z!=0||b.X!=129||b.Z!=0)throw new InvalidOperationException("Outside native chunk identity collision.");
   var source=CoherentTerrainMod.Source;var sample=source.Sample(2049,1);
   if(a.GetTerrainHeight(1,1)!=sample.HeightByte||b.GetTerrainHeight(1,1)!=source.Sample(2065,1).HeightByte||a.GetBiomeId(1,1)!=provider.m_BiomeProvider.GetBiomeAt(2049,1).m_Id)throw new InvalidOperationException("Outside terrain or biome differs from coherent source.");
   if(a.GetBlock(2,20,1).isair||b.GetBlock(1,20,1).isair)throw new InvalidOperationException("Outside reference terrain is empty.");
   bool restored=a.GetBlock(1,20,1).isair;
   var random=Utils.RandomFromSeedOnPos(a.X,a.Z,world.Seed);
   try{provider.generateTerrain(world,a,random,new Vector3i(2063,0,8),new Vector3i(1,256,1),false,true);}finally{GameRandomManager.Instance.FreeGameRandom(random);}
   if(a.GetTerrainHeight(15,8)!=source.Sample(2063,8).HeightByte)throw new InvalidOperationException("Outside rebuild returned a different height.");
   a.SetBlockRaw(1,20,1,BlockValue.Air);a.SetDensity(1,20,1,MarchingCubes.DensityAir);a.isModified=true;provider.SaveAll();finished=true;
   GameLog.Info("EXPANSION_NATIVE_PROBE chunkA=128,0 chunkB=129,0 blockX=2049 bootstrapMaxExclusive=2048 heights=true biomes=true identity=true rebuild=true marker="+(restored?"restored":"created")+" playerAdmission=closed renderingTested=false");
#endif
  }
 }
}
