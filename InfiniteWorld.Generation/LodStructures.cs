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
 /// <summary>
 /// Colours of the distant view, sixteen bits each. One small lookup texture holds all of
 /// them, so every building keeps its own colours while the whole town is one material.
 /// </summary>
 public static class LodTone
 {
  public const int Size=256;
  /// <summary>No block here: nothing is drawn. The code is a near-magenta that no texture average reaches.</summary>
  public const ushort Open=0xF81F;
  public static ushort Pack(int r,int g,int b){int v=((Clamp(r)*31+127)/255<<11)|((Clamp(g)*63+127)/255<<5)|(Clamp(b)*31+127)/255;return (ushort)(v==Open?v-1:v);}
  private static int Clamp(int v){return v<0?0:v>255?255:v;}
  public static void Unpack(ushort tone,out int r,out int g,out int b){r=((tone>>11)*255+15)/31;g=((tone>>5&63)*255+31)/63;b=((tone&31)*255+15)/31;}
  public static int Difference(ushort a,ushort b){int r,g,bl,r2,g2,b2;Unpack(a,out r,out g,out bl);Unpack(b,out r2,out g2,out b2);return Math.Abs(r-r2)+Math.Abs(g-g2)+Math.Abs(bl-b2);}
  /// <summary>Centre of the texel of a tone. The texture must be sampled without filtering.</summary>
  public static float U(ushort tone){return ((tone&255)+.5f)/Size;}
  public static float V(ushort tone){return ((tone>>8)+.5f)/Size;}
  public static ushort At(float u,float v){return (ushort)((int)(v*Size)*256+(int)(u*Size));}
  /// <summary>RGB texels of the lookup texture.</summary>
  public static byte[] Texels(){var rgb=new byte[Size*Size*3];for(int i=0;i<Size*Size;i++){int r,g,b;Unpack((ushort)i,out r,out g,out b);rgb[i*3]=(byte)r;rgb[i*3+1]=(byte)g;rgb[i*3+2]=(byte)b;}return rgb;}
 }
 /// <summary>
 /// Outline of real blocks: four corner heights per column, so that roofs, ramps and stairs keep their
 /// slope, with the colour of every block that can be seen from outside: one tone per roof column
 /// and per block of each exposed wall, and how far that wall stands back behind the outline.
 /// </summary>
 public sealed class LodMass
 {
  /// <summary>Tones where the game offers no colour of its own; also used without a game.</summary>
  public enum Shade:byte{Wood,Concrete,Brick,Metal,Glass,Roof,Plaster,Deck}
  private static readonly ushort[] tones={LodTone.Pack(122,98,70),LodTone.Pack(136,134,128),LodTone.Pack(128,78,62),LodTone.Pack(118,120,122),LodTone.Pack(66,68,68),LodTone.Pack(74,68,66),LodTone.Pack(176,170,156),LodTone.Pack(96,96,96)};
  public static ushort Tone(Shade shade){return tones[(int)shade];}
  /// <summary>Unlit interior behind an opening.</summary>
  public static readonly ushort Dark=LodTone.Pack(38,36,34);
  /// <summary>Sides of a block; the first four are walls.</summary>
  public const int West=0,East=1,South=2,North=3,Up=4;private const int Reach=6;
  /// <summary>Heights inside of a cell are counted in sixteenths.</summary>
  public const int Unit=16;
  /// <summary>Upper side of a block: its height at the corners (x,z) 00, 10, 01 and 11 in sixteenths, five bits each.</summary>
  public static int Form(int c00,int c10,int c01,int c11){return c00|c10<<5|c01<<10|c11<<15;}
  public static readonly int Cube=Form(Unit,Unit,Unit,Unit);
  /// <summary>Too thin to carry a roof: poles, antennas, cables.</summary>
  public const int Pole=-1;
  internal static readonly int[] DX={-1,1,0,0},DZ={0,0,-1,1};
  /// <summary>Top per column in cells above the base, 0 where nothing stands. A cell covers Scale blocks.</summary>
  public readonly int Width,Depth,Scale;public readonly byte[] Top;public readonly ushort[] Roof;
  // Walls of a column start at its offset: west, east, south, north, each from the lower neighbour upwards.
  private readonly int[] offsets;private readonly ushort[] walls;private readonly byte[] recess;private readonly ushort[] corners;private LodMass half;
  private struct Face{public ushort Tone;public byte Recess;}
  private LodMass(int width,int depth,int scale,byte[] top,ushort[] roof,ushort[] corners,Func<int,int,int,int,Face> wall)
  {
   if(width<1||depth<1||width>512||depth>512||top==null||roof==null||top.Length!=width*depth||roof.Length!=top.Length)throw new ArgumentException("LOD mass payload");Width=width;Depth=depth;Scale=scale;Top=top;Roof=roof;this.corners=corners;offsets=new int[top.Length];var list=new List<ushort>();var back=new List<byte>();bool deep=false;
   for(int z=0;z<depth;z++)for(int x=0;x<width;x++){offsets[z*width+x]=list.Count;for(int side=0;side<4;side++)for(int y=Base(x+DX[side],z+DZ[side]);y<top[z*width+x];y++){var f=wall(x,y,z,side);list.Add(f.Tone);back.Add(f.Recess);deep|=f.Recess!=0;}}walls=list.ToArray();if(deep)recess=back.ToArray();
  }
  /// <summary>Height of a column at one of its corners, k as in Form, in sixteenths of a cell above the base.</summary>
  public int Corner(int x,int z,int k){return x<0||z<0||x>=Width||z>=Depth?0:corners==null?Top[z*Width+x]*Unit:corners[(z*Width+x)*4+k];}
  public bool Sloped{get{return corners!=null;}}
  /// <summary>Lowest full cell under the upper side of a column: from here on the wall behind it can be seen.</summary>
  private int Base(int x,int z){if(x<0||z<0||x>=Width||z>=Depth)return 0;int i=z*Width+x;return corners==null?Top[i]:Math.Min(Math.Min(corners[i*4],corners[i*4+1]),Math.Min(corners[i*4+2],corners[i*4+3]))/Unit;}
  /// <summary>Largest height: whole cells, rounded up.</summary>
  private static void Raise(ushort[] corners,byte[] top){for(int i=0;i<top.Length;i++){int high=Math.Max(Math.Max(corners[i*4],corners[i*4+1]),Math.Max(corners[i*4+2],corners[i*4+3]));top[i]=(byte)Math.Min(255,(high+Unit-1)/Unit);}}
  private static ushort[] Simplest(ushort[] corners,byte[] top){for(int i=0;i<corners.Length;i++)if(corners[i]!=top[i/4]*Unit)return corners;return null;}
  public int Height(int x,int z){return x<0||z<0||x>=Width||z>=Depth?0:Top[z*Width+x];}
  /// <summary>Tone of an exposed wall block. False where the wall is covered by its neighbour.</summary>
  public bool Wall(int x,int y,int z,int side,out ushort tone){int back;return Wall(x,y,z,side,out tone,out back);}
  /// <summary>back: cells between the outline and the wall, as behind a porch, a balcony or below a canopy.</summary>
  public bool Wall(int x,int y,int z,int side,out ushort tone,out int back)
  {
   int i=z*Width+x,top=Top[i],at=offsets[i];back=0;for(int s=0;s<side;s++)at+=Math.Max(0,top-Base(x+DX[s],z+DZ[s]));int low=Base(x+DX[side],z+DZ[side]);if(y<low||y>=top){tone=Dark;return false;}at+=y-low;tone=walls[at];if(recess!=null)back=recess[at];return true;
  }
  /// <summary>Compact copy for tools and tests.</summary>
  public byte[] Save(){using(var m=new System.IO.MemoryStream())using(var w=new System.IO.BinaryWriter(m)){w.Write(Width);w.Write(Depth);w.Write(Scale);w.Write(Top);foreach(var v in Roof)w.Write(v);w.Write(corners!=null);if(corners!=null)foreach(var v in corners)w.Write(v);w.Write(walls.Length);for(int i=0;i<walls.Length;i++){w.Write(walls[i]);w.Write(recess==null?(byte)0:recess[i]);}return m.ToArray();}}
  public static LodMass Load(byte[] data){using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(data))){int w=r.ReadInt32(),d=r.ReadInt32(),s=r.ReadInt32();var top=r.ReadBytes(checked(w*d));var roof=new ushort[top.Length];for(int i=0;i<roof.Length;i++)roof[i]=r.ReadUInt16();ushort[] corners=null;if(r.ReadBoolean()){corners=new ushort[top.Length*4];for(int i=0;i<corners.Length;i++)corners[i]=r.ReadUInt16();}int n=r.ReadInt32();var result=new LodMass(w,d,s,top,roof,corners,(x,y,z,side)=>new Face{Tone=r.ReadUInt16(),Recess=r.ReadByte()});if(result.walls.Length!=n)throw new ArgumentException("LOD mass payload");return result;}}
  public long Bytes{get{return Top.Length*(corners==null?7L:15L)+walls.Length*(recess==null?2L:3L)+(half==null?0:half.Bytes);}}
  /// <summary>Reads columns from above and walls from outside. tone(x,y,z,side) returns a negative value for air, terrain and decoration, else a packed tone.</summary>
  public static LodMass Read(int width,int height,int depth,Func<int,int,int,int,int> tone,Func<int,int,int,int> form=null)
  {
   var top=new byte[width*depth];var roof=new ushort[top.Length];var corners=new ushort[top.Length*4];for(int z=0;z<depth;z++)for(int x=0;x<width;x++)for(int y=Math.Min(254,height-1);y>=0;y--)
   {
    int c=tone(x,y,z,Up);if(c<0)continue;int f=form==null?Cube:form(x,y,z);if(f<0)continue;int i=z*width+x;roof[i]=(ushort)c;for(int k=0;k<4;k++)corners[i*4+k]=(ushort)(y*Unit+(f>>(k*5)&31));if(y>0||f!=0)break;
   }
   Raise(corners,top);return new LodMass(width,depth,1,top,roof,Simplest(corners,top),(x,y,z,side)=>
   {
    // Recessed walls, windows behind frames and porches: the first block seen from
    // outside counts. Nothing at all behind a roof edge stays open, as in the game.
    for(int k=0;;k++){int px=x-DX[side]*k,pz=z-DZ[side]*k;if(px<0||pz<0||px>=width||pz>=depth)return new Face{Tone=LodTone.Open};int c=tone(px,y,pz,side);if(c>=0)return k<=Reach?new Face{Tone=(ushort)c,Recess=(byte)k}:new Face{Tone=Dark,Recess=Reach};}
   });
  }
  public static LodMass Read(int width,int height,int depth,Func<int,int,int,string> solid){return Read(width,height,depth,(x,y,z,side)=>{string name=solid(x,y,z);return name==null?-1:Tone(Classify(name));});}
  /// <summary>The same building with cells of twice the size; colours are averaged like the mip level of a texture.</summary>
  public LodMass Half()
  {
   if(half!=null)return half;int w=(Width+1)/2,d=(Depth+1)/2;var top=new byte[w*d];var roof=new ushort[w*d];var edge=new ushort[w*d*4];for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    // A cell is as high as its built half, so thin masts vanish but walls and roofs stay.
    int count=0,total=0,high=0,sum=0;var tone=new Mix();for(int j=z*2;j<Math.Min(Depth,z*2+2);j++)for(int i=x*2;i<Math.Min(Width,x*2+2);i++){total++;int t=Top[j*Width+i];if(t==0)continue;count++;sum+=t;high=Math.Max(high,t);tone.Add(Roof[j*Width+i]);}
    if(count*2<total||count==0)continue;roof[z*w+x]=tone.Tone;
    // Every corner of the large cell is the outer corner of a small one, so slopes and flat roofs keep their exact height.
    // A small column far from the rest, a chimney or a gap, does not bend the roof.
    int level=(high+sum/count)*Unit/4;for(int k=0;k<4;k++){int fx=Math.Min(Width-1,x*2+(k&1)),fz=Math.Min(Depth-1,z*2+(k>>1)),v=Top[fz*Width+fx]==0?-1:Corner(fx,fz,k);edge[(z*w+x)*4+k]=(ushort)Math.Max(1,v<0||Math.Abs(v/2-level)>Unit*3/2?level:v/2);}
   }
   Raise(edge,top);half=new LodMass(w,d,Scale*2,top,roof,Simplest(edge,top),(x,y,z,side)=>
   {
    var tone=new Mix();int open=0;for(int k=0;k<2;k++)
    {
     // The two fine columns that form this face, then the two behind them.
     for(int j=0;j<2;j++){int fx=side==West?x*2+k:side==East?Math.Min(Width-1,x*2+1)-k:x*2+j,fz=side==South?z*2+k:side==North?Math.Min(Depth-1,z*2+1)-k:z*2+j;if(fx<0||fz<0||fx>=Width||fz>=Depth)continue;for(int fy=y*2;fy<y*2+2;fy++){ushort c;if(!Wall(fx,fy,fz,side,out c))continue;if(c==LodTone.Open)open++;else tone.Add(c);}}
     if(tone.Count+open>0)break;
    }
    return new Face{Tone=open>tone.Count?LodTone.Open:tone.Count>0?tone.Tone:roof[z*w+x]};
   });return half;
  }
  internal struct Mix{private long r,g,b;public int Count;public void Add(ushort tone){int x,y,z;LodTone.Unpack(tone,out x,out y,out z);r+=x;g+=y;b+=z;Count++;}public void Add(Mix m){r+=m.r;g+=m.g;b+=m.b;Count+=m.Count;}public ushort Tone{get{return LodTone.Pack((int)((r+Count/2)/Count),(int)((g+Count/2)/Count),(int)((b+Count/2)/Count));}}}
  public static Shade Classify(string name)
  {
   name=name.ToLowerInvariant();if(name.Contains("glass")||name.Contains("window"))return Shade.Glass;if(name.Contains("roof")||name.Contains("shingle")||name.Contains("asphalt"))return Shade.Roof;if(name.Contains("brick"))return Shade.Brick;if(name.Contains("steel")||name.Contains("metal")||name.Contains("iron")||name.Contains("corrugated"))return Shade.Metal;if(name.Contains("plaster")||name.Contains("drywall")||name.Contains("white"))return Shade.Plaster;if(name.Contains("concrete")||name.Contains("cement")||name.Contains("cobble")||name.Contains("stone"))return Shade.Concrete;return Shade.Wood;
  }
 }
 internal static class LodStructureMesh
 {
  /// <summary>Part: the chunk of the tile that receives the next triangles.</summary>
  public interface ISink{int Part{set;}int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v);void Triangle(int a,int b,int c);}
  public static void Deck(ISink sink,LodStructures.Deck d)
  {
   float dx=d.X1-d.X0,dz=d.Z1-d.Z0,l=(float)Math.Sqrt(dx*dx+dz*dz);if(l<1e-3f)return;float nx=-dz/l*6.5f,nz=dx/l*6.5f,y0=d.Y0+1,y1=d.Y1+1;ushort tone=LodMass.Tone(LodMass.Shade.Deck);
   Quad(sink,tone,d.X0-nx,y0,d.Z0-nz,d.X0+nx,y0,d.Z0+nz,d.X1+nx,y1,d.Z1+nz,d.X1-nx,y1,d.Z1-nz,0,1,0);
   foreach(int side in new[]{-1,1}){float ax=d.X0+nx*side,az=d.Z0+nz*side,bx=d.X1+nx*side,bz=d.Z1+nz*side;if(side>0)Quad(sink,tone,ax,y0-1.5f,az,bx,y1-1.5f,bz,bx,y1+.6f,bz,ax,y0+.6f,az,nx,0,nz);else Quad(sink,tone,bx,y1-1.5f,bz,ax,y0-1.5f,az,ax,y0+.6f,az,bx,y1+.6f,bz,-nx,0,-nz);}
  }
  // Corners run clockwise as seen from the outside.
  private static void Quad(ISink sink,ushort tone,float ax,float ay,float az,float bx,float by,float bz,float cx,float cy,float cz,float dx,float dy,float dz,float nx,float ny,float nz)
  {
   float u=LodTone.U(tone),v=LodTone.V(tone);int a=sink.Put(ax,ay,az,nx,ny,nz,u,v),b=sink.Put(bx,by,bz,nx,ny,nz,u,v),c=sink.Put(cx,cy,cz,nx,ny,nz,u,v),d=sink.Put(dx,dy,dz,nx,ny,nz,u,v);sink.Triangle(a,b,c);sink.Triangle(a,c,d);
  }
  private struct Patch{public int From,To,Low,Part,Back;public LodMass.Mix Mix;public ushort Tone;}
  // A sloped piece of a wall, between two lines that rise evenly from A to B. Heights in sixteenths of a cell.
  private struct Slope{public int From,To,Low0,Low1,High0,High1,Part;public ushort Tone;}
  /// <summary>
  /// Roofs and facades of a building. cell: blocks per cell, a power of two; hidden: columns drawn or decided by something else;
  /// part: chunk that receives a column, or null for one part. Both in blocks from the corner of the building.
  /// </summary>
  public static void Mass(ISink sink,LodMass mass,float x0,float y0,float z0,float floor,int cell,Func<int,int,bool> hidden,Func<int,int,int> part=null)
  {
   while(mass.Scale<cell)mass=mass.Half();const int U=LodMass.Unit;
   int w=mass.Width,d=mass.Depth,scale=mass.Scale,tolerance=scale==1?26:scale==2?34:scale==4?48:66;int lowest=(int)Math.Floor((floor-y0)/scale),ground=Math.Max(0,lowest)*U;float fine=scale/(float)U;
   var drawn=new bool[w*d];var parts=new int[w*d];bool any=false;for(int z=0;z<d;z++)for(int x=0;x<w;x++){int bx=x*scale+scale/2,bz=z*scale+scale/2;if(mass.Top[z*w+x]<=Math.Max(0,lowest)||hidden!=null&&hidden(bx,bz))continue;drawn[z*w+x]=any=true;if(part!=null)parts[z*w+x]=part(bx,bz);}if(!any)return;
   Func<int,int,int,int> corner=(x,z,k)=>x<0||z<0||x>=w||z>=d||!drawn[z*w+x]?ground:Math.Max(ground,mass.Corner(x,z,k));
   // Roof: columns on one plane become one surface, level or not.
   var done=new bool[w*d];for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    int i=z*w+x;if(done[i]||!drawn[i])continue;int h=mass.Corner(x,z,0),sx=mass.Corner(x,z,1)-h,sz=mass.Corner(x,z,2)-h,h3=mass.Corner(x,z,3),ex=x+1,ez=z+1;ushort first=mass.Roof[i];var mix=new LodMass.Mix();float ax=x0+x*scale,az=z0+z*scale;sink.Part=parts[i];
    if(h3!=h+sx+sz)
    {
     // Outer and inner corners of roofs: two triangles along the ridge or valley.
     done[i]=true;float bx=ax+scale,bz=az+scale,y00=y0+h*fine,y10=y0+(h+sx)*fine,y01=y0+(h+sz)*fine,y11=y0+h3*fine;bool other=Math.Abs(sx-sz)<Math.Abs(h3-h);
     if(other){Triangle(sink,first,ax,y00,az,ax,y01,bz,bx,y10,az);Triangle(sink,first,ax,y01,bz,bx,y11,bz,bx,y10,az);}else{Triangle(sink,first,ax,y00,az,ax,y01,bz,bx,y11,bz);Triangle(sink,first,ax,y00,az,bx,y11,bz,bx,y10,az);}continue;
    }
    Func<int,int,bool> same=(kx,kz)=>{int k=kz*w+kx;if(done[k]||!drawn[k]||parts[k]!=parts[i])return false;int at=h+sx*(kx-x)+sz*(kz-z);return mass.Corner(kx,kz,0)==at&&mass.Corner(kx,kz,1)==at+sx&&mass.Corner(kx,kz,2)==at+sz&&mass.Corner(kx,kz,3)==at+sx+sz&&LodTone.Difference(mass.Roof[k],first)<=tolerance;};
    while(ex<w&&same(ex,z))ex++;for(;ez<d;ez++){bool all=true;for(int k=x;k<ex&&all;k++)all=same(k,ez);if(!all)break;}
    for(int j=z;j<ez;j++)for(int k=x;k<ex;k++){done[j*w+k]=true;mix.Add(mass.Roof[j*w+k]);}
    float cx=x0+ex*scale,cz=z0+ez*scale,rx=sx*(ex-x)*fine,rz=sz*(ez-z)*fine,y=y0+h*fine;Quad(sink,mix.Tone,ax,y,az,ax,y+rz,cz,cx,y+rx+rz,cz,cx,y+rx,az,-sx,U,-sz);
   }
   // Facades: every line of columns is one picture, cut into patches of nearly equal colour.
   for(int side=0;side<4;side++)
   {
    bool alongX=side>=LodMass.South;int lines=alongX?d:w,length=alongX?w:d,dx=LodMass.DX[side],dz=LodMass.DZ[side];var low=new int[length];var high=new int[length];var open=new List<Patch>();var next=new List<Patch>();var slopes=new List<Slope>();
    // Corners of the shared edge, own and of the neighbour, from the lower to the higher coordinate.
    int o0=side==LodMass.West?0:side==LodMass.East?1:side==LodMass.South?0:2,o1=side==LodMass.West?2:side==LodMass.East?3:side==LodMass.South?1:3,n0=side==LodMass.West?1:side==LodMass.East?0:side==LodMass.South?2:0,n1=side==LodMass.West?3:side==LodMass.East?2:side==LodMass.South?3:1;
    for(int line=0;line<lines;line++)
    {
     int from=int.MaxValue,to=0;slopes.Clear();bool deep=false;for(int a=0;a<length;a++)
     {
      int x=alongX?a:line,z=alongX?line:a;high[a]=0;low[a]=0;if(!drawn[z*w+x])continue;int a0=corner(x,z,o0),a1=corner(x,z,o1),b0=Math.Min(a0,corner(x+dx,z+dz,n0)),b1=Math.Min(a1,corner(x+dx,z+dz,n1));if(a0<=b0&&a1<=b1)continue;
      int full=Math.Min(a0,a1)/U,first=(Math.Max(b0,b1)+U-1)/U;
      if(full>first){low[a]=first;high[a]=full;from=Math.Min(from,first);to=Math.Max(to,full);if(a0>full*U||a1>full*U)Trim(mass,slopes,x,z,a,side,full*U,full*U,a0,a1,parts[z*w+x],tolerance);if(b0<first*U||b1<first*U)Trim(mass,slopes,x,z,a,side,b0,b1,first*U,first*U,parts[z*w+x],tolerance);}
      else Trim(mass,slopes,x,z,a,side,b0,b1,a0,a1,parts[z*w+x],tolerance);
     }
     foreach(var s in slopes){sink.Part=s.Part;Wall(sink,s.Tone,side,line,scale,x0,z0,0,s.From*scale,s.To*scale,Math.Max(floor,y0+s.Low0*fine),Math.Max(floor,y0+s.Low1*fine),Math.Max(floor,y0+s.High0*fine),Math.Max(floor,y0+s.High1*fine));}
     open.Clear();for(int y=from;y<to;y++)
     {
      next.Clear();for(int a=0;a<length;)
      {
       ushort tone;int back,x=alongX?a:line,z=alongX?line:a;if(!Seen(mass,x,y,z,side,low[a],high[a],out tone,out back)){a++;continue;}deep|=back>1;
       var patch=new Patch{From=a,Low=y,Tone=tone,Back=back,Part=parts[z*w+x]};patch.Mix.Add(tone);for(a++;a<length;a++){ushort other;int far;if(!Seen(mass,alongX?a:line,y,alongX?line:a,side,low[a],high[a],out other,out far)||far!=back||parts[alongX?line*w+a:a*w+line]!=patch.Part||LodTone.Difference(tone,other)>tolerance)break;patch.Mix.Add(other);}patch.To=a;next.Add(patch);
      }
      for(int i=0;i<open.Count;i++){var old=open[i];int match=next.FindIndex(p=>p.From==old.From&&p.To==old.To&&p.Back==old.Back&&p.Part==old.Part&&LodTone.Difference(p.Tone,old.Tone)<=tolerance);if(match<0){Emit(sink,old,y,side,line,scale,x0,y0,z0,floor);continue;}var p2=next[match];p2.Low=old.Low;p2.Tone=old.Tone;p2.Mix.Add(old.Mix);next[match]=p2;}
      var swap=open;open=next;next=swap;
     }
     foreach(var left in open)Emit(sink,left,to,side,line,scale,x0,y0,z0,floor);
     if(deep)Reveals(sink,mass,parts,side,line,low,high,from,to,x0,y0,z0,floor);
    }
   }
  }
  private static void Trim(LodMass mass,List<Slope> slopes,int x,int z,int a,int side,int low0,int low1,int high0,int high1,int part,int tolerance)
  {
   ushort tone;int back;if(!mass.Wall(x,Math.Max(0,(Math.Max(high0,high1)-1)/LodMass.Unit),z,side,out tone,out back))tone=mass.Roof[z*mass.Width+x];if(tone==LodTone.Open)tone=mass.Roof[z*mass.Width+x];
   // A gable is one line over many columns.
   for(int i=slopes.Count-1;i>=0&&i>=slopes.Count-2;i--){var s=slopes[i];int n=s.To-s.From;if(s.To!=a||s.Part!=part||s.Low1!=low0||s.High1!=high0||(low1-low0)*n!=s.Low1-s.Low0||(high1-high0)*n!=s.High1-s.High0||LodTone.Difference(s.Tone,tone)>tolerance)continue;s.To=a+1;s.Low1=low1;s.High1=high1;slopes[i]=s;return;}
   slopes.Add(new Slope{From=a,To=a+1,Low0=low0,Low1=low1,High0=high0,High1=high1,Part=part,Tone=tone});
  }
  private static bool Seen(LodMass mass,int x,int y,int z,int side,int low,int high,out ushort tone,out int back)
  {
   tone=0;back=0;if(y<low||y>=high)return false;
   // A neighbour drawn elsewhere uncovers a wall that has no colours of its own.
   if(!mass.Wall(x,y,z,side,out tone,out back))tone=mass.Roof[z*mass.Width+x];if(back<2)back=0;return tone!=LodTone.Open;
  }
  // The sides, floor and ceiling of a porch, a balcony or the space below a canopy. Only for cells of one block.
  private static void Reveals(ISink sink,LodMass mass,int[] parts,int side,int line,int[] low,int[] high,int from,int to,float x0,float y0,float z0,float floor)
  {
   bool alongX=side>=LodMass.South;int length=low.Length,rows=to-from;var back=new int[length*rows];var tones=new ushort[back.Length];for(int a=0;a<length;a++)for(int y=0;y<rows;y++){ushort tone;int b,x=alongX?a:line,z=alongX?line:a;bool seen=Seen(mass,x,y+from,z,side,low[a],high[a],out tone,out b);back[a*rows+y]=seen?b:tone==LodTone.Open&&y+from>=low[a]&&y+from<high[a]?99:0;tones[a*rows+y]=seen?tone:LodMass.Dark;}
   Func<int,int,int> depth=(a,y)=>a<0||a>=length||y<0||y>=rows?0:back[a*rows+y];Func<int,int> partOf=a=>parts[alongX?line*mass.Width+a:a*mass.Width+line];
   foreach(int step in new[]{-1,1})
   {
    // Sides: runs from below to above.
    for(int a=0;a<length;a++)for(int y=0;y<rows;){int b=depth(a,y),o=depth(a+step,y);if(b<2||b==99||o>=b){y++;continue;}int e=y+1;while(e<rows&&depth(a,e)==b&&depth(a+step,e)==o)e++;float l=Math.Max(floor,y0+from+y),h=y0+from+e;sink.Part=partOf(a);if(h>l)Reveal(sink,tones[a*rows+y],side,line,x0,z0,step<0?a:a+1,step<0?a:a+1,o,b,l,h,-step,0);y=e;}
    // Floor and ceiling: runs along the wall.
    for(int y=0;y<rows;y++)for(int a=0;a<length;){int b=depth(a,y),o=depth(a,y+step);if(b<2||b==99||o>=b){a++;continue;}int e=a+1,part=partOf(a);while(e<length&&depth(e,y)==b&&depth(e,y+step)==o&&partOf(e)==part)e++;float h=y0+from+(step<0?y:y+1);sink.Part=part;if(h>floor)Reveal(sink,tones[a*rows+y],side,line,x0,z0,a,e,o,b,h,h,0,-step);a=e;}
   }
  }
  // near and far: distance from the outline. along or up: direction the surface faces.
  private static void Reveal(ISink sink,ushort tone,int side,int line,float x0,float z0,int from,int to,int near,int far,float low,float high,int along,int up)
  {
   bool alongX=side>=LodMass.South;int s=side==LodMass.West||side==LodMass.South?1:-1;float plane=(alongX?z0:x0)+line+(s<0?1:0),p=plane+near*s,q=plane+far*s;
   var v=up!=0?new[]{from,low,p,to,low,p,to,low,q,from,low,q}:new[]{from,low,p,from,high,p,from,high,q,from,low,q};float nx=alongX?along:0,nz=alongX?0:along;var c=new float[12];for(int i=0;i<4;i++){float a=v[i*3],b=v[i*3+2];c[i*3]=alongX?x0+a:b;c[i*3+1]=v[i*3+1];c[i*3+2]=alongX?b:z0+a;}
   // The order of the corners follows from the side the surface has to face.
   float ux=c[3]-c[0],uy=c[4]-c[1],uz=c[5]-c[2],wx=c[6]-c[0],wy=c[7]-c[1],wz=c[8]-c[2];bool turn=(uy*wz-uz*wy)*nx+(uz*wx-ux*wz)*up+(ux*wy-uy*wx)*nz<0;int k1=turn?9:3,k3=turn?3:9;Quad(sink,tone,c[0],c[1],c[2],c[k1],c[k1+1],c[k1+2],c[6],c[7],c[8],c[k3],c[k3+1],c[k3+2],nx,up,nz);
  }
  private static void Triangle(ISink sink,ushort tone,float ax,float ay,float az,float bx,float by,float bz,float cx,float cy,float cz)
  {
   float ux=bx-ax,uy=by-ay,uz=bz-az,vx=cx-ax,vy=cy-ay,vz=cz-az,nx=uy*vz-uz*vy,ny=uz*vx-ux*vz,nz=ux*vy-uy*vx,u=LodTone.U(tone),v=LodTone.V(tone);int a=sink.Put(ax,ay,az,nx,ny,nz,u,v),b=sink.Put(bx,by,bz,nx,ny,nz,u,v),c=sink.Put(cx,cy,cz,nx,ny,nz,u,v);sink.Triangle(a,b,c);
  }
  private static void Emit(ISink sink,Patch p,int until,int side,int line,int scale,float x0,float y0,float z0,float floor)
  {
   float b=Math.Max(floor,y0+p.Low*scale),t=y0+until*scale;if(t<=b)return;sink.Part=p.Part;Wall(sink,p.Mix.Tone,side,line,scale,x0,z0,p.Back,p.From*scale,p.To*scale,b,b,t,t);
  }
  // Lower and upper height at the start and at the end of a piece of wall.
  private static void Wall(ISink sink,ushort tone,int side,int line,int scale,float x0,float z0,int back,float from,float to,float b0,float b1,float t0,float t1)
  {
   if(t0<=b0&&t1<=b1)return;
   if(side==LodMass.South){float z=z0+line*scale+back;Quad(sink,tone,x0+from,b0,z,x0+from,t0,z,x0+to,t1,z,x0+to,b1,z,0,0,-1);}
   else if(side==LodMass.North){float z=z0+(line+1)*scale-back;Quad(sink,tone,x0+to,b1,z,x0+to,t1,z,x0+from,t0,z,x0+from,b0,z,0,0,1);}
   else if(side==LodMass.West){float x=x0+line*scale+back;Quad(sink,tone,x,b1,z0+to,x,t1,z0+to,x,t0,z0+from,x,b0,z0+from,-1,0,0);}
   else{float x=x0+(line+1)*scale-back;Quad(sink,tone,x,b0,z0+from,x,t0,z0+from,x,t1,z0+to,x,b1,z0+to,1,0,0);}
  }
 }
 /// <summary>Counts and areas of one drawn building, for tests and tools.</summary>
 public sealed class LodStructureProbe
 {
  private sealed class Sink:LodStructureMesh.ISink{public readonly List<float> P=new List<float>(),N=new List<float>();public readonly List<int> I=new List<int>();public int Part{set{}}public int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v){P.Add(x);P.Add(y);P.Add(z);N.Add(nx);N.Add(ny);N.Add(nz);return P.Count/3-1;}public void Triangle(int a,int b,int c){I.Add(a);I.Add(b);I.Add(c);}}
  public int Triangles,Inward;public double UpArea,DownArea;
  public static LodStructureProbe Draw(LodMass mass,int cell)
  {
   var s=new Sink();LodStructureMesh.Mass(s,mass,0,0,0,-100,cell,null);var r=new LodStructureProbe{Triangles=s.I.Count/3};for(int i=0;i<s.I.Count;i+=3){int a=s.I[i]*3,b=s.I[i+1]*3,c=s.I[i+2]*3;double ux=s.P[b]-s.P[a],uy=s.P[b+1]-s.P[a+1],uz=s.P[b+2]-s.P[a+2],vx=s.P[c]-s.P[a],vy=s.P[c+1]-s.P[a+1],vz=s.P[c+2]-s.P[a+2],x=uy*vz-uz*vy,y=uz*vx-ux*vz,z=ux*vy-uy*vx,area=Math.Sqrt(x*x+y*y+z*z)/2;if(x*s.N[a]+y*s.N[a+1]+z*s.N[a+2]<-1e-6)r.Inward++;if(area>0&&y/(2*area)>.05)r.UpArea+=area;if(area>0&&y/(2*area)<-.05)r.DownArea+=area;}return r;
  }
 }
}
