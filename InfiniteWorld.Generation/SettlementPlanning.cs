using System;
using System.Collections.Generic;
using InfiniteWorld.Core;

namespace InfiniteWorld.Generation
{
 public enum SettlementKind { Hamlet, Village, SmallTown, MediumTown }
 public enum SettlementZone { Residential, Commercial, Industrial, Outskirts }
 public sealed class SettlementLot
 {
  public readonly bool Occupied;public readonly string Id;public readonly long X,Z;public readonly int GroundY;
  public readonly int Width,Depth,Rotation;public readonly SettlementZone Zone;
  public SettlementLot(string id,long x,long z,int ground,int width,int depth,int rotation,SettlementZone zone,bool occupied=true)
  {Occupied=occupied;Id=id;X=x;Z=z;GroundY=ground;Width=width;Depth=depth;Rotation=rotation;Zone=zone;}
  public bool Contains(long x,long z,int margin=0){return (decimal)x>=X-Width/2-margin&&(decimal)x<X+(Width+1)/2+margin&&(decimal)z>=Z-Depth/2-margin&&(decimal)z<Z+(Depth+1)/2+margin;}
 }
 public sealed class SettlementPlan
 {
  public readonly long CellX,CellZ,X,Z;public readonly SettlementKind Kind;
  public readonly int HalfSize,Orientation,Spacing;public readonly double ReferenceHeight,SlopeX,SlopeZ;
  public readonly double[] ExitHeights;public readonly bool[] ExitValid;public readonly SettlementLot[] Lots;public readonly bool Accepted;public readonly string Rejection;
  public string Id{get{return "settlement-v1:"+CellX+":"+CellZ;}}
  internal SettlementPlan(long cx,long cz,long x,long z,SettlementKind kind,int half,int orientation,int spacing,double h,double sx,double sz,SettlementLot[] lots,bool accepted,string rejection,double[] exitHeights,bool[] exitValid)
  {ExitHeights=exitHeights;ExitValid=exitValid;CellX=cx;CellZ=cz;X=x;Z=z;Kind=kind;HalfSize=half;Orientation=orientation;Spacing=spacing;ReferenceHeight=h;SlopeX=sx;SlopeZ=sz;Lots=lots;Accepted=accepted;Rejection=rejection;}
  public double Plane(long x,long z){return ReferenceHeight+(double)((decimal)x-X)*SlopeX+(double)((decimal)z-Z)*SlopeZ;}
 }
 public struct SettlementSample
 {
  public double Weight,Height;public bool Reserved,Road,DirtRoad;public int RoadWidth;
  public SettlementPlan Settlement;public SettlementLot Lot;
 }
 /// <summary>Pure lazy regional plans; at most 32 resident cells, no native chunk work.</summary>
 public sealed class IweSettlementPlanner
 {
  public const string Version="settlements-regional-v2";public const int CellSize=4096,BlendWidth=128;
  private readonly RegionalWorldSettings settings;public readonly int DensityPercent;private readonly CoherentTerrainProvider terrain;private readonly object gate=new object();
  private readonly Dictionary<ChunkCoordinate,SettlementPlan> cache=new Dictionary<ChunkCoordinate,SettlementPlan>();
  private readonly Queue<ChunkCoordinate> fifo=new Queue<ChunkCoordinate>();
  public int CachedPlans{get{lock(gate)return cache.Count;}}
  public IweSettlementPlanner(CoherentTerrainProvider terrain,int densityPercent=65,RegionalWorldSettings settings=null){if(densityPercent<0||densityPercent>100)throw new ArgumentOutOfRangeException("densityPercent");this.settings=settings??RegionalWorldSettings.Default;DensityPercent=densityPercent;this.terrain=terrain??throw new ArgumentNullException("terrain");}
  private ulong Hash(long x,long z){return AdvancedWorldGenerator.Hash(x,z,terrain.Profile.Seed,440);}
  public SettlementPlan Plan(long cx,long cz){lock(gate){var key=new ChunkCoordinate(cx,cz);SettlementPlan p;if(cache.TryGetValue(key,out p))return p;p=Build(cx,cz);if(cache.Count==32)cache.Remove(fifo.Dequeue());fifo.Enqueue(key);cache.Add(key,p);return p;}}
  private SettlementPlan Build(long cx,long cz)
  {
   ulong hash=Hash(cx,cz);long x=checked(cx*CellSize+1024+(long)(hash%2048)),z=checked(cz*CellSize+1024+(long)((hash>>16)%2048));
   var kind=settings.Kind(hash>>32);int spacing=80+(int)((hash>>44)%3)*16;int half=((int)kind+1)*spacing,orientation=(int)((hash>>40)&1)*90;
   double mean=0,sx=0,sz=0,residual=double.MaxValue,grade=0,best=double.MaxValue;long selectedX=x,selectedZ=z;
   foreach(int offsetZ in new[]{-256,0,256})foreach(int offsetX in new[]{-256,0,256}){
    long px=checked(x+offsetX),pz=checked(z+offsetZ);double mh=0,ax=0,az=0,low=255,high=0;var heights=new double[25];int k=0;
    for(int iz=-2;iz<=2;iz++)for(int ix=-2;ix<=2;ix++){double h=terrain.Sample(checked(px+ix*half/2),checked(pz+iz*half/2)).Height;heights[k++]=h;mh+=h;low=Math.Min(low,h);high=Math.Max(high,h);ax+=ix*h;az+=iz*h;}
    mh/=25;ax/=25*half/1.0;az/=25*half/1.0;double g=Math.Sqrt(ax*ax+az*az);ax=Math.Max(-.025,Math.Min(.025,ax));az=Math.Max(-.025,Math.Min(.025,az));double error=0;k=0;for(int iz=-2;iz<=2;iz++)for(int ix=-2;ix<=2;ix++)error=Math.Max(error,Math.Abs(heights[k++]-(mh+ix*half/2*ax+iz*half/2*az)));
    double cost=error+g*50+(high-low)*.1;if(cost<best){best=cost;selectedX=px;selectedZ=pz;mean=mh;sx=ax;sz=az;residual=error;grade=g;}
   }
   x=selectedX;z=selectedZ;bool accepted=hash%100<(ulong)DensityPercent&&residual<=20&&grade<=.10&&mean>35&&mean<170;
   string id="settlement-v1:"+cx+":"+cz;var lots=new List<SettlementLot>();
   if(accepted){int count=half/spacing;for(int iz=-count;iz<count;iz++)for(int ix=-count;ix<count;ix++){
    long lx=checked(x+ix*spacing+spacing/2),lz=checked(z+iz*spacing+spacing/2);double elevation=mean+(lx-x)*sx+(lz-z)*sz;
    var zone=Math.Abs(ix)+Math.Abs(iz)<=1?SettlementZone.Commercial:(ix==count-1||(ix==-count&&AdvancedWorldGenerator.Hash(lx,lz,terrain.Profile.Seed,443)%3==0))?SettlementZone.Industrial:(ix==-count||iz==-count)&&AdvancedWorldGenerator.Hash(lx,lz,terrain.Profile.Seed,442)%2==0?SettlementZone.Outskirts:SettlementZone.Residential;
    lots.Add(new SettlementLot(id+":lot:"+ix+":"+iz,lx,lz,(int)Math.Round(elevation,MidpointRounding.AwayFromZero),spacing-16,spacing-16,orientation==90?(ix<0?3:1):(iz<0?2:0),zone,AdvancedWorldGenerator.Hash(lx,lz,terrain.Profile.Seed,447)%100<(ulong)settings.UrbanPoiDensity));
   }}
   var exits=new double[2];var validExits=new bool[2];for(int exit=0;exit<2;exit++){int side=exit==0?-1:1;long ex=checked(x+(orientation==0?side*(half+256):0)),ez=checked(z+(orientation==90?side*(half+256):0));exits[exit]=terrain.Sample(ex,ez).Height;double start=mean+side*half*(orientation==0?sx:sz);bool valid=Math.Abs(exits[exit]-start)<=25.6;
    for(int d=0;d<=256&&valid;d+=16){long gx=checked(x+(orientation==0?side*(half+d):0)),gz=checked(z+(orientation==90?side*(half+d):0));double deck=start+(exits[exit]-start)*d/256;if(Math.Abs(terrain.Sample(gx,gz).Height-deck)>12)valid=false;}validExits[exit]=valid;}
   return new SettlementPlan(cx,cz,x,z,kind,half,orientation,spacing,mean,sx,sz,lots.ToArray(),accepted,accepted?null:hash%100>=(ulong)DensityPercent?"density thinning":"terrain grade/earthworks",exits,validExits);
  }
  public SettlementPlan[] Nearby(long x,long z){long cx=CoordinateConverter.FloorDivide(x,CellSize),cz=CoordinateConverter.FloorDivide(z,CellSize);return new[]{Plan(cx,cz)};}
  private static double Smooth(double v){v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v);}
  public SettlementSample Sample(long x,long z)
  {
   var p=Plan(CoordinateConverter.FloorDivide(x,CellSize),CoordinateConverter.FloorDivide(z,CellSize));if(!p.Accepted)return default(SettlementSample);
   double dx=(double)((decimal)x-p.X),dz=(double)((decimal)z-p.Z),distance=Math.Max(Math.Abs(dx),Math.Abs(dz));
   double radius=Math.Sqrt(dx*dx+dz*dz);double weight=Smooth((p.HalfSize*1.415+BlendWidth-radius)/BlendWidth);
   var result=new SettlementSample{Weight=weight,Height=p.Plane(x,z),Settlement=p};
   if(distance<=p.HalfSize){double rx=Math.Abs(dx-Math.Round(dx/p.Spacing)*p.Spacing),rz=Math.Abs(dz-Math.Round(dz/p.Spacing)*p.Spacing);bool main=p.Orientation==0?Math.Abs(dz)<=5:Math.Abs(dx)<=5;result.Road=main||Math.Min(rx,rz)<=3;result.RoadWidth=main?10:6;result.Reserved=result.Road;
    // Find one lot arithmetically; avoid scanning the whole settlement per sample.
    int n=p.HalfSize/p.Spacing,ix=(int)Math.Floor(dx/p.Spacing)+n,iz=(int)Math.Floor(dz/p.Spacing)+n;
    if(ix>=0&&iz>=0&&ix<n*2&&iz<n*2){var lot=p.Lots[iz*n*2+ix];if(lot.Contains(x,z)){result.Lot=lot;result.Reserved=true;double edge=Math.Min(lot.Width/2-Math.Abs((double)((decimal)x-lot.X)),lot.Depth/2-Math.Abs((double)((decimal)z-lot.Z)));double flat=Smooth(edge/8);result.Height+=flat*(lot.GroundY-result.Height);}}
   }
   // Regional backbone owns city entrances and their continuous deck.
   return result;
  }
 }
}
