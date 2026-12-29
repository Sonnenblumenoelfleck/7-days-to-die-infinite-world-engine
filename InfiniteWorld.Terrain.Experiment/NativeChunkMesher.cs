#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Meshes of a chunk exactly as the game builds them, for chunks the game has not loaded. The block data goes into chunk objects that belong to no
 /// world, the light processor and the mesh generator of the game do the rest: ground, block faces, decorations of blocks, water, plants, colours, light.
 /// One instance belongs to one worker. Nothing here touches loaded chunks or objects of Unity.
 /// </summary>
 public sealed class NativeChunkMesher:IChunkAccess
 {
  public const int Layers=16;
  private readonly Dictionary<ChunkCoordinate,Chunk> chunks=new Dictionary<ChunkCoordinate,Chunk>();
  private readonly ChunkCacheNeighborChunks near;private readonly ChunkCacheNeighborBlocks blocks;private readonly MeshGeneratorMC2 generator;private readonly LightProcessor light;
  /// <summary>Milliseconds of the last call: block data, light, meshes.</summary>
  public double FillMs,LightMs,MeshMs;
  public NativeChunkMesher(){near=new ChunkCacheNeighborChunks(this);blocks=new ChunkCacheNeighborBlocks(near);generator=new MeshGeneratorMC2(blocks,near);light=new LightProcessor(this);}
  /// <summary>
  /// Builds width x depth chunks. They share one border of neighbours, which are needed for hidden faces, for the ground at the seam and for light that
  /// comes in from the side; light reaches at most 15 blocks, so one border is exact.
  /// </summary>
  public Dictionary<ChunkCoordinate,VoxelMesh[]> Build(ChunkCoordinate first,int width,int depth,Func<ChunkCoordinate,StaticBlockSnapshot> read,CancellationToken token,Func<ChunkCoordinate,bool> wanted=null)
  {
   var result=new Dictionary<ChunkCoordinate,VoxelMesh[]>();var clock=System.Diagnostics.Stopwatch.StartNew();
   try
   {
    for(int z=-1;z<=depth;z++)for(int x=-1;x<=width;x++){token.ThrowIfCancellationRequested();var at=new ChunkCoordinate(first.X+x,first.Z+z);chunks.Add(at,Fill(read(at)));}
    FillMs=clock.Elapsed.TotalMilliseconds;foreach(var c in chunks.Values){token.ThrowIfCancellationRequested();light.LightChunk(c);}LightMs=clock.Elapsed.TotalMilliseconds-FillMs;
    for(int z=0;z<depth;z++)for(int x=0;x<width;x++){token.ThrowIfCancellationRequested();var at=new ChunkCoordinate(first.X+x,first.Z+z);if(wanted==null||wanted(at))result.Add(at,Mesh(at,token));}
    MeshMs=clock.Elapsed.TotalMilliseconds-FillMs-LightMs;return result;
   }
   finally{near.Clear();blocks.Clear();foreach(var c in chunks.Values)c.Cleanup();chunks.Clear();}
  }
  /// <summary>The same with chunks that already exist, for comparisons.</summary>
  public static VoxelMesh[] Mesh(Func<int,int,Chunk> chunk,MeshGeneratorMC2 generator,ChunkCacheNeighborChunks near,CancellationToken token)
  {
   var center=chunk(0,0);for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)near[x,z]=chunk(x,z);
   var meshes=new VoxelMesh[MeshDescription.meshes.Length];for(int i=0;i<meshes.Length;i++)meshes[i]=VoxelMesh.Create(i,MeshDescription.meshes[i].meshType,0);
   for(int layer=0;layer<Layers;layer++)
   {
    token.ThrowIfCancellationRequested();if(generator.IsLayerEmpty(layer))continue;
    generator.CreateMesh(new Vector3i(center.X<<4,0,center.Z<<4),UnityEngine.Vector3.zero,new Vector3i(0,layer*16,0),new Vector3i(15,layer*16+15,15),meshes,true,false);
   }
   for(int i=0;i<meshes.Length;i++){var m=meshes[i];m.Finished();if(m.m_Uvs.Count>0&&m.m_Normals.Count>0&&m.m_Tangents.Count==0)Utils.CalculateMeshTangents(m,i==5);}
   return meshes;
  }
  private VoxelMesh[] Mesh(ChunkCoordinate at,CancellationToken token){return Mesh((x,z)=>chunks[new ChunkCoordinate(at.X+x,at.Z+z)],generator,near,token);}
  /// <summary>Block data of a snapshot in the class of the game. The chunk is in no cache, has no entities and is never saved.</summary>
  public static Chunk Fill(StaticBlockSnapshot s)
  {
   var c=new Chunk(checked((int)s.Chunk.X),checked((int)s.Chunk.Z));var blocks=s.Blocks;
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)
   {
    int top=0,column=(z*16+x)*256,end=255;c.SetBiomeId(x,z,s.Biomes[z*16+x]);while(end>0&&blocks[column+end].Raw==0&&blocks[column+end].WaterMass==0&&blocks[column+end].Density==MarchingCubes.DensityAir)end--;
    for(int y=0;y<=end;y++)
    {
     var v=blocks[column+y];if(v.Raw!=0){var b=new BlockValue{rawData=v.Raw,damage=v.Damage};c.SetBlockRaw(x,y,z,b);if(b.isTerrain)top=y;}
     if(v.Density!=MarchingCubes.DensityAir)c.SetDensity(x,y,z,v.Density);if(v.Textures!=0)c.SetTextureFull(x,y,z,v.Textures,0);if(v.WaterMass>0)c.SetWaterRaw(x,y,z,new WaterValue(v.WaterMass));
    }
    // Every column of an IWE world carries this bit: its materials are the blocks, not the picture of a finite world.
    c.SetTerrainHeight(x,z,(byte)top);c.SetTopSoilBroken(x,z);
   }
   // OnDecorated notes which layers are uniform; the mesh generator skips those.
   // The blue vertex colour carries the stability of a block; standing blocks have 14 or 15 of 15.
   c.RecalcHeights();c.chnStability.Clear(15);c.OnDecorated();c.RefreshSunlight();return c;
  }
  private Chunk Find(int x,int z){Chunk c;return chunks.TryGetValue(new ChunkCoordinate(x,z),out c)?c:null;}
  IChunk IChunkAccess.GetChunkSync(int x,int z){return Find(x,z);}
  IChunk IChunkAccess.GetChunkSync(int x,int y,int z){return Find(x,z);}
  IChunk IChunkAccess.GetChunkSync(long key){return Find(WorldChunkCache.extractX(key),WorldChunkCache.extractZ(key));}
  IChunk IChunkAccess.GetChunkSync(Vector2i at){return Find(at.x,at.y);}
  IChunk IChunkAccess.GetChunkSync(PropRef prop){return Find(prop.ChunkPos.x,prop.ChunkPos.y);}
  IChunk IChunkAccess.GetChunkSync(BlockValueRef block){return Find(block.BlockPosition.x>>4,block.BlockPosition.z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(int x,int z){return Find(x>>4,z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(int x,int y,int z){return Find(x>>4,z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(Vector3i at){return Find(at.x>>4,at.z>>4);}
  bool IChunkAccess.GetChunkFromWorldPos(int x,int z,ref IChunk c){c=Find(x>>4,z>>4);return c!=null;}
  bool IChunkAccess.GetChunkFromWorldPos(Vector3i at,ref IChunk c){c=Find(at.x>>4,at.z>>4);return c!=null;}
 }
}
#endif
