using System;
using System.Collections.Generic;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Planned buildings and bridge decks of one tile. Buildings are references to catalog prefabs, never shapes of their own.</summary>
 public sealed class LodStructures
 {
  /// <summary>South-west corner relative to the tile, world height of the prefab's lowest layer, catalog index.</summary>
  public struct Site{public int X,Z,Y,Prefab;}
  public struct Deck{public float X0,Z0,Y0,X1,Z1,Y1;}
  public static readonly LodStructures Empty=new LodStructures(new Site[0],new Deck[0]);
  public readonly Site[] Sites;public readonly Deck[] Decks;
  public LodStructures(Site[] sites,Deck[] decks){if(sites==null||decks==null)throw new ArgumentException("LOD structures payload");foreach(var s in sites)if(s.Prefab<0||s.Prefab>=VanillaPrefabCatalog.Entries.Length+TraderSettings.MaximumDescriptors)throw new ArgumentException("LOD structure prefab");Sites=sites;Decks=decks;}
  public long Bytes{get{return Sites.Length*16L+Decks.Length*24L;}}
  private static readonly Lazy<Dictionary<VanillaPrefabDescriptor,int>> index=new Lazy<Dictionary<VanillaPrefabDescriptor,int>>(()=>{var d=new Dictionary<VanillaPrefabDescriptor,int>();for(int i=0;i<VanillaPrefabCatalog.Entries.Length;i++)d[VanillaPrefabCatalog.Entries[i]]=i;return d;});
  public static int IndexOf(VanillaPrefabDescriptor prefab){return prefab.Index>=0?prefab.Index:index.Value[prefab];}
 }
 /// <summary>Outline of real blocks as a height per column: the shape of a building without its rooms.</summary>
 public sealed class LodMass
 {
  public const int Shades=8;public enum Shade:byte{Wood,Concrete,Brick,Metal,Glass,Roof,Plaster,Deck}
  /// <summary>Top per column in blocks above the base, 0 where nothing stands.</summary>
  public readonly int Width,Depth;public readonly byte[] Top,Shading;
  public LodMass(int width,int depth,byte[] top,byte[] shading){if(width<1||depth<1||width>512||depth>512||top==null||shading==null||top.Length!=width*depth||shading.Length!=top.Length)throw new ArgumentException("LOD mass payload");Width=width;Depth=depth;Top=top;Shading=shading;}
  /// <summary>Reads columns from above. solid returns null for air, terrain and decoration, else the block name.</summary>
  public static LodMass Read(int width,int height,int depth,Func<int,int,int,string> solid)
  {
   var top=new byte[width*depth];var shade=new byte[top.Length];for(int z=0;z<depth;z++)for(int x=0;x<width;x++)for(int y=Math.Min(254,height-1);y>=0;y--){string name=solid(x,y,z);if(name==null)continue;top[z*width+x]=(byte)(y+1);shade[z*width+x]=(byte)Classify(name);break;}return new LodMass(width,depth,top,shade);
  }
  public static Shade Classify(string name)
  {
   name=name.ToLowerInvariant();if(name.Contains("glass")||name.Contains("window"))return Shade.Glass;if(name.Contains("roof")||name.Contains("shingle")||name.Contains("asphalt"))return Shade.Roof;if(name.Contains("brick"))return Shade.Brick;if(name.Contains("steel")||name.Contains("metal")||name.Contains("iron")||name.Contains("corrugated"))return Shade.Metal;if(name.Contains("plaster")||name.Contains("drywall")||name.Contains("white"))return Shade.Plaster;if(name.Contains("concrete")||name.Contains("cement")||name.Contains("cobble")||name.Contains("stone"))return Shade.Concrete;return Shade.Wood;
  }
 }
 internal static class LodStructureMesh
 {
  public interface ISink{int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v);void Triangle(int a,int b,int c);}
  private static float U(int shade){return (LodSpecies.All.Length+shade+.5f)/(LodSpecies.All.Length+LodMass.Shades);}
  public static void Deck(ISink sink,LodStructures.Deck d)
  {
   float dx=d.X1-d.X0,dz=d.Z1-d.Z0,l=(float)Math.Sqrt(dx*dx+dz*dz);if(l<1e-3f)return;float nx=-dz/l*6.5f,nz=dx/l*6.5f,y0=d.Y0+1,y1=d.Y1+1;int shade=(int)LodMass.Shade.Deck;
   Quad(sink,shade,.8f,d.X0-nx,y0,d.Z0-nz,d.X0+nx,y0,d.Z0+nz,d.X1+nx,y1,d.Z1+nz,d.X1-nx,y1,d.Z1-nz,0,1,0);
   foreach(int side in new[]{-1,1}){float ax=d.X0+nx*side,az=d.Z0+nz*side,bx=d.X1+nx*side,bz=d.Z1+nz*side;if(side>0)Quad(sink,shade,.3f,ax,y0-1.5f,az,bx,y1-1.5f,bz,bx,y1+.6f,bz,ax,y0+.6f,az,nx,0,nz);else Quad(sink,shade,.3f,bx,y1-1.5f,bz,ax,y0-1.5f,az,ax,y0+.6f,az,bx,y1+.6f,bz,-nx,0,-nz);}
  }
  // Corners run clockwise as seen from the outside.
  private static void Quad(ISink sink,int shade,float light,float ax,float ay,float az,float bx,float by,float bz,float cx,float cy,float cz,float dx,float dy,float dz,float nx,float ny,float nz)
  {
   float u=U(shade);int a=sink.Put(ax,ay,az,nx,ny,nz,u,light),b=sink.Put(bx,by,bz,nx,ny,nz,u,light),c=sink.Put(cx,cy,cz,nx,ny,nz,u,light),d=sink.Put(dx,dy,dz,nx,ny,nz,u,light);sink.Triangle(a,b,c);sink.Triangle(a,c,d);
  }
  /// <summary>Boxes over equal roofs. cell: columns per box cell; hidden: columns drawn or decided by something else.</summary>
  public static void Mass(ISink sink,LodMass mass,float x0,float y0,float z0,float floor,int cell,Func<int,int,bool> hidden)
  {
   int w=(mass.Width+cell-1)/cell,d=(mass.Depth+cell-1)/cell;var top=new int[w*d];var shade=new byte[w*d];
   for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    // A cell is as high as its built half, so thin masts vanish but walls and roofs stay.
    int count=0,total=0,high=0,sum=0;byte s=0;for(int j=z*cell;j<Math.Min(mass.Depth,(z+1)*cell);j++)for(int i=x*cell;i<Math.Min(mass.Width,(x+1)*cell);i++){total++;int t=mass.Top[j*mass.Width+i];if(t==0)continue;count++;sum+=t;if(t>high){high=t;s=mass.Shading[j*mass.Width+i];}}
    if(count*2<total||count==0||hidden!=null&&hidden(Math.Min(mass.Width-1,x*cell+cell/2),Math.Min(mass.Depth-1,z*cell+cell/2)))continue;int h=cell==1?high:(high+sum/count+1)/2;h=(h+cell/2)/cell*cell;if(y0+h<=floor+1)continue;top[z*w+x]=Math.Max(1,h);shade[z*w+x]=s;
   }
   var done=new bool[w*d];for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    int i=z*w+x;if(done[i]||top[i]==0)continue;int t=top[i],ex=x+1,ez=z+1;while(ex<w&&!done[z*w+ex]&&top[z*w+ex]==t&&shade[z*w+ex]==shade[i])ex++;for(;ez<d;ez++){bool same=true;for(int k=x;k<ex&&same;k++)same=!done[ez*w+k]&&top[ez*w+k]==t&&shade[ez*w+k]==shade[i];if(!same)break;}
    for(int j=z;j<ez;j++)for(int k=x;k<ex;k++)done[j*w+k]=true;float ax=x0+x*cell,bx=x0+Math.Min(mass.Width,ex*cell),az=z0+z*cell,bz=z0+Math.Min(mass.Depth,ez*cell),y=y0+t;int sh=shade[i],wall=sh==(int)LodMass.Shade.Roof?(int)LodMass.Shade.Plaster:sh;
    Quad(sink,sh,.8f,ax,y,az,ax,y,bz,bx,y,bz,bx,y,az,0,1,0);
    // Walls reach down to the lowest neighbour along the side.
    int south=t,north=t,west=t,east=t;for(int k=x;k<ex;k++){south=Math.Min(south,z==0?0:top[(z-1)*w+k]);north=Math.Min(north,ez==d?0:top[ez*w+k]);}for(int k=z;k<ez;k++){west=Math.Min(west,x==0?0:top[k*w+x-1]);east=Math.Min(east,ex==w?0:top[k*w+ex]);}
    if(south<t){float b=Math.Max(floor,y0+south);Quad(sink,wall,.55f,ax,b,az,ax,y,az,bx,y,az,bx,b,az,0,0,-1);}if(north<t){float b=Math.Max(floor,y0+north);Quad(sink,wall,.55f,bx,b,bz,bx,y,bz,ax,y,bz,ax,b,bz,0,0,1);}
    if(west<t){float b=Math.Max(floor,y0+west);Quad(sink,wall,.45f,ax,b,bz,ax,y,bz,ax,y,az,ax,b,az,-1,0,0);}if(east<t){float b=Math.Max(floor,y0+east);Quad(sink,wall,.45f,bx,b,az,bx,y,az,bx,y,bz,bx,b,bz,1,0,0);}
   }
  }
 }
}
