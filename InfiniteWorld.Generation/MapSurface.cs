using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// The square map texture as a window into the world. It stays where it is while the visible part is inside, and when it has to move, everything
 /// already drawn moves with it. The map therefore never has to be emptied and drawn again just because it was dragged.
 /// </summary>
 public sealed class MapSurface<T>
 {
  public const int Half=64,Tiles=Half*2,Size=Tiles*16;private const int Border=16;
  public readonly T[] Pixels=new T[Size*Size];private readonly bool[] painted=new bool[Tiles*Tiles];
  public bool Placed{get;private set;}public long TileX{get;private set;}public long TileZ{get;private set;}public long Moves{get;private set;}
  public decimal AnchorX{get{return (decimal)TileX*16;}}public decimal AnchorZ{get{return (decimal)TileZ*16;}}
  /// <summary>Whether everything visible around the centre lies on the texture.</summary>
  public bool Covers(decimal x,decimal z,double visibleHalf){if(!Placed)return false;decimal room=Size/2-Border-(decimal)Math.Min(visibleHalf,Size/2-Border-16);return Math.Abs(x-AnchorX)<=room&&Math.Abs(z-AnchorZ)<=room;}
  /// <summary>Moves the window so that the tile is its centre. Returns the number of tiles that are still drawn.</summary>
  public int Place(long tileX,long tileZ)
  {
   decimal dx=(decimal)tileX-TileX,dz=(decimal)tileZ-TileZ;bool keep=Placed&&Math.Abs(dx)<Tiles&&Math.Abs(dz)<Tiles;TileX=tileX;TileZ=tileZ;Placed=true;Moves++;
   if(!keep){Clear();return 0;}Shift(Pixels,Size,(int)dx*16,(int)dz*16);Shift(painted,Tiles,(int)dx,(int)dz);return painted.Count(p=>p);
  }
  public void Clear(){Array.Clear(Pixels,0,Pixels.Length);Array.Clear(painted,0,painted.Length);}
  private static void Shift<V>(V[] a,int size,int dx,int dz)
  {
   if(dx==0&&dz==0)return;int from=dz>=0?0:size-1,step=dz>=0?1:-1,width=size-Math.Abs(dx);
   for(int n=0,z=from;n<size;n++,z+=step){int source=z+dz,row=z*size;if(source<0||source>=size){Array.Clear(a,row,size);continue;}Array.Copy(a,source*size+Math.Max(0,dx),a,row+Math.Max(0,-dx),width);if(dx>0)Array.Clear(a,row+width,dx);else if(dx<0)Array.Clear(a,row,-dx);}
  }
  /// <summary>x, z: tile inside the window, -64..63.</summary>
  public bool TryChunk(int x,int z,out ChunkCoordinate chunk){decimal cx=(decimal)TileX+x,cz=(decimal)TileZ+z;bool ok=x>=-Half&&x<Half&&z>=-Half&&z<Half&&cx>=long.MinValue&&cx<=long.MaxValue&&cz>=long.MinValue&&cz<=long.MaxValue;chunk=ok?new ChunkCoordinate((long)cx,(long)cz):default(ChunkCoordinate);return ok;}
  public bool TryTile(ChunkCoordinate chunk,out int x,out int z){decimal dx=(decimal)chunk.X-TileX,dz=(decimal)chunk.Z-TileZ;bool ok=Placed&&dx>=-Half&&dx<Half&&dz>=-Half&&dz<Half;x=ok?(int)dx:0;z=ok?(int)dz:0;return ok;}
  public bool Painted(int x,int z){return painted[(z+Half)*Tiles+x+Half];}
  /// <summary>tile: 256 pixels, or null for a tile without a record.</summary>
  public void Paint(int x,int z,T[] tile){int row=((z+Half)*Size+x+Half)*16;for(int i=0;i<16;i++,row+=Size)if(tile==null)Array.Clear(Pixels,row,16);else Array.Copy(tile,i*16,Pixels,row,16);painted[(z+Half)*Tiles+x+Half]=true;}
  /// <summary>Tiles that are drawn, or that are missing, beginning at the centre of the view.</summary>
  public IEnumerable<WorldPosition> Order(decimal centerX,decimal centerZ,bool drawn)
  {
   int cx=(int)Math.Max(-Half,Math.Min(Half-1,Math.Floor((centerX-AnchorX)/16))),cz=(int)Math.Max(-Half,Math.Min(Half-1,Math.Floor((centerZ-AnchorZ)/16)));
   return Enumerable.Range(0,Tiles*Tiles).Where(i=>painted[i]==drawn).Select(i=>new{X=i%Tiles-Half,Z=i/Tiles-Half}).OrderBy(t=>Math.Max(Math.Abs(t.X-cx),Math.Abs(t.Z-cz))).Select(t=>new WorldPosition(t.X,t.Z));
  }
 }
 /// <summary>Exploration colours of the game: five bits each for red, green and blue.</summary>
 public static class MapColor
 {
  public static void Decode(ushort c,out byte r,out byte g,out byte b){r=Eight(c>>10);g=Eight(c>>5);b=Eight(c);}
  private static byte Eight(int five){five&=31;return (byte)((five*255+15)/31);}
 }
}
