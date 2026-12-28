using System;using InfiniteWorld.Core;using System.Collections.Generic;using System.Collections.ObjectModel;
namespace InfiniteWorld.Generation
{
 public sealed class LakeIsland
 {
  public readonly long X,Z;public readonly double Radius,Height;
  internal LakeIsland(long x,long z,double radius,double height){X=x;Z=z;Radius=radius;Height=height;}
 }
 // A connected, terrain-constrained lake footprint. The signed shore field is
 // interpolated in global coordinates; chunks never own or round shorelines.
 public sealed class LakePlan
 {
  public const int Cell=16;public readonly long X,Z,MinX,MinZ;public readonly int GridSize;public readonly double WaterHeight,Radius,Area,MaximumDepth;
  public readonly ReadOnlyCollection<LakeIsland> Islands;private readonly float[] shore;
  private LakePlan(long x,long z,long minX,long minZ,int n,double water,double radius,double area,float[] shore,List<LakeIsland> islands){X=x;Z=z;MinX=minX;MinZ=minZ;GridSize=n;WaterHeight=water;Radius=radius;Area=area;this.shore=shore;Islands=islands.AsReadOnly();MaximumDepth=radius>=300?6:radius>=120?4:2.5;}
  private static double Smooth(double t){t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);}
  public double ShoreDistance(long x,long z)
  {
   double px=CoordinateConverter.Difference(x,MinX)/Cell,pz=CoordinateConverter.Difference(z,MinZ)/Cell;int ix=(int)Math.Floor(px),iz=(int)Math.Floor(pz);if(ix<0||iz<0||ix>=GridSize-1||iz>=GridSize-1)return -10000;double tx=px-ix,tz=pz-iz;
   return (shore[iz*GridSize+ix]*(1-tx)+shore[iz*GridSize+ix+1]*tx)*(1-tz)+(shore[(iz+1)*GridSize+ix]*(1-tx)+shore[(iz+1)*GridSize+ix+1]*tx)*tz;
  }
  public HydrologySample Sample(long x,long z,CoherentTerrainProvider terrain,bool dry,string id)
  {
   double d=ShoreDistance(x,z);if(d< -96)return new HydrologySample{WaterDistance=d};double island=-10000,landHeight=0;
   foreach(var item in Islands){double dx=CoordinateConverter.Difference(x,item.X),dz=CoordinateConverter.Difference(z,item.Z);double edge=item.Radius*(.85+.3*terrain.Noise(x,z,96,1463))-Math.Sqrt(dx*dx+dz*dz);if(edge>island){island=edge;landHeight=item.Height*Smooth(edge/(item.Radius*.65));}}
   if(island> -96&&island> -d){d=-island;if(d<=0)return new HydrologySample{Wet=false,WaterDistance=d,WaterHeight=WaterHeight,BedHeight=WaterHeight+landHeight,Weight=1,ReachId=id+":island"};}
   double depth=MaximumDepth*(1-Math.Exp(-Math.Max(0,d)/(MaximumDepth/.12)));double weight=d>=0?1:1-Smooth(-d/96);double bed=d>=0?WaterHeight-depth:WaterHeight+Math.Min(1.5,-d*.04);
   return new HydrologySample{Wet=!dry&&d>0,WaterDistance=dry?-1000000:d,WaterHeight=WaterHeight,BedHeight=bed,Weight=weight,ReachId=id+":lake"};
  }
  internal static LakePlan Build(CoherentTerrainProvider terrain,long x,long z,double water,double radius,long seed)
  {
   int half=(int)Math.Ceiling((radius*1.4+112)/Cell),n=half*2+1;long minX=checked(x-half*Cell),minZ=checked(z-half*Cell);var allowed=new bool[n*n];var filled=new bool[n*n];double angle=terrain.Noise(x,z,512,1450)*Math.PI*2,cs=Math.Cos(angle),sn=Math.Sin(angle);double aspect=.7+terrain.Noise(x,z,512,1451)*.4;var natural=terrain.Natural;
   for(int iz=1;iz<n-1;iz++)for(int ix=1;ix<n-1;ix++){long gx=checked(minX+ix*Cell),gz=checked(minZ+iz*Cell);double dx=(gx-x)*cs+(gz-z)*sn,dz=-(gx-x)*sn+(gz-z)*cs,edge=radius*(natural==null?.8+.35*terrain.Noise(gx,gz,192,1452):.93+.50*natural.Noise(gx,gz,(int)(radius*.8)+60,1452)+.20*natural.Noise(gx,gz,(int)(radius*.3)+40,1453));allowed[iz*n+ix]=dx*dx+dz*dz/(aspect*aspect)<edge*edge&&terrain.Height(gx,gz)-water<(natural==null?8:7);}
   int center=half*n+half;allowed[center]=true;var queue=new Queue<int>();queue.Enqueue(center);filled[center]=true;int cells=0;var offsets=new[]{-1,1,-n,n};
   while(queue.Count>0){int at=queue.Dequeue();cells++;int ix=at%n,iz=at/n;foreach(int offset in offsets){int next=at+offset;if(next<0||next>=filled.Length||!allowed[next]||filled[next]||Math.Abs(next%n-ix)+Math.Abs(next/n-iz)!=1)continue;filled[next]=true;queue.Enqueue(next);}}
   var distance=new float[n*n];for(int iz=0;iz<n;iz++)for(int ix=0;ix<n;ix++){int at=iz*n+ix;bool edge=ix==0||iz==0||ix==n-1||iz==n-1;if(edge&&natural!=null){distance[at]=1000000;continue;}/* The array border is no shoreline; release worlds keep their box-shaped banks. */for(int dz=-1;dz<=1&&!edge;dz++)for(int dx=-1;dx<=1;dx++)if(filled[at]!=filled[(iz+dz)*n+ix+dx]){edge=true;break;}distance[at]=edge?Cell*.5f:1000000;}
   for(int pass=0;pass<2;pass++){int direction=pass==0?1:-1;for(int iz=pass==0?0:n-1;iz>=0&&iz<n;iz+=direction)for(int ix=pass==0?0:n-1;ix>=0&&ix<n;ix+=direction){int at=iz*n+ix;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){int xx=ix+dx,zz=iz+dz;if(xx<0||zz<0||xx>=n||zz>=n||(dx==0&&dz==0))continue;distance[at]=Math.Min(distance[at],distance[zz*n+xx]+(float)(Cell*Math.Sqrt(dx*dx+dz*dz)));}}}
   for(int i=0;i<distance.Length;i++)if(!filled[i])distance[i]=-distance[i];var islands=new List<LakeIsland>();var plan=new LakePlan(x,z,minX,minZ,n,water,radius,cells*Cell*Cell,distance,islands);
   if(radius>=160&&AdvancedWorldGenerator.Hash(x,z,seed,1460)%100<45)for(int candidate=0;candidate<24&&islands.Count<(radius>=400?3:1);candidate++){ulong hash=AdvancedWorldGenerator.Hash(x,z,seed,1461+candidate);long ix=checked(x+(long)((int)(hash%1000)-500)*Cell*(half-3)/500),iz=checked(z+(long)((int)((hash>>16)%1000)-500)*Cell*(half-3)/500);double r=Math.Max(16,Math.Min(100,radius*(.08+(hash>>32)%8*.01)));double available=plan.ShoreDistance(ix,iz);r=Math.Min(r,available*.55);if(r<16||Math.Sqrt((double)(ix-x)*(ix-x)+(double)(iz-z)*(iz-z))<r*2||available<r*1.5)continue;bool overlap=false;foreach(var other in islands){double dx=ix-other.X,dz=iz-other.Z;if(dx*dx+dz*dz<(r+other.Radius+32)*(r+other.Radius+32))overlap=true;}if(!overlap)islands.Add(new LakeIsland(ix,iz,r,2+(hash>>40)%6));}
   return new LakePlan(x,z,minX,minZ,n,water,radius,cells*Cell*Cell,distance,islands);
  }
 }
}
