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
  public readonly T[] Pixels=new T[Size*Size];private readonly bool[] painted=new bool[Tiles*Tiles];private readonly ulong[] stamps=new ulong[Tiles*Tiles];
  /// <summary>The texture is uploaded in squares of this size, only where something has changed.</summary>
  public const int Page=256,Pages=Size/Page;private readonly bool[] dirty=new bool[Pages*Pages];public int Dirty{get;private set;}
  public bool Placed{get;private set;}public long TileX{get;private set;}public long TileZ{get;private set;}public long Moves{get;private set;}
  public decimal AnchorX{get{return (decimal)TileX*16;}}public decimal AnchorZ{get{return (decimal)TileZ*16;}}
  /// <summary>Whether everything visible around the centre lies on the texture.</summary>
  public bool Covers(decimal x,decimal z,double visibleHalf){if(!Placed)return false;decimal room=Size/2-Border-(decimal)Math.Min(visibleHalf,Size/2-Border-16);return Math.Abs(x-AnchorX)<=room&&Math.Abs(z-AnchorZ)<=room;}
  /// <summary>Moves the window so that the tile is its centre. Returns the number of tiles that are still drawn.</summary>
  public int Place(long tileX,long tileZ)
  {
   decimal dx=(decimal)tileX-TileX,dz=(decimal)tileZ-TileZ;bool keep=Placed&&Math.Abs(dx)<Tiles&&Math.Abs(dz)<Tiles;TileX=tileX;TileZ=tileZ;Placed=true;Moves++;
   if(!keep){Clear();return 0;}Shift(Pixels,Size,(int)dx*16,(int)dz*16);Shift(painted,Tiles,(int)dx,(int)dz);Shift(stamps,Tiles,(int)dx,(int)dz);return painted.Count(p=>p);
  }
  public void Clear(){Array.Clear(Pixels,0,Pixels.Length);Array.Clear(painted,0,painted.Length);Array.Clear(stamps,0,stamps.Length);}
  private static void Shift<V>(V[] a,int size,int dx,int dz)
  {
   if(dx==0&&dz==0)return;int from=dz>=0?0:size-1,step=dz>=0?1:-1,width=size-Math.Abs(dx);
   for(int n=0,z=from;n<size;n++,z+=step){int source=z+dz,row=z*size;if(source<0||source>=size){Array.Clear(a,row,size);continue;}Array.Copy(a,source*size+Math.Max(0,dx),a,row+Math.Max(0,-dx),width);if(dx>0)Array.Clear(a,row+width,dx);else if(dx<0)Array.Clear(a,row,-dx);}
  }
  /// <summary>x, z: tile inside the window, -64..63.</summary>
  public bool TryChunk(int x,int z,out ChunkCoordinate chunk){decimal cx=(decimal)TileX+x,cz=(decimal)TileZ+z;bool ok=x>=-Half&&x<Half&&z>=-Half&&z<Half&&cx>=long.MinValue&&cx<=long.MaxValue&&cz>=long.MinValue&&cz<=long.MaxValue;chunk=ok?new ChunkCoordinate((long)cx,(long)cz):default(ChunkCoordinate);return ok;}
  public bool TryTile(ChunkCoordinate chunk,out int x,out int z){decimal dx=(decimal)chunk.X-TileX,dz=(decimal)chunk.Z-TileZ;bool ok=Placed&&dx>=-Half&&dx<Half&&dz>=-Half&&dz<Half;x=ok?(int)dx:0;z=ok?(int)dz:0;return ok;}
  public bool Painted(int x,int z){return painted[(z+Half)*Tiles+x+Half];}
  /// <summary>What is drawn there, as given to Paint. 0: nothing yet.</summary>
  public ulong Stamp(int x,int z){return stamps[(z+Half)*Tiles+x+Half];}
  /// <summary>Whether every tile up to this many blocks around a place is drawn.</summary>
  public bool Complete(decimal x,decimal z,double half)
  {
   int cx=Clamp((x-AnchorX)/16),cz=Clamp((z-AnchorZ)/16),r=(int)Math.Ceiling(half/16);for(int j=Math.Max(-Half,cz-r);j<=Math.Min(Half-1,cz+r);j++)for(int i=Math.Max(-Half,cx-r);i<=Math.Min(Half-1,cx+r);i++)if(!Painted(i,j))return false;return true;
  }
  /// <summary>Whether every changed square that touches this part of the world has been uploaded.</summary>
  public bool Uploaded(decimal x,decimal z,double half)
  {
   if(Dirty==0)return true;double cx=(double)(x-AnchorX)+Size/2,cz=(double)(z-AnchorZ)+Size/2;for(int i=0;i<dirty.Length;i++){double px=i%Pages*Page,pz=i/Pages*Page;if(dirty[i]&&px<cx+half&&px+Page>cx-half&&pz<cz+half&&pz+Page>cz-half)return false;}return true;
  }
  private static int Clamp(decimal v){return (int)Math.Max(-Half,Math.Min(Half-1,Math.Floor(v)));}
  /// <summary>The changed square nearest to a place, which counts as uploaded then. x, y: its first pixel.</summary>
  public bool TakePage(decimal x,decimal z,out int px,out int py)
  {
   px=py=0;if(Dirty==0)return false;double cx=Clamp((x-AnchorX)/16)*16+Size/2,cz=Clamp((z-AnchorZ)/16)*16+Size/2,best=double.MaxValue;int pick=-1;for(int i=0;i<dirty.Length;i++){if(!dirty[i])continue;double dx=(i%Pages+.5)*Page-cx,dz=(i/Pages+.5)*Page-cz,d=dx*dx+dz*dz;if(d<best){best=d;pick=i;}}
   dirty[pick]=false;Dirty--;px=pick%Pages*Page;py=pick/Pages*Page;return true;
  }
  /// <summary>The whole texture was uploaded.</summary>
  public void AllUploaded(){Array.Clear(dirty,0,dirty.Length);Dirty=0;}
  public void CopyPage(int px,int py,T[] into){for(int y=0;y<Page;y++)Array.Copy(Pixels,(py+y)*Size+px,into,y*Page,Page);}
  /// <summary>tile: 256 pixels, or null for a tile without a record.</summary>
  public void Paint(int x,int z,T[] tile,ulong stamp=1){int at=(z+Half)*Tiles+x+Half;bool blank=tile==null&&!painted[at];stamps[at]=stamp;painted[at]=true;if(blank)return;int page=((z+Half)*16/Page)*Pages+(x+Half)*16/Page;if(!dirty[page]){dirty[page]=true;Dirty++;}int row=((z+Half)*Size+x+Half)*16;for(int i=0;i<16;i++,row+=Size)if(tile==null)Array.Clear(Pixels,row,16);else Array.Copy(tile,i*16,Pixels,row,16);}
  /// <summary>Tiles that are drawn, or that are missing, beginning at the centre of the view.</summary>
  public IEnumerable<WorldPosition> Order(decimal centerX,decimal centerZ,bool drawn)
  {
   int cx=Clamp((centerX-AnchorX)/16),cz=Clamp((centerZ-AnchorZ)/16),last=Math.Max(Math.Max(cx+Half,Half-1-cx),Math.Max(cz+Half,Half-1-cz));
   for(int r=0;r<=last;r++)for(int z=Math.Max(-Half,cz-r);z<=Math.Min(Half-1,cz+r);z++)for(int x=cx-r;x<=cx+r;x+=Math.Abs(z-cz)==r||r==0?1:2*r)if(x>=-Half&&x<Half&&Painted(x,z)==drawn)yield return new WorldPosition(x,z);
  }
 }
 /// <summary>Exploration colours of the game: five bits each for red, green and blue.</summary>
 public static class MapColor
 {
  public static void Decode(ushort c,out byte r,out byte g,out byte b){r=Eight(c>>10);g=Eight(c>>5);b=Eight(c);}
  private static byte Eight(int five){five&=31;return (byte)((five*255+15)/31);}
 }
}
