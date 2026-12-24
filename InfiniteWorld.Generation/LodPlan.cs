using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Covered square in world blocks, end exclusive. Its edges lie on a lattice, so they move in steps while walking.</summary>
 public struct LodSquare:IEquatable<LodSquare>
 {
  public readonly long MinX,MinZ,MaxX,MaxZ;
  public LodSquare(long minX,long minZ,long maxX,long maxZ){MinX=minX;MinZ=minZ;MaxX=maxX;MaxZ=maxZ;}
  /// <summary>At least radius blocks in every direction, at most 1/32 radius more.</summary>
  public static LodSquare Around(long x,long z,int radius)
  {
   int snap=16;while(snap*32<radius)snap*=2;return new LodSquare(checked(CoordinateConverter.FloorDivide(checked(x-radius),snap)*snap),checked(CoordinateConverter.FloorDivide(checked(z-radius),snap)*snap),checked((CoordinateConverter.FloorDivide(checked(x+radius-1),snap)+1)*snap),checked((CoordinateConverter.FloorDivide(checked(z+radius-1),snap)+1)*snap));
  }
  public bool Overlaps(ProceduralTile t){return t.OriginX<MaxX&&t.OriginZ<MaxZ&&t.OriginX+t.Size>MinX&&t.OriginZ+t.Size>MinZ;}
  public bool Contains(ProceduralTile t){return t.OriginX>=MinX&&t.OriginZ>=MinZ&&t.OriginX+t.Size<=MaxX&&t.OriginZ+t.Size<=MaxZ;}
  public bool Equals(LodSquare o){return MinX==o.MinX&&MinZ==o.MinZ&&MaxX==o.MaxX&&MaxZ==o.MaxZ;}public override bool Equals(object o){return o is LodSquare&&Equals((LodSquare)o);}public override int GetHashCode(){unchecked{return ((MinX.GetHashCode()*397^MinZ.GetHashCode())*397^MaxX.GetHashCode())*397^MaxZ.GetHashCode();}}
 }
 public static class LodSquarePlanner
 {
  /// <summary>Quadtree leaves that cover the square completely, nearest first.</summary>
  public static ProceduralTile[] Plan(long x,long z,int radius,int budget,CancellationToken token=default(CancellationToken))
  {
   if(radius<256||radius>16384||budget<64||budget>1024)throw new ArgumentOutOfRangeException("LOD budget/radius");
   var square=LodSquare.Around(x,z,radius);int top=0;while(top<7&&(128<<top)<radius)top++;int size=128<<top;
   // A tile is split while the viewer is closer than its share of the size. Only
   // a very small budget lowers that share, evenly for the whole view.
   for(double share=.75;;share*=.9)
   {
    token.ThrowIfCancellationRequested();var tiles=new List<ProceduralTile>();bool fits=true;
    for(long cz=CoordinateConverter.FloorDivide(square.MinZ,size);fits&&cz<=CoordinateConverter.FloorDivide(square.MaxZ-1,size);cz++)for(long cx=CoordinateConverter.FloorDivide(square.MinX,size);fits&&cx<=CoordinateConverter.FloorDivide(square.MaxX-1,size);cx++)fits=Visit(new ProceduralTile(cx,cz,top),x,z,square,share,budget,tiles);
    if(fits)return tiles.OrderBy(t=>LodQualitySettings.Distance(t,x,z)).ThenBy(t=>t.Level).ThenBy(t=>t.X).ThenBy(t=>t.Z).ToArray();if(share<.05)throw new InvalidOperationException("LOD tile budget cannot cover the square");
   }
  }
  private static bool Visit(ProceduralTile t,long x,long z,LodSquare square,double share,int budget,List<ProceduralTile> result)
  {
   if(!square.Overlaps(t))return true;if(t.Level>0&&LodQualitySettings.Distance(t,x,z)<t.Size*share){for(int i=0;i<4;i++)if(!Visit(new ProceduralTile(checked(t.X*2+(i&1)),checked(t.Z*2+(i>>1)),t.Level-1),x,z,square,share,budget,result))return false;return true;}
   if(result.Count>=budget)return false;result.Add(t);return true;
  }
 }
}
namespace InfiniteWorld.Generation
{
 /// <summary>What the three graphics steps mean for a tile.</summary>
 public static class LodTileSettings
 {
  /// <summary>Lattice cells per tile edge. The smallest tiles never go below one block.</summary>
  public static int Cells(LodGraphicsSettings s,ProceduralTile key){int cells=s.Geometry>=2?128:s.Geometry==1?128:64;if(s.Material>=2)cells=Math.Max(cells,s.Geometry>=2?256:128);return Math.Min(cells,key.Size);}
  public static int PreviewCells{get{return 32;}}
  /// <summary>Allowed height error in pixels.</summary>
  public static double Pixels(LodGraphicsSettings s){return s.Geometry>=2?.75:s.Geometry==1?1.5:3;}
 }
}
