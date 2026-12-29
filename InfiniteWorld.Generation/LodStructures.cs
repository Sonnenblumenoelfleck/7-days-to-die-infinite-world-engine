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
 /// Outline of real blocks as a height per column, with the colour of every block that can
 /// be seen from outside: one tone per roof column and per block of each exposed wall.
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
  internal static readonly int[] DX={-1,1,0,0},DZ={0,0,-1,1};
  /// <summary>Top per column in cells above the base, 0 where nothing stands. A cell covers Scale blocks.</summary>
  public readonly int Width,Depth,Scale;public readonly byte[] Top;public readonly ushort[] Roof;
  // Walls of a column start at its offset: west, east, south, north, each from the lower neighbour upwards.
  private readonly int[] offsets;private readonly ushort[] walls;private LodMass half;
  private LodMass(int width,int depth,int scale,byte[] top,ushort[] roof,Func<int,int,int,int,ushort> wall)
  {
   if(width<1||depth<1||width>512||depth>512||top==null||roof==null||top.Length!=width*depth||roof.Length!=top.Length)throw new ArgumentException("LOD mass payload");Width=width;Depth=depth;Scale=scale;Top=top;Roof=roof;offsets=new int[top.Length];var list=new List<ushort>();
   for(int z=0;z<depth;z++)for(int x=0;x<width;x++){offsets[z*width+x]=list.Count;for(int side=0;side<4;side++)for(int y=Height(x+DX[side],z+DZ[side]);y<top[z*width+x];y++)list.Add(wall(x,y,z,side));}walls=list.ToArray();
  }
  public int Height(int x,int z){return x<0||z<0||x>=Width||z>=Depth?0:Top[z*Width+x];}
  /// <summary>Tone of an exposed wall block. False where the wall is covered by its neighbour.</summary>
  public bool Wall(int x,int y,int z,int side,out ushort tone)
  {
   int i=z*Width+x,top=Top[i],at=offsets[i];for(int s=0;s<side;s++)at+=Math.Max(0,top-Height(x+DX[s],z+DZ[s]));int low=Height(x+DX[side],z+DZ[side]);if(y<low||y>=top){tone=Dark;return false;}tone=walls[at+y-low];return true;
  }
  /// <summary>Compact copy for tools and tests.</summary>
  public byte[] Save(){using(var m=new System.IO.MemoryStream())using(var w=new System.IO.BinaryWriter(m)){w.Write(Width);w.Write(Depth);w.Write(Scale);w.Write(Top);foreach(var v in Roof)w.Write(v);w.Write(walls.Length);foreach(var v in walls)w.Write(v);return m.ToArray();}}
  public static LodMass Load(byte[] data){using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(data))){int w=r.ReadInt32(),d=r.ReadInt32(),s=r.ReadInt32();var top=r.ReadBytes(checked(w*d));var roof=new ushort[top.Length];for(int i=0;i<roof.Length;i++)roof[i]=r.ReadUInt16();int n=r.ReadInt32();var result=new LodMass(w,d,s,top,roof,(x,y,z,side)=>r.ReadUInt16());if(result.walls.Length!=n)throw new ArgumentException("LOD mass payload");return result;}}
  public long Bytes{get{return Top.Length*7L+walls.Length*2L+(half==null?0:half.Bytes);}}
  /// <summary>Reads columns from above and walls from outside. tone(x,y,z,side) returns a negative value for air, terrain and decoration, else a packed tone.</summary>
  public static LodMass Read(int width,int height,int depth,Func<int,int,int,int,int> tone)
  {
   var top=new byte[width*depth];var roof=new ushort[top.Length];for(int z=0;z<depth;z++)for(int x=0;x<width;x++)for(int y=Math.Min(254,height-1);y>=0;y--){int c=tone(x,y,z,Up);if(c<0)continue;top[z*width+x]=(byte)(y+1);roof[z*width+x]=(ushort)c;break;}
   return new LodMass(width,depth,1,top,roof,(x,y,z,side)=>
   {
    // Recessed walls, windows behind frames and porches: the first block seen from
    // outside counts. Nothing at all behind a roof edge stays open, as in the game.
    for(int k=0;;k++){int px=x-DX[side]*k,pz=z-DZ[side]*k;if(px<0||pz<0||px>=width||pz>=depth)return LodTone.Open;int c=tone(px,y,pz,side);if(c>=0)return k<=Reach?(ushort)c:Dark;}
   });
  }
  public static LodMass Read(int width,int height,int depth,Func<int,int,int,string> solid){return Read(width,height,depth,(x,y,z,side)=>{string name=solid(x,y,z);return name==null?-1:Tone(Classify(name));});}
  /// <summary>The same building with cells of twice the size; colours are averaged like the mip level of a texture.</summary>
  public LodMass Half()
  {
   if(half!=null)return half;int w=(Width+1)/2,d=(Depth+1)/2;var top=new byte[w*d];var roof=new ushort[w*d];for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    // A cell is as high as its built half, so thin masts vanish but walls and roofs stay.
    int count=0,total=0,high=0,sum=0;var tone=new Mix();for(int j=z*2;j<Math.Min(Depth,z*2+2);j++)for(int i=x*2;i<Math.Min(Width,x*2+2);i++){total++;int t=Top[j*Width+i];if(t==0)continue;count++;sum+=t;high=Math.Max(high,t);tone.Add(Roof[j*Width+i]);}
    if(count*2<total||count==0)continue;top[z*w+x]=(byte)Math.Max(1,((high+sum/count+1)/2+1)/2);roof[z*w+x]=tone.Tone;
   }
   half=new LodMass(w,d,Scale*2,top,roof,(x,y,z,side)=>
   {
    var tone=new Mix();int open=0;for(int k=0;k<2;k++)
    {
     // The two fine columns that form this face, then the two behind them.
     for(int j=0;j<2;j++){int fx=side==West?x*2+k:side==East?Math.Min(Width-1,x*2+1)-k:x*2+j,fz=side==South?z*2+k:side==North?Math.Min(Depth-1,z*2+1)-k:z*2+j;if(fx<0||fz<0||fx>=Width||fz>=Depth)continue;for(int fy=y*2;fy<y*2+2;fy++){ushort c;if(!Wall(fx,fy,fz,side,out c))continue;if(c==LodTone.Open)open++;else tone.Add(c);}}
     if(tone.Count+open>0)break;
    }
    return open>tone.Count?LodTone.Open:tone.Count>0?tone.Tone:roof[z*w+x];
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
  public interface ISink{int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v);void Triangle(int a,int b,int c);}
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
  private struct Patch{public int From,To,Low;public LodMass.Mix Mix;public ushort Tone;}
  /// <summary>Roofs and facades of a building. cell: blocks per cell, a power of two; hidden: columns drawn or decided by something else, in blocks.</summary>
  public static void Mass(ISink sink,LodMass mass,float x0,float y0,float z0,float floor,int cell,Func<int,int,bool> hidden)
  {
   while(mass.Scale<cell)mass=mass.Half();
   int w=mass.Width,d=mass.Depth,scale=mass.Scale,tolerance=scale==1?26:scale==2?34:scale==4?48:66;int lowest=(int)Math.Floor((floor-y0)/scale);
   var top=new int[w*d];int highest=0;for(int z=0;z<d;z++)for(int x=0;x<w;x++){int t=mass.Top[z*w+x];if(t<=Math.Max(0,lowest)||hidden!=null&&hidden(x*scale+scale/2,z*scale+scale/2))continue;top[z*w+x]=t;highest=Math.Max(highest,t);}if(highest==0)return;
   var done=new bool[w*d];for(int z=0;z<d;z++)for(int x=0;x<w;x++)
   {
    int i=z*w+x;if(done[i]||top[i]==0)continue;int t=top[i],ex=x+1,ez=z+1;ushort first=mass.Roof[i];var mix=new LodMass.Mix();Func<int,bool> same=k=>!done[k]&&top[k]==t&&LodTone.Difference(mass.Roof[k],first)<=tolerance;while(ex<w&&same(z*w+ex))ex++;for(;ez<d;ez++){bool all=true;for(int k=x;k<ex&&all;k++)all=same(ez*w+k);if(!all)break;}
    for(int j=z;j<ez;j++)for(int k=x;k<ex;k++){done[j*w+k]=true;mix.Add(mass.Roof[j*w+k]);}float ax=x0+x*scale,bx=x0+ex*scale,az=z0+z*scale,bz=z0+ez*scale,y=y0+t*scale;Quad(sink,mix.Tone,ax,y,az,ax,y,bz,bx,y,bz,bx,y,az,0,1,0);
   }
   // Facades: every line of columns is one picture, cut into patches of nearly equal colour.
   for(int side=0;side<4;side++)
   {
    bool alongX=side>=LodMass.South;int lines=alongX?d:w,length=alongX?w:d,dx=LodMass.DX[side],dz=LodMass.DZ[side];var low=new int[length];var high=new int[length];var open=new List<Patch>();var next=new List<Patch>();
    for(int line=0;line<lines;line++)
    {
     int from=int.MaxValue,to=0;for(int a=0;a<length;a++){int x=alongX?a:line,z=alongX?line:a,nx=x+dx,nz=z+dz;high[a]=top[z*w+x];low[a]=Math.Max(Math.Max(0,lowest),nx<0||nz<0||nx>=w||nz>=d?0:top[nz*w+nx]);if(high[a]<=low[a]){high[a]=0;continue;}from=Math.Min(from,low[a]);to=Math.Max(to,high[a]);}
     open.Clear();for(int y=from;y<to;y++)
     {
      next.Clear();for(int a=0;a<length;)
      {
       ushort tone;if(!Seen(mass,alongX?a:line,y,alongX?line:a,side,low[a],high[a],out tone)){a++;continue;}
       var patch=new Patch{From=a,Low=y,Tone=tone};patch.Mix.Add(tone);for(a++;a<length;a++){ushort other;if(!Seen(mass,alongX?a:line,y,alongX?line:a,side,low[a],high[a],out other)||LodTone.Difference(tone,other)>tolerance)break;patch.Mix.Add(other);}patch.To=a;next.Add(patch);
      }
      for(int i=0;i<open.Count;i++){var old=open[i];int match=next.FindIndex(p=>p.From==old.From&&p.To==old.To&&LodTone.Difference(p.Tone,old.Tone)<=tolerance);if(match<0){Emit(sink,old,y,side,line,scale,x0,y0,z0,floor);continue;}var p2=next[match];p2.Low=old.Low;p2.Tone=old.Tone;p2.Mix.Add(old.Mix);next[match]=p2;}
      var swap=open;open=next;next=swap;
     }
     foreach(var left in open)Emit(sink,left,to,side,line,scale,x0,y0,z0,floor);
    }
   }
  }
  private static bool Seen(LodMass mass,int x,int y,int z,int side,int low,int high,out ushort tone)
  {
   tone=0;if(y<low||y>=high)return false;
   // A neighbour drawn elsewhere uncovers a wall that has no colours of its own.
   if(!mass.Wall(x,y,z,side,out tone))tone=mass.Roof[z*mass.Width+x];return tone!=LodTone.Open;
  }
  private static void Emit(ISink sink,Patch p,int until,int side,int line,int scale,float x0,float y0,float z0,float floor)
  {
   float b=Math.Max(floor,y0+p.Low*scale),t=y0+until*scale;if(t<=b)return;float from=p.From*scale,to=p.To*scale;ushort tone=p.Mix.Tone;
   if(side==LodMass.South){float z=z0+line*scale;Quad(sink,tone,x0+from,b,z,x0+from,t,z,x0+to,t,z,x0+to,b,z,0,0,-1);}
   else if(side==LodMass.North){float z=z0+(line+1)*scale;Quad(sink,tone,x0+to,b,z,x0+to,t,z,x0+from,t,z,x0+from,b,z,0,0,1);}
   else if(side==LodMass.West){float x=x0+line*scale;Quad(sink,tone,x,b,z0+to,x,t,z0+to,x,t,z0+from,x,b,z0+from,-1,0,0);}
   else{float x=x0+(line+1)*scale;Quad(sink,tone,x,b,z0+from,x,t,z0+from,x,t,z0+to,x,b,z0+to,1,0,0);}
  }
 }
}
