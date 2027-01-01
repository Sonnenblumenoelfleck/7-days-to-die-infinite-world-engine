using System;
using System.Collections.Generic;
using System.Threading;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// The lowest detail level of one installed tree model: a picture that shows the real tree
 /// from several sides, and the planes it is mapped to. Read from the running game only.
 /// </summary>
 public sealed class LodImpostorSource
 {
  public readonly int Width,Height;
  /// <summary>RGBA rows from the bottom up.</summary>
  public readonly byte[] Rgba;
  /// <summary>Three metres per vertex relative to the root of the tree, and its texture coordinates.</summary>
  public readonly float[] Positions,Uv;
  public LodImpostorSource(int width,int height,byte[] rgba,float[] positions,float[] uv){if(width<4||height<4||rgba==null||rgba.Length!=width*height*4||positions==null||uv==null||positions.Length<18||positions.Length%18!=0||uv.Length*3!=positions.Length*2)throw new ArgumentException("LOD impostor source");Width=width;Height=height;Rgba=rgba;Positions=positions;Uv=uv;}
 }
 /// <summary>One upright picture: extent in metres along its plane, height range, and place in the sheet.</summary>
 public struct LodImpostorView{public float Left,Right,Bottom,Top,DirX,DirZ,U0,V0,U1,V1;}
 /// <summary>Pictures of one species: crossing views of the single tree, four of them close by if the model offers as many, and a row of four trees for far tiles.</summary>
 public sealed class LodImpostor{public LodImpostorView First,Second,Third,Fourth,Grove;public bool Full;}
 /// <summary>Changed rectangle of one mip level of the sheet, rows from the bottom up.</summary>
 public sealed class LodImpostorPatch{public int Level,X,Y,Width,Height;public byte[] Rgba;}
 /// <summary>
 /// All tree pictures of the distant view in one texture. Far trees are crossing planes that
 /// show the installed model itself, therefore species, crown, trunk and gaps stay what they are.
 /// </summary>
 public sealed class LodImpostorSheet
 {
  public const int Size=2048,MipCount=6;public const float Cutoff=.35f;private const int Align=32,Largest=256,Row=128;/// <summary>Height of the largest picture of a single tree in texels.</summary>
  public int Single{get;private set;}
  /// <summary>RGBA texels per mip level, rows from the bottom up. Levels do not bleed between pictures.</summary>
  public readonly byte[][] Mips;
  /// <summary>One entry per LodSpecies; null where the installed game offers no such model.</summary>
  public readonly LodImpostor[] Species;public readonly int Models;
  /// <summary>The material draws both sides of a plane. Otherwise the mesh contains both.</summary>
  public bool TwoSided;
  private LodImpostorSheet(byte[][] mips,LodImpostor[] species,int models){Mips=mips;Species=species;Models=models;}
  public LodImpostor Of(int species){return species<0||species>=Species.Length?null:Species[species];}

  private struct Plane{public double DirX,DirZ,Min,Max,Low,High,Us,Uy,U,Vs,Vy,V;}
  private sealed class Picture{public int Width,Height,X,Y;public float[] Texels;public LodImpostorView View;}
  private sealed class Model{public Picture First,Second,Third,Fourth,Grove;public int Other,Three=-1,Four=-1;public IEnumerable<Picture> All{get{foreach(var p in new[]{First,Second,Third,Fourth,Grove})if(p!=null)yield return p;}}}
  private Model[] built;
  /// <summary>models: source per species or -1; scales: size of the species relative to its source.</summary>
  public static LodImpostorSheet Build(IList<LodImpostorSource> sources,int[] models,float[] scales,CancellationToken token)
  {
   // Four views where they fit without making every picture coarse; otherwise two.
   return Build(sources,models,scales,true,160,token)??Build(sources,models,scales,false,64,token);
  }
  private static LodImpostorSheet Build(IList<LodImpostorSource> sources,int[] models,float[] scales,bool full,int least,CancellationToken token)
  {
   if(models.Length!=LodSpecies.All.Length||scales.Length!=models.Length)throw new ArgumentException("LOD impostor species");var used=new HashSet<int>(models);
   for(int single=Largest;single>=least;single-=32)
   {
    var built=new Model[sources.Count];var pictures=new List<Picture>();for(int i=0;i<sources.Count;i++)
    {
     token.ThrowIfCancellationRequested();if(sources[i]==null||!used.Contains(i))continue;var planes=Planes(sources[i]);if(planes.Count==0)continue;
     // The view that stands most upright on the first one completes the cross.
     int other=0;double best=2;for(int k=1;k<planes.Count;k++){double dot=Math.Abs(planes[0].DirX*planes[k].DirX+planes[0].DirZ*planes[k].DirZ);if(dot<best-.01){best=dot;other=k;}}
     var m=new Model{First=Draw(sources[i],planes[0],single),Second=Draw(sources[i],planes[other],single)};if(Coverage(m.First.Texels)<.01||Coverage(m.Second.Texels)<.01)continue;m.Grove=Grove(sources[i],planes[0],planes[other],single*Row/Largest);m.Other=other;built[i]=m;if(full){int third=-1,fourth=-1;double skew=.45;for(int k=1;k<planes.Count;k++){if(k==other)continue;double dot=planes[0].DirX*planes[k].DirX+planes[0].DirZ*planes[k].DirZ,side=dot*(planes[other].DirX*planes[k].DirX+planes[other].DirZ*planes[k].DirZ);if(Math.Abs(side)<skew*.5)continue;if(side>0&&third<0)third=k;else if(side<0&&fourth<0)fourth=k;}if(third>0&&fourth>0){m.Third=Draw(sources[i],planes[third],single);m.Fourth=Draw(sources[i],planes[fourth],single);if(Coverage(m.Third.Texels)<.01||Coverage(m.Fourth.Texels)<.01)m.Third=m.Fourth=null;else{m.Three=third;m.Four=fourth;pictures.Add(m.Third);pictures.Add(m.Fourth);}}}
     pictures.Add(m.First);pictures.Add(m.Second);pictures.Add(m.Grove);
    }
    if(pictures.Count==0){if(full)break;return null;}if(!Pack(pictures))continue;
    var mips=new byte[MipCount][];for(int level=0;level<MipCount;level++)mips[level]=new byte[(Size>>level)*(Size>>level)*4];foreach(var p in pictures){token.ThrowIfCancellationRequested();Write(p,mips);p.View.U0=p.X/(float)Size;p.View.V0=p.Y/(float)Size;p.View.U1=(p.X+p.Width)/(float)Size;p.View.V1=(p.Y+p.Height)/(float)Size;}
    var species=new LodImpostor[models.Length];int count=0;for(int i=0;i<models.Length;i++){if(models[i]<0||built[models[i]]==null||!(scales[i]>.05f&&scales[i]<20))continue;var m=built[models[i]];count++;species[i]=new LodImpostor{First=Scaled(m.First.View,scales[i]),Second=Scaled(m.Second.View,scales[i]),Grove=Scaled(m.Grove.View,scales[i])};if(m.Third!=null){species[i].Full=true;species[i].Third=Scaled(m.Third.View,scales[i]);species[i].Fourth=Scaled(m.Fourth.View,scales[i]);}}
    int used4=0;foreach(var m in built)if(m!=null){used4++;foreach(var p in m.All)p.Texels=null;}return new LodImpostorSheet(mips,species,used4){Single=single,built=built};
   }
   if(full)return null;throw new InvalidOperationException("LOD impostor sheet is full");
  }
  /// <summary>
  /// Draws one model anew from a changed picture of the same size. Place and extent in the sheet stay, so no mesh changes. Returns the changed
  /// parts of all mip levels, or null if the picture does not fit. One call at a time; may run on a worker.
  /// </summary>
  public List<LodImpostorPatch> Repaint(int model,LodImpostorSource source,CancellationToken token)
  {
   var old=model<0||model>=built.Length?null:built[model];if(old==null)return null;var planes=Planes(source);if(planes.Count<=Math.Max(old.Other,Math.Max(old.Three,old.Four)))return null;
   var fresh=new Model{First=Draw(source,planes[0],Single),Second=Draw(source,planes[old.Other],Single),Grove=Grove(source,planes[0],planes[old.Other],Single*Row/Largest)};if(old.Third!=null){fresh.Third=Draw(source,planes[old.Three],Single);fresh.Fourth=Draw(source,planes[old.Four],Single);}
   var before=new List<Picture>(old.All);var after=new List<Picture>(fresh.All);for(int i=0;i<after.Count;i++){if(after[i].Width!=before[i].Width||after[i].Height!=before[i].Height)return null;after[i].X=before[i].X;after[i].Y=before[i].Y;}
   var result=new List<LodImpostorPatch>();foreach(var p in after)
   {
    token.ThrowIfCancellationRequested();Write(p,Mips);for(int level=0;level<Mips.Length;level++){int w=p.Width>>level,h=p.Height>>level,x=p.X>>level,y=p.Y>>level,size=Size>>level;if(w<1||h<1)continue;var part=new byte[w*h*4];for(int row=0;row<h;row++)Buffer.BlockCopy(Mips[level],((y+row)*size+x)*4,part,row*w*4,w*4);result.Add(new LodImpostorPatch{Level=level,X=x,Y=y,Width=w,Height=h,Rgba=part});}
   }
   return result;
  }
  private static LodImpostorView Scaled(LodImpostorView v,float s){v.Left*=s;v.Right*=s;v.Bottom*=s;v.Top*=s;return v;}
  // Six vertices per view: two columns of three. Their mapping is affine, also where the outline is trimmed.
  private static List<Plane> Planes(LodImpostorSource source)
  {
   var result=new List<Plane>();var p=source.Positions;for(int g=0;g+18<=p.Length;g+=18)
   {
    double cx=0,cz=0,low=double.MaxValue,high=double.MinValue;for(int i=0;i<6;i++){cx+=p[g+i*3]/6;cz+=p[g+i*3+2]/6;low=Math.Min(low,p[g+i*3+1]);high=Math.Max(high,p[g+i*3+1]);}double dx=0,dz=0,far=0;for(int i=0;i<6;i++){double x=p[g+i*3]-cx,z=p[g+i*3+2]-cz,l=x*x+z*z;if(l>far){far=l;dx=x;dz=z;}}double length=Math.Sqrt(far);if(length<.05||high-low<length*.5)continue;dx/=length;dz/=length;
    var plane=new Plane{DirX=dx,DirZ=dz,Low=low,High=high,Min=double.MaxValue,Max=double.MinValue};bool flat=true;var a=new double[3,5];for(int i=0;i<6;i++)
    {
     double x=p[g+i*3],y=p[g+i*3+1],z=p[g+i*3+2],s=x*dx+z*dz;if(Math.Abs((x-cx)*dz-(z-cz)*dx)>length*.1)flat=false;plane.Min=Math.Min(plane.Min,s);plane.Max=Math.Max(plane.Max,s);var row=new[]{s,y,1.0,source.Uv[g/3*2+i*2],source.Uv[g/3*2+i*2+1]};for(int r=0;r<3;r++)for(int c=0;c<5;c++)a[r,c]+=row[r]*row[c];
    }
    if(!flat||!Solve(a))continue;plane.Us=a[0,3];plane.Uy=a[1,3];plane.U=a[2,3];plane.Vs=a[0,4];plane.Vy=a[1,4];plane.V=a[2,4];result.Add(plane);
   }
   return result;
  }
  private static bool Solve(double[,] a)
  {
   for(int c=0;c<3;c++){int pivot=c;for(int r=c+1;r<3;r++)if(Math.Abs(a[r,c])>Math.Abs(a[pivot,c]))pivot=r;if(Math.Abs(a[pivot,c])<1e-9)return false;for(int k=0;k<5;k++){double t=a[c,k];a[c,k]=a[pivot,k];a[pivot,k]=t;}for(int r=0;r<3;r++){if(r==c)continue;double f=a[r,c]/a[c,c];for(int k=c;k<5;k++)a[r,k]-=f*a[c,k];}}for(int r=0;r<3;r++)for(int k=3;k<5;k++)a[r,k]/=a[r,r];return true;
  }
  private static int Up(double pixels){return Math.Max(Align,(int)Math.Ceiling(pixels/Align)*Align);}
  private static Picture Draw(LodImpostorSource source,Plane plane,int size)
  {
   double width=plane.Max-plane.Min,height=plane.High-plane.Low,scale=Math.Min((size-2)/height,(size-2)/width);var p=new Picture{Width=Math.Min(size,Up(width*scale+2)),Height=Math.Min(size,Up(height*scale+2))};
   // The unused border becomes part of the plane, so a metre stays a metre.
   double cx=(plane.Min+plane.Max)/2,left=cx-p.Width/scale/2,bottom=plane.Low-1/scale;p.View=new LodImpostorView{Left=(float)left,Right=(float)(left+p.Width/scale),Bottom=(float)bottom,Top=(float)(bottom+p.Height/scale),DirX=(float)plane.DirX,DirZ=(float)plane.DirZ};p.Texels=new float[p.Width*p.Height*4];Paint(p,source,plane,scale,left,bottom,0,1,false);return p;
  }
  private static Picture Grove(LodImpostorSource source,Plane a,Plane b,int size)
  {
   double crown=Math.Max(a.Max-a.Min,b.Max-b.Min),height=Math.Max(a.High-a.Low,b.High-b.Low),scale=(size-2)/(height*1.06),spacing=Math.Max(crown*.78,Align/scale),length=spacing*4;while(Up(length*scale)>Size/4)scale*=.8;
   var p=new Picture{Width=Up(length*scale),Height=Up(height*1.06*scale+2)};double bottom=Math.Min(a.Low,b.Low)-1/scale;length=p.Width/scale;p.View=new LodImpostorView{Left=(float)(-length/2),Right=(float)(length/2),Bottom=(float)bottom,Top=(float)(bottom+p.Height/scale),DirX=(float)a.DirX,DirZ=(float)a.DirZ};p.Texels=new float[p.Width*p.Height*4];
   double[] at={.62,.12,.88,.37},grow={.86,1.05,.94,1};for(int i=0;i<4;i++)Paint(p,source,(i&1)==0?a:b,scale,-length/2,bottom,(at[i]-.5)*length,grow[i],i>1);return p;
  }
  // Averages the source below each texel; colours are weighted by their alpha.
  private static void Paint(Picture p,LodImpostorSource source,Plane plane,double scale,double left,double bottom,double offset,double grow,bool mirror)
  {
   double middle=(plane.Min+plane.Max)/2,step=1/(scale*grow);double texels=Math.Max(Math.Abs(plane.Us*source.Width)+Math.Abs(plane.Vs*source.Height),Math.Abs(plane.Uy*source.Width)+Math.Abs(plane.Vy*source.Height))*step;int n=Math.Max(1,Math.Min(4,(int)Math.Ceiling(texels)));
   for(int py=0;py<p.Height;py++)for(int px=0;px<p.Width;px++)
   {
    double r=0,g=0,b=0,alpha=0;for(int j=0;j<n;j++)for(int i=0;i<n;i++)
    {
     double s=(left+(px+(i+.5)/n)/scale-offset)/grow,y=(bottom+(py+(j+.5)/n)/scale)/grow;if(offset==0&&grow==1){}else s+=middle;if(mirror)s=2*middle-s;if(s<plane.Min||s>plane.Max||y<plane.Low||y>plane.High)continue;
     int u=(int)((plane.Us*s+plane.Uy*y+plane.U)*source.Width),v=(int)((plane.Vs*s+plane.Vy*y+plane.V)*source.Height);if(u<0||v<0||u>=source.Width||v>=source.Height)continue;int at=(v*source.Width+u)*4;double w=source.Rgba[at+3]/255.0;alpha+=w;r+=source.Rgba[at]*w;g+=source.Rgba[at+1]*w;b+=source.Rgba[at+2]*w;
    }
    if(alpha<=0)continue;double full=n*n,cover=alpha/full;
    // Lower branches receive less light from the sky; the flat plane itself cannot know that.
    double height=((bottom+(py+.5)/scale)/grow-plane.Low)/(plane.High-plane.Low),sky=.76+.28*Math.Max(0,Math.Min(1,height));r*=sky;g*=sky;b*=sky;int k=(py*p.Width+px)*4;double keep=1-cover;// premultiplied, new tree in front
    p.Texels[k]=(float)(r/full+p.Texels[k]*keep);p.Texels[k+1]=(float)(g/full+p.Texels[k+1]*keep);p.Texels[k+2]=(float)(b/full+p.Texels[k+2]*keep);p.Texels[k+3]=(float)(cover+p.Texels[k+3]*keep);
   }
  }
  private static double Coverage(float[] texels){int n=0;for(int i=3;i<texels.Length;i+=4)if(texels[i]>=Cutoff)n++;return n/(double)(texels.Length/4);}
  private static bool Pack(List<Picture> pictures)
  {
   var order=new List<Picture>(pictures);order.Sort((a,b)=>{int c=b.Height.CompareTo(a.Height);if(c==0)c=b.Width.CompareTo(a.Width);return c!=0?c:pictures.IndexOf(a)-pictures.IndexOf(b);});int x=0,y=0,row=0;foreach(var p in order){if(x+p.Width>Size){x=0;y+=row;row=0;}if(p.Width>Size||y+p.Height>Size)return false;p.X=x;p.Y=y;x+=p.Width;row=Math.Max(row,p.Height);}return true;
  }
  private static void Write(Picture p,byte[][] mips)
  {
   var texels=p.Texels;int w=p.Width,h=p.Height;double full=Coverage(texels);double mr=0,mg=0,mb=0,ma=0;for(int i=0;i<texels.Length;i+=4){mr+=texels[i];mg+=texels[i+1];mb+=texels[i+2];ma+=texels[i+3];}
   for(int level=0;level<mips.Length;level++)
   {
    if(level>0){int nw=w/2,nh=h/2;var next=new float[nw*nh*4];for(int y=0;y<nh;y++)for(int x=0;x<nw;x++)for(int c=0;c<4;c++)next[(y*nw+x)*4+c]=(texels[(y*2*w+x*2)*4+c]+texels[(y*2*w+x*2+1)*4+c]+texels[((y*2+1)*w+x*2)*4+c]+texels[((y*2+1)*w+x*2+1)*4+c])/4;texels=next;w=nw;h=nh;}
    // Averaging alpha would thin crowns out with distance; keep the covered area instead.
    double gain=1;if(level>0){double low=.25,high=8;for(int i=0;i<12;i++){gain=(low+high)/2;int n=0;for(int k=3;k<texels.Length;k+=4)if(texels[k]*gain>=Cutoff)n++;if(n<full*(texels.Length/4))low=gain;else high=gain;}}
    int size=Size>>level,ox=p.X>>level,oy=p.Y>>level;var target=mips[level];for(int y=0;y<h;y++)for(int x=0;x<w;x++)
    {
     int i=(y*w+x)*4,o=((oy+y)*size+ox+x)*4;double a=texels[i+3],r=mr/ma,g=mg/ma,b=mb/ma;
     // Clear texels carry the colour of their surroundings, so filtered edges get no halo.
     if(a>.02){r=texels[i]/a;g=texels[i+1]/a;b=texels[i+2]/a;}else{double sr=0,sg=0,sb=0,sa=0;for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++){int nx=x+dx,ny=y+dy;if(nx<0||ny<0||nx>=w||ny>=h)continue;int k=(ny*w+nx)*4;sr+=texels[k];sg+=texels[k+1];sb+=texels[k+2];sa+=texels[k+3];}if(sa>.02){r=sr/sa;g=sg/sa;b=sb/sa;}}
     // Side and upper borders stay clear: neighbours in the sheet never show through.
     bool edge=x==0||x==w-1||y==h-1;target[o]=Byte(r);target[o+1]=Byte(g);target[o+2]=Byte(b);target[o+3]=edge?(byte)0:Byte(a*gain*255);
    }
   }
  }
  private static byte Byte(double v){return (byte)(v<0?0:v>255?255:v+.5);}
 }
}
