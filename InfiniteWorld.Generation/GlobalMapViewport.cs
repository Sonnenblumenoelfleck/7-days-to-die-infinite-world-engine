using System;using System.Collections.Generic;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Logical positions never pass through a float. Only offsets inside the viewport do.
 public sealed class GlobalMapViewport
 {
  public decimal X{get;private set;}public decimal Z{get;private set;}
  public long BlockX{get{return checked((long)Math.Floor(X));}}public long BlockZ{get{return checked((long)Math.Floor(Z));}}
  public long AnchorX{get{return checked(CoordinateConverter.FloorDivide(BlockX,16)*16);}}public long AnchorZ{get{return checked(CoordinateConverter.FloorDivide(BlockZ,16)*16);}}
  public long Revision{get;private set;}
  public void Center(long x,long z){if(X==x&&Z==z)return;X=x;Z=z;Revision++;}
  public bool Pan(decimal dx,decimal dz){decimal x=X+dx,z=Z+dz;if(dx==0&&dz==0)return false;if(x<long.MinValue||x>long.MaxValue||z<long.MinValue||z>long.MaxValue)return false;X=x;Z=z;Revision++;return true;}
  public bool TryTile(int x,int z,out ChunkCoordinate chunk){decimal cx=(decimal)CoordinateConverter.FloorDivide(AnchorX,16)+x,cz=(decimal)CoordinateConverter.FloorDivide(AnchorZ,16)+z;if(cx<long.MinValue||cx>long.MaxValue||cz<long.MinValue||cz>long.MaxValue){chunk=default(ChunkCoordinate);return false;}chunk=new ChunkCoordinate((long)cx,(long)cz);return true;}
  public static IEnumerable<WorldPosition> TileOffsets(int half)
  {
   if(half<1||half>256)throw new ArgumentOutOfRangeException("half");
   yield return new WorldPosition(0,0);
   for(int r=1;r<=half;r++)for(int z=-r;z<=r;z++)
   {
    if(z==-r||z==r){for(int x=-r;x<=r;x++)if(x>=-half&&x<half&&z>=-half&&z<half)yield return new WorldPosition(x,z);}
    else{if(z>=-half&&z<half){if(-r>=-half)yield return new WorldPosition(-r,z);if(r<half)yield return new WorldPosition(r,z);}}
   }
  }
  public double RelativeX(long x){return (double)((decimal)x-X);}public double RelativeZ(long z){return (double)((decimal)z-Z);}
 }
}
