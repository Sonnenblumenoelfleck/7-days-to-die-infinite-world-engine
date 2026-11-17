using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public static class BridgeLodCoverage
 {
  // Select authoritative source chunks from the planned deck, not from a history
  // of native observations. Native rendering still owns ready chunks at handoff.
  public static ChunkCoordinate[] Chunks(RegionalRoadPlan road)
  {
   var result=new HashSet<ChunkCoordinate>();if(road==null||road.BridgeDeck==null)return new ChunkCoordinate[0];
   for(int i=1;i<road.X.Length;i++){if(!road.BridgeDeck[i-1]&&!road.BridgeDeck[i])continue;
    long minX=CoordinateConverter.FloorDivide(checked(Math.Min(road.X[i-1],road.X[i])-7),16),maxX=CoordinateConverter.FloorDivide(checked(Math.Max(road.X[i-1],road.X[i])+7),16),minZ=CoordinateConverter.FloorDivide(checked(Math.Min(road.Z[i-1],road.Z[i])-7),16),maxZ=CoordinateConverter.FloorDivide(checked(Math.Max(road.Z[i-1],road.Z[i])+7),16);
    for(long z=minZ;z<=maxZ;z++)for(long x=minX;x<=maxX;x++)result.Add(new ChunkCoordinate(x,z));
   }return result.OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray();
  }
 }
}
