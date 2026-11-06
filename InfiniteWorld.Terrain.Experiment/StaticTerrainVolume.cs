#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class StaticTerrainVolume
 {
  public static VoxelSurfaceData Build(ChunkCoordinate chunk,StaticBlockSnapshot center,AdvancedWorldGenerator source,int step,CancellationToken token){var neighbors=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();neighbors.Add(chunk,center);Func<int,int,int,StaticVoxel> sample=(x,y,z)=>{var key=new ChunkCoordinate(chunk.X+CoordinateConverter.FloorDivide(x,16),chunk.Z+CoordinateConverter.FloorDivide(z,16));StaticBlockSnapshot s;if(!neighbors.TryGetValue(key,out s)){s=StaticBlockSource.Read(key,source,token);neighbors.Add(key,s);}return s.At((int)CoordinateConverter.PositiveRemainder(x,16),y,(int)CoordinateConverter.PositiveRemainder(z,16));};return VoxelSurface.Extract((x,y,z)=>{var v=sample(x,y,z);return v.Density;},(x,y,z)=>{var value=new BlockValue{rawData=sample(x,y,z).Raw};return value.isTerrain?value.Block.TerrainTAIndex:0;},step,token);}
 }
}
#endif
