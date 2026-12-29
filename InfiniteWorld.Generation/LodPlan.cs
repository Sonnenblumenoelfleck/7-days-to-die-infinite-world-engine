using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Covered circle in world blocks: the same distance in every direction. Its centre moves in steps while walking.</summary>
 public struct LodDisc:IEquatable<LodDisc>
 {
  public readonly long X,Z;public readonly int Reach;
  public LodDisc(long x,long z,int reach){X=x;Z=z;Reach=reach;}
  /// <summary>At least radius blocks around the viewer, at most 1/16 radius more.</summary>
  public static LodDisc Around(long x,long z,int radius)
  {
   int snap=16;while(snap*32<radius)snap*=2;return new LodDisc(checked(CoordinateConverter.FloorDivide(checked(x+snap/2),snap)*snap),checked(CoordinateConverter.FloorDivide(checked(z+snap/2),snap)*snap),checked(radius+snap));
  }
  private bool Within(double dx,double dz){return dx*dx+dz*dz<=(double)Reach*Reach;}
  public bool Contains(long x,long z){return Within(x-X,z-Z);}
  // Differences first: world coordinates exceed what a double holds exactly.
  private static double Near(long low,int size,long at){long d=low-at;return d>0?d:d+size<0?-(double)(d+size):0;}
  private static double Far(long low,int size,long at){long d=low-at;return Math.Max(Math.Abs((double)d),Math.Abs((double)(d+size)));}
  public bool Overlaps(ProceduralTile t){return Within(Near(t.OriginX,t.Size,X),Near(t.OriginZ,t.Size,Z));}
  public bool Contains(ProceduralTile t){return Within(Far(t.OriginX,t.Size,X),Far(t.OriginZ,t.Size,Z));}
  public bool Equals(LodDisc o){return X==o.X&&Z==o.Z&&Reach==o.Reach;}public override bool Equals(object o){return o is LodDisc&&Equals((LodDisc)o);}public override int GetHashCode(){unchecked{return (X.GetHashCode()*397^Z.GetHashCode())*397^Reach;}}
 }
 public static class LodPlanner
 {
  /// <summary>Quadtree leaves that cover the circle completely, nearest first.</summary>
  public static ProceduralTile[] Plan(long x,long z,int radius,int budget,CancellationToken token=default(CancellationToken))
  {
   if(radius<256||radius>16384||budget<64||budget>1024)throw new ArgumentOutOfRangeException("LOD budget/radius");
   var disc=LodDisc.Around(x,z,radius);int top=0;while(top<7&&(128<<top)<radius)top++;int size=128<<top;
   // A tile is split while the viewer is closer than its share of the size. Only
   // a very small budget lowers that share, evenly for the whole view.
   for(double share=.75;;share*=.9)
   {
    token.ThrowIfCancellationRequested();var tiles=new List<ProceduralTile>();bool fits=true;
    for(long cz=CoordinateConverter.FloorDivide(disc.Z-disc.Reach,size);fits&&cz<=CoordinateConverter.FloorDivide(disc.Z+disc.Reach,size);cz++)for(long cx=CoordinateConverter.FloorDivide(disc.X-disc.Reach,size);fits&&cx<=CoordinateConverter.FloorDivide(disc.X+disc.Reach,size);cx++)fits=Visit(new ProceduralTile(cx,cz,top),x,z,disc,share,budget,tiles);
    if(fits)return tiles.OrderBy(t=>LodQualitySettings.Distance(t,x,z)).ThenBy(t=>t.Level).ThenBy(t=>t.X).ThenBy(t=>t.Z).ToArray();if(share<.05)throw new InvalidOperationException("LOD tile budget cannot cover the circle");
   }
  }
  private static bool Visit(ProceduralTile t,long x,long z,LodDisc disc,double share,int budget,List<ProceduralTile> result)
  {
   if(!disc.Overlaps(t))return true;if(t.Level>0&&LodQualitySettings.Distance(t,x,z)<t.Size*share){for(int i=0;i<4;i++)if(!Visit(new ProceduralTile(checked(t.X*2+(i&1)),checked(t.Z*2+(i>>1)),t.Level-1),x,z,disc,share,budget,result))return false;return true;}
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
