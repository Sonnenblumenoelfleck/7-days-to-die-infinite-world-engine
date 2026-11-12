using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Render ownership is independent of static source revisions and tile selection.
 public struct LodCoverageRect {public int X,Z,Width,Depth;public LodCoverageRect(int x,int z,int w,int d){X=x;Z=z;Width=w;Depth=d;}}
 public enum LodMovement { Stable, OriginRebase, Teleport }
 public static class LodCoverage
 {
  public static LodCoverageRect[] VisibleCell(ProceduralTile tile,int x,int z,int resolution,Func<ChunkCoordinate,bool> rendererReady)
  {
   int step=tile.Size/resolution,bx=x*step,bz=z*step;long wx=checked(tile.OriginX+bx),wz=checked(tile.OriginZ+bz);bool any=false;
   for(long cz=CoordinateConverter.FloorDivide(wz,16);cz<=CoordinateConverter.FloorDivide(wz+step-1,16);cz++)for(long cx=CoordinateConverter.FloorDivide(wx,16);cx<=CoordinateConverter.FloorDivide(wx+step-1,16);cx++)if(rendererReady(new ChunkCoordinate(cx,cz)))any=true;
   if(!any)return new[]{new LodCoverageRect(bx,bz,step,step)};if(step<=16)return new LodCoverageRect[0];
   var result=new List<LodCoverageRect>();for(int dz=0;dz<step;dz+=16)for(int dx=0;dx<step;dx+=16)if(!rendererReady(new ChunkCoordinate(CoordinateConverter.FloorDivide(wx+dx,16),CoordinateConverter.FloorDivide(wz+dz,16))))result.Add(new LodCoverageRect(bx+dx,bz+dz,16,16));return result.ToArray();
  }
  public static LodMovement Movement(long x,long z,long oldX,long oldZ,int threshold,bool originChanged){return Discontinuity(x,z,oldX,oldZ,threshold)?LodMovement.Teleport:originChanged?LodMovement.OriginRebase:LodMovement.Stable;}
  public static bool Discontinuity(long x,long z,long oldX,long oldZ,int threshold){return Math.Abs((decimal)x-oldX)>threshold||Math.Abs((decimal)z-oldZ)>threshold;}
 }
}
