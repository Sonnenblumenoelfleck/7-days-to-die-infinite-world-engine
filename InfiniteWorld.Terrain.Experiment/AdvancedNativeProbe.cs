using System;using System.Collections.Generic;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Explicit offline fixture, native chunks and persistence. Never fabricates a player or gameplay result.
 public sealed class AdvancedNativeProbe
 {
  private readonly List<ChunkCoordinate> sites=new List<ChunkCoordinate>();private int index;private bool done;private bool renderChecked;
  public AdvancedNativeProbe(){var found=new bool[4];for(int z=-8192;z<=8192&&sites.Count<4;z+=128)for(int x=-8192;x<=8192&&sites.Count<4;x+=128){var c=AdvancedWorldAdapter.Source.Column(x+8,z+8);int b=(int)c.Biome;if(!found[b]&&c.Slope<.6){found[b]=true;sites.Add(new ChunkCoordinate(x/16,z/16));}}if(sites.Count!=4)throw new InvalidOperationException("M8 probe did not find all four biome fixtures.");bool ore=false;for(int z=-2048;z<=2048&&!ore;z+=16)for(int x=-2048;x<=2048&&!ore;x+=16){var c=AdvancedWorldAdapter.Source.Column(x+8,z+8);for(int y=3;y<c.Height-12;y++)if(c.At(y)>=GroundMaterial.Iron){sites.Add(new ChunkCoordinate(x/16,z/16));ore=true;break;}}if(!ore)throw new InvalidOperationException("M8 ore fixture not found.");}
  public void Before(IweInfiniteWorld model){if(index<sites.Count)model.SetActor("m8-native-probe",new WorldPosition(sites[index].X*16,sites[index].Z*16));}
  public void After(IweInfiniteWorld model,World world,ChunkProviderGenerateWorldFromRaw provider)
  {
   if(done)return;if(index==sites.Count){done=true;model.RemoveActor("m8-native-probe");GameLog.Info("M8_NATIVE_COMPLETE biomes=4 sites=5 realPlayer=false vegetationValidated=false waterValidated=false");return;}
   if(!renderChecked){var mesh=new VoxelMeshTerrain(0,0);var asphalt=Block.GetBlockValue("terrAsphalt",false);var vertex=new Transvoxel.BuildVertex();vertex.texture=VoxelMeshTerrain.EncodeTexIds(asphalt.Block.GetSideTextureId(asphalt,BlockFace.Top,0),asphalt.Block.GetSideTextureId(asphalt,BlockFace.North,0));vertex.bTopSoil=true;mesh.GetColorForTexId(ref vertex);if(vertex.color!=VoxelMeshTerrain.cColSplatMap)throw new InvalidOperationException("Native splat reproduction failed");vertex.bTopSoil=false;mesh.GetColorForTexId(ref vertex);if(vertex.color!=VoxelMeshTerrain.cColAsphalt)throw new InvalidOperationException("Native asphalt material encoding failed");renderChecked=true;GameLog.Info("PP3_NATIVE_RENDER_ENCODING topsoilTrue=bootstrapSplat topsoilFalse=nativeAsphalt pixelRenderingTested=false");}
   var site=sites[index];if(!model.NeighborhoodReady(site,2))return;var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)site.X,(int)site.Z));int bx=chunk.X*16+8,bz=chunk.Z*16+8;var column=AdvancedWorldAdapter.Source.Column(bx,bz);
   for(int y=0;y<=column.Height;y++){string expected=AdvancedWorldGenerator.BlockNames[(int)column.At(y)],actual=chunk.GetBlock(8,y,8).Block.GetBlockName();if(actual!=expected)throw new InvalidOperationException("M8 layer mismatch y="+y+" expected="+expected+" actual="+actual);}
   if(chunk.GetBiomeId(8,8)!=provider.m_BiomeProvider.GetBiomeAt(bx,bz).m_Id)throw new InvalidOperationException("M8 metadata mismatch");
   // Final chunk data is authoritative here, not a second provider-only assertion.
   string[] biomeNames={"pine_forest","desert","snow","wasteland"};
   var lodTile=new ProceduralTile(CoordinateConverter.FloorDivide((long)chunk.X*16,128),CoordinateConverter.FloorDivide((long)chunk.Z*16,128),0);
   var lod=new ProceduralLodData(AdvancedWorldAdapter.Source.Terrain,lodTile,System.Threading.CancellationToken.None,null,null,128,(x,z)=>(byte)AdvancedWorldAdapter.Source.Column(x,z).Surface,(x,z)=>AdvancedWorldAdapter.Source.Sample(x,z).Height);

   for(int z=0;z<16;z++)for(int x=0;x<16;x++){
    if(chunk.IsTopSoil(x,z))throw new InvalidOperationException("PP3 authoritative terrain still selects bootstrap splatmap before damage");
    long gx=(long)chunk.X*16+x,gz=(long)chunk.Z*16+z;var planned=AdvancedWorldAdapter.Source.Column(gx,gz);
    byte expectedId=BiomeDefinition.nameToId[biomeNames[(int)planned.Biome]],actualId=chunk.GetBiomeId(x,z);
    string actualSurface=chunk.GetBlock(x,planned.Height,z).Block.GetBlockName(),expectedSurface=AdvancedWorldGenerator.BlockNames[(int)planned.Surface];
    int lx=checked((int)(gx-lodTile.OriginX)),lz=checked((int)(gz-lodTile.OriginZ));
    string lodSurface=AdvancedWorldGenerator.BlockNames[lod.SurfaceMaterials[lz*128+lx]];
    if(actualSurface!=lodSurface||chunk.GetTerrainHeight(x,z)!=(byte)(lod.Heights[lz*129+lx]+.5f))throw new InvalidOperationException("M8 finalized native/LOD mismatch x="+gx+" z="+gz+" native="+actualSurface+" lod="+lodSurface);
    if(actualId!=expectedId||actualSurface!=expectedSurface)throw new InvalidOperationException("M8 finalized chunk mismatch x="+gx+" z="+gz+" expectedBiome="+expectedId+" actualBiome="+actualId+" expectedSurface="+expectedSurface+" actualSurface="+actualSurface);
   }
   var intensity=chunk.GetBiomeIntensity(8,8);if(intensity.biomeId0!=chunk.GetBiomeId(8,8)||intensity.intensity0!=1)throw new InvalidOperationException("Native atmosphere biome does not match actual terrain metadata");
   GameLog.Info("M8_FINAL_CHUNK_AUDIT topsoilSplatDisabled=true columns=256 nativeLodCompared=true chunk="+site.X+","+site.Z+" biomeId="+chunk.GetBiomeId(8,8)+" atmosphereBiome0="+intensity.biomeId0+" atmosphereBiome1="+intensity.biomeId1+" atmosphereWeights="+intensity.intensity0and1+" savedChunksRewritten=false");
   bool restored=chunk.GetBlock(1,20,1).isair;world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(new Vector3i(chunk.X*16+1,20,chunk.Z*16+1)),BlockValue.Air,MarchingCubes.DensityAir)});
   var random=Utils.RandomFromSeedOnPos(chunk.X,chunk.Z,world.Seed);try{provider.generateTerrain(world,chunk,random,new Vector3i(bx,0,bz),new Vector3i(1,256,1),false,true);}finally{GameRandomManager.Instance.FreeGameRandom(random);}
   for(int y=0;y<=column.Height;y++)if(chunk.GetBlock(8,y,8).Block.GetBlockName()!=AdvancedWorldGenerator.BlockNames[(int)column.At(y)])throw new InvalidOperationException("M8 partial rebuild material mismatch");if(!chunk.GetBlock(1,20,1).isair)throw new InvalidOperationException("Partial rebuild overwrote another column's player marker");provider.SaveAll();
   int plants=0,ores=0;for(int y=3;y<column.Height-12;y++)if(column.At(y)>=GroundMaterial.Iron)ores++;for(int z=0;z<16;z++)for(int x=0;x<16;x++)for(int y=chunk.GetTerrainHeight(x,z)+1;y<Math.Min(255,chunk.GetTerrainHeight(x,z)+24);y++){string name=chunk.GetBlock(x,y,z).Block.GetBlockName();if(name.StartsWith("tree",StringComparison.Ordinal)||name.StartsWith("plant",StringComparison.Ordinal))plants++;}
   GameLog.Info("M8_NATIVE_PROBE biome="+column.Biome+" chunk="+site.X+","+site.Z+" surface="+chunk.GetBlock(8,column.Height,8).Block.GetBlockName()+" layers=true metadata=true partialReset=true marker="+(restored?"restored":"created")+" oreVoxels="+ores+" observedPlantBlocks="+plants+" graphicalTested=false");index++;
  }
 }
}
