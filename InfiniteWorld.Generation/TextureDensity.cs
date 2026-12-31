using System;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// What Mesh.RecalculateUVDistributionMetrics finds for one set of texture coordinates: how much ground one unit of a texture covers. Unity needs it to
 /// choose the size of streamed textures and works it out on the main thread, longer than everything else a new mesh costs. The rules were found by
 /// measuring in Unity 2022.3.62 (457 meshes, real ones and parts of them) and are compared with it again by the probes "performance-*": a triangle
 /// counts if it has an extent in the texture, at least .001 square metres and no corner below five degrees. If the sizes differ much, those far below
 /// the usual size do not count either; the usual size is that of all triangles without the smallest tenth. The result is the mean of what counts plus
 /// its spread upwards.
 /// </summary>
 public sealed class TextureDensity
 {
  private const float Smallest=.001f;private const double Even=.1;private static readonly double Sharp=Math.Sin(5*Math.PI/180);private float[] areas=new float[0],ratios=new float[0],sorted=new float[0];
  /// <summary>Unity's value for a mesh on which nothing can be measured.</summary>
  public const float None=1;
  private int count,at,used;private double least;
  /// <summary>First all triangles of the mesh in the world, then Ready; then for each texture Begin, its area for every triangle in the same order, and End.</summary>
  public void Mesh(int triangles){count=0;if(areas.Length<triangles){int n=Math.Max(triangles,areas.Length*2);areas=new float[n];ratios=new float[n];sorted=new float[n];}}
  /// <summary>One triangle by two of its sides.</summary>
  public void World(float ax,float ay,float az,float bx,float by,float bz)
  {
   double x=(double)ay*bz-(double)az*by,y=(double)az*bx-(double)ax*bz,z=(double)ax*by-(double)ay*bx,twice=Math.Sqrt(x*x+y*y+z*z);float area=(float)(twice*.5);sorted[count]=area;
   if(area>=Smallest){double cx=bx-ax,cy=by-ay,cz=bz-az,a=(double)ax*ax+(double)ay*ay+(double)az*az,b=(double)bx*bx+(double)by*by+(double)bz*bz,c=cx*cx+cy*cy+cz*cz;
    // The smallest corner lies between the two longer sides.
    double longer=a*b*c/Math.Min(a,Math.Min(b,c));if(twice*twice<Sharp*Sharp*longer)area=-1;}
   areas[count++]=area;
  }
  public void Ready()
  {
   least=Smallest;if(count==0)return;int skip=count/10;Select(sorted,count,skip);double sum=0;for(int i=skip;i<count;i++)sum+=sorted[i];double mean=sum/(count-skip),low=0;int n=0;for(int i=skip;i<count;i++)if(sorted[i]<mean){double d=sorted[i]-mean;low+=d*d;n++;}
   double spread=n==0?0:Math.Sqrt(low/n);if(spread>Even)least=Math.Max(Smallest,mean-spread);
  }
  public void Begin(){at=used=0;}
  public void Texture(float area){float world=areas[at++];if(area>=1e-9f&&world>=least)ratios[used++]=world/area;}
  public float End()
  {
   if(used==0)return None;double sum=0;for(int i=0;i<used;i++)sum+=ratios[i];double mean=sum/used,high=0;int n=0;for(int i=0;i<used;i++)if(ratios[i]>mean){double d=ratios[i]-mean;high+=d*d;n++;}return (float)(mean+(n==0?0:Math.Sqrt(high/n)));
  }
  // The "first" smallest numbers come to the front, in no order.
  private static void Select(float[] a,int count,int first)
  {
   int l=0,r=count-1;if(first<=0||first>=count)return;while(l<r)
   {
    float p=a[l+(r-l)/2];int i=l,j=r;while(i<=j){while(a[i]<p)i++;while(a[j]>p)j--;if(i<=j){float t=a[i];a[i]=a[j];a[j]=t;i++;j--;}}
    if(first<=j)r=j;else if(first>=i)l=i;else return;
   }
  }
 }
}
