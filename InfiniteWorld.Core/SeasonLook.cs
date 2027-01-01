using System;using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// Look of the broad-leaved trees at one moment, in few steps, so that a year causes few changes. The same numbers colour and thin the trees of
 /// the game, the trees of the near LOD and the pictures of the distant forest. Presentation only: no block and no mesh of the world depends on it.
 /// </summary>
 public struct SeasonLook:IEquatable<SeasonLook>
 {
  public const int ColourSteps=12,BareSteps=6;/// <summary>Share of leaves that stay in winter.</summary>
  public const double Left=.04;
  public readonly byte Spring,Autumn,Bare;
  public SeasonLook(int spring,int autumn,int bare){if(spring<0||spring>ColourSteps||autumn<0||autumn>ColourSteps||bare<0||bare>BareSteps)throw new ArgumentOutOfRangeException("spring");Spring=(byte)spring;Autumn=(byte)autumn;Bare=(byte)bare;}
  public bool Neutral{get{return Spring==0&&Autumn==0&&Bare==0;}}
  public bool Equals(SeasonLook o){return Spring==o.Spring&&Autumn==o.Autumn&&Bare==o.Bare;}public override bool Equals(object o){return o is SeasonLook&&Equals((SeasonLook)o);}public override int GetHashCode(){return Spring*10000+Autumn*100+Bare;}
  public override string ToString(){return "spring="+Spring+" autumn="+Autumn+" bare="+Bare;}
  /// <summary>The trees of a forest. Without seasons the trees are those of the game.</summary>
  public static SeasonLook Of(SeasonRecord s)
  {
   if(s==null)return new SeasonLook();double autumn,bare;SeasonClimate.Foliage(s,SeasonBiome.Forest,out autumn,out bare);double p=s.Progress,d=Math.Abs(p-.08),fresh=Math.Max(0,1-Math.Min(d,1-d)/.14);
   // Fallen leaves do not turn green again: what hangs on in winter keeps the colour of late autumn until spring.
   if(p>.66)autumn=Math.Min(1,(1-p)/.04);return new SeasonLook((int)Math.Round(fresh*ColourSteps),(int)Math.Round(autumn*ColourSteps),(int)Math.Round(bare*BareSteps));
  }
  /// <summary>Factors on red, green and blue of the leaf colours, as colours are stored in pictures. 1 changes nothing.</summary>
  public void Tint(out double r,out double g,out double b)
  {
   double s=Spring/(double)ColourSteps,a=Autumn/(double)ColourSteps,w=Bare/(double)BareSteps;r=1+.10*s;g=1+.14*s;b=1-.10*s;
   // Green over yellow to orange: red rises first, green falls later.
   double red=Math.Min(1,a*1.6),green=Math.Max(0,(a-.35)/.65);r*=1+1.15*red;g*=1-.38*green;b*=1-.45*a;
   // The few leaves of winter and the bark are grey brown.
   double grey=.75*w;r+=(1.12-r)*grey;g+=(.94-g)*grey;b+=(.88-b)*grey;
  }
  /// <summary>Share of leaves that hang on the tree.</summary>
  public double Leaves{get{return 1-(1-Left)*Bare/BareSteps;}}
  private static uint Mix(uint n){unchecked{n^=n>>16;n*=0x7feb352d;n^=n>>15;n*=0x846ca68b;return n^n>>16;}}
  private static double Chance(uint n){return Mix(n)/4294967296.0;}
  /// <summary>
  /// Colours and thins a picture of a tree, rows of RGBA. Only green pixels are leaves. Leaves go in small groups, always in the same order, so
  /// that a later step never brings back what has fallen.
  /// </summary>
  public void Paint(byte[] rgba,int width,bool colour=true)
  {
   if(rgba==null||width<1||rgba.Length%(width*4)!=0)throw new ArgumentException("picture");if(Neutral)return;double r=1,g=1,b=1;if(colour)Tint(out r,out g,out b);double leaves=Leaves;int cell=Math.Max(2,width/256);
   var tr=Table(r);var tg=Table(g);var tb=Table(b);for(int i=0,n=rgba.Length/4;i<n;i++)
   {
    int k=i*4;if(rgba[k+3]==0)continue;if(Bare>0&&Leaf(rgba[k],rgba[k+1],rgba[k+2])&&Chance((uint)(i%width/cell)*73856093u^(uint)(i/width/cell)*19349663u)>=leaves){rgba[k+3]=0;continue;}rgba[k]=tr[rgba[k]];rgba[k+1]=tg[rgba[k+1]];rgba[k+2]=tb[rgba[k+2]];
   }
  }
  private static byte[] Table(double f){var t=new byte[256];for(int i=0;i<256;i++)t[i]=(byte)Math.Max(0,Math.Min(255,i*f+.5));return t;}
  public static bool Leaf(byte r,byte g,byte b){return g>r+2&&g*20>b*23;}
  /// <summary>
  /// Groups of connected leaf triangles of a model: one number per triangle, or -1 for wood. The models of the game do not mark their leaves, so a
  /// group is a leaf if most of its surface shows green in the texture. uv: two numbers per vertex; rgba: rows from the bottom up.
  /// </summary>
  public static int[] Groups(int[] triangles,float[] uv,byte[] rgba,int width,int height)
  {
   if(rgba==null||width<1||rgba.Length!=width*height*4)throw new ArgumentException("picture");
   var parent=new int[uv.Length/2];for(int i=0;i<parent.Length;i++)parent[i]=i;Func<int,int> find=i=>{while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;};
   for(int i=0;i+2<triangles.Length;i+=3){int a=find(triangles[i]);for(int k=1;k<3;k++){int o=find(triangles[i+k]);if(o<a){parent[a]=o;a=o;}else parent[o]=a;}}
   var green=new Dictionary<int,int>();var result=new int[triangles.Length/3];for(int i=0;i<result.Length;i++)
   {
    int group=result[i]=find(triangles[i*3]),n=0;for(int k=0;k<4;k++)
    {
     double u=0,v=0,sum=0;for(int c=0;c<3;c++){int at=triangles[i*3+c]*2;double w=k==3||c==k?k==3?1:3:1;u+=uv[at]*w;v+=uv[at+1]*w;sum+=w;}u/=sum;v/=sum;u-=Math.Floor(u);v-=Math.Floor(v);int p=(Math.Min(height-1,(int)(v*height))*width+Math.Min(width-1,(int)(u*width)))*4;if(rgba[p+3]>=64)n+=Leaf(rgba[p],rgba[p+1],rgba[p+2])?1:-1;
    }
    int old;green.TryGetValue(group,out old);green[group]=old+n;
   }
   for(int i=0;i<result.Length;i++)if(green[result[i]]<=0)result[i]=-1;return result;
  }
  /// <summary>The triangles that remain. Wood always does.</summary>
  public int[] Thin(int[] triangles,int[] groups)
  {
   if(groups.Length*3!=triangles.Length)throw new ArgumentException("groups");if(Bare==0)return triangles;double leaves=Leaves;var keep=new List<int>(triangles.Length);for(int i=0;i<groups.Length;i++)if(groups[i]<0||Chance((uint)groups[i]*2654435761u)<leaves){keep.Add(triangles[i*3]);keep.Add(triangles[i*3+1]);keep.Add(triangles[i*3+2]);}return keep.ToArray();
  }
 }
}
