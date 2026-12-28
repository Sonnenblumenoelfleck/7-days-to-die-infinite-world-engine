using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Finite endorheic catchments, not a claim of globally solved drainage.
 // Canonical 4096m catchments contain complete source-to-lake networks; ordinary
 // chunk/region boundaries have no influence on routing or ownership.
 public sealed class RiverReach
 {
  public readonly string Id;public readonly long X0,Z0,X1,Z1;public readonly double Water0,Water1,Width,Depth;public readonly int SourceCount;
  internal RiverReach(string id,long x,long z,long xx,long zz,double y,double yy,double width,double depth,int count){Id=id;X0=x;Z0=z;X1=xx;Z1=zz;Water0=y;Water1=yy;Width=width;Depth=depth;SourceCount=count;}
 }
 public struct HydrologySample
 {
  public bool Wet;public double WaterDistance;public double WaterHeight,BedHeight,Weight;public string ReachId;
 }
 public sealed class CatchmentPlan
 {
  public readonly LakePlan Lake;public readonly bool IsDry;public readonly string Id;public readonly long LakeX,LakeZ;public readonly double LakeHeight,LakeRadius;public readonly ReadOnlyCollection<RiverReach> Reaches;public readonly int RejectedSources;internal readonly HydrologyPlanner.ReachIndex Index;
  internal CatchmentPlan(string id,long x,long z,double y,double radius,List<RiverReach> reaches,int rejected,bool dry=false,LakePlan lakePlan=null,HydrologyPlanner.ReachIndex index=null){Index=index;Lake=lakePlan;IsDry=dry;Id=id;LakeX=x;LakeZ=z;LakeHeight=y;LakeRadius=radius;Reaches=reaches.AsReadOnly();RejectedSources=rejected;}
 }
 public sealed partial class HydrologyPlanner
 {
  public const string Version="endorheic-drainage-v4-floodplains";public const int CatchmentSize=4096,GridSize=33,Step=112,Margin=256;
  private readonly CoherentTerrainProvider terrain;private readonly int density,size,lakeFrequency;private readonly bool dryRiverbeds;private readonly int lakeSize,largeLakeFrequency;
  private readonly PlanCache<ChunkCoordinate,CatchmentPlan> cache;
  public int CachedPlans{get{return cache.Count;}}
  public HydrologyPlanner(CoherentTerrainProvider terrain,int density=65,int size=100,int lakeFrequency=100,bool dryRiverbeds=false,int lakeSize=100,int largeLakeFrequency=20){this.terrain=terrain??throw new ArgumentNullException("terrain");if(density<0||density>100||size<25||size>200||lakeFrequency<0||lakeFrequency>100||lakeSize<25||lakeSize>200||largeLakeFrequency<0||largeLakeFrequency>100)throw new ArgumentOutOfRangeException();this.density=density;this.size=size;this.lakeFrequency=lakeFrequency;this.dryRiverbeds=dryRiverbeds;this.lakeSize=lakeSize;this.largeLakeFrequency=largeLakeFrequency;cache=new PlanCache<ChunkCoordinate,CatchmentPlan>(terrain.Natural==null?64:192,k=>terrain.Natural!=null?BuildNatural(k.X,k.Z):Build(k.X,k.Z));}
  public CatchmentPlan Plan(long cx,long cz){return cache.Get(new ChunkCoordinate(cx,cz));}
  private CatchmentPlan Build(long cx,long cz)
  {
   long ox=checked(cx*CatchmentSize),oz=checked(cz*CatchmentSize);string id=Version+":"+terrain.Profile.Fingerprint+":"+density+":"+size+":"+lakeFrequency+":"+dryRiverbeds+":"+lakeSize+":"+largeLakeFrequency+":"+cx+":"+cz;int count=GridSize*GridSize,sink=0;
   bool inactive=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1400)%100>=(ulong)density;bool dry=inactive&&dryRiverbeds;bool isolatedLake=lakeFrequency>0&&AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1449)%100<25;
   if(inactive&&!dryRiverbeds&&!isolatedLake)return new CatchmentPlan(id,checked(ox+2048),checked(oz+2048),0,0,new List<RiverReach>(),0);
   ulong lakeHash=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1440);bool large=lakeHash%100<(ulong)largeLakeFrequency;double lakeRadius=Math.Min(1024,(large?480+(lakeHash>>16)%320:(lakeHash>>24)%100<20?144+(lakeHash>>32)%112:32+(lakeHash>>40)%64)/100.0*lakeSize);double guard=Math.Min(1792,lakeRadius*1.4+112);double minimum=double.PositiveInfinity;
   var x=new long[count];var z=new long[count];var height=new double[count];
   for(int i=0;i<count;i++){x[i]=checked(ox+Margin+i%GridSize*Step);z[i]=checked(oz+Margin+i/GridSize*Step);height[i]=terrain.Height(x[i],z[i]);if(x[i]>=ox+guard&&x[i]<=ox+CatchmentSize-guard&&z[i]>=oz+guard&&z[i]<=oz+CatchmentSize-guard&&height[i]<minimum){minimum=height[i];sink=i;}}
   double lake=height[sink]-2;var reaches=new List<RiverReach>();
   if(inactive&&!dryRiverbeds){var basin=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1401)%100<(ulong)lakeFrequency?LakePlan.Build(terrain,x[sink],z[sink],lake,lakeRadius,terrain.Profile.Seed):null;return new CatchmentPlan(id,x[sink],z[sink],lake,basin==null?0:lakeRadius,reaches,0,false,basin);}
   // Dijkstra on a fixed, bounded 8-neighbor graph. The distance potential is
   // strictly increasing away from the outlet, so parent links cannot cycle.
   var distance=new double[count];var parent=new int[count];var visited=new bool[count];var sequence=new List<int>();
   for(int i=0;i<count;i++){distance[i]=double.PositiveInfinity;parent[i]=-1;}distance[sink]=0;
   for(int pass=0;pass<count;pass++){
    int a=-1;for(int i=0;i<count;i++)if(!visited[i]&&(a<0||distance[i]<distance[a]))a=i;visited[a]=true;sequence.Add(a);
    int ax=a%GridSize,az=a/GridSize;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){
     int bx=ax+dx,bz=az+dz;if((dx==0&&dz==0)||bx<0||bz<0||bx>=GridSize||bz>=GridSize)continue;int b=bz*GridSize+bx;if(visited[b])continue;
     double length=Step*Math.Sqrt(dx*dx+dz*dz),cost=length+Math.Abs(height[b]-height[a])*32+Math.Max(0,height[a]-height[b])*64;
     double next=distance[a]+cost;if(next<distance[b]){distance[b]=next;parent[b]=a;}
    }
   }
   // Monotone channel envelope, then bounded grade. Water heights are shared at
   // junctions, not independently rounded by chunks. Confluence discharge counts
   // are exact for the selected source paths in this catchment.
   var water=(double[])height.Clone();for(int i=0;i<count;i++)water[i]-=2;
   foreach(int a in sequence){int b=parent[a];if(b<0)continue;int steps=(int)Math.Max(Math.Abs(x[a]-x[b]),Math.Abs(z[a]-z[b]));double floor=double.PositiveInfinity;
    for(int k=0;k<=steps;k++){double t=k/(double)steps;long px=checked(x[a]+(long)Math.Round((x[b]-x[a])*t)),pz=checked(z[a]+(long)Math.Round((z[b]-z[a])*t));floor=Math.Min(floor,terrain.Height(px,pz)-2);}
    water[a]=Math.Min(water[a],floor);water[b]=Math.Min(water[b],floor);
   }
   for(int i=count-1;i>0;i--){int a=sequence[i],b=parent[a];water[b]=Math.Min(water[b],water[a]);}
   for(int i=1;i<count;i++){int a=sequence[i],b=parent[a];water[a]=Math.Min(water[a],water[b]+Length(x[a]-x[b],z[a]-z[b])*.025);}
   lake=water[sink];var accumulation=new int[count];int rejected=0;var usable=new bool[count];usable[sink]=water[sink]>=8;
   // Validate the whole lattice centerline, not only coarse routing vertices.
   // A low saddle between nodes must not become an above-ground water surface.
   foreach(int a in sequence){int b=parent[a];if(b<0)continue;usable[a]=usable[b];if(!usable[a])continue;int steps=(int)Math.Max(Math.Abs(x[a]-x[b]),Math.Abs(z[a]-z[b]));
    for(int k=0;k<=steps;k++){double t=k/(double)steps;long px=checked(x[a]+(long)Math.Round((x[b]-x[a])*t)),pz=checked(z[a]+(long)Math.Round((z[b]-z[a])*t));double ground=terrain.Height(px,pz),level=water[a]+(water[b]-water[a])*t;if(level>ground-1||ground-level>16){usable[a]=false;break;}}
   }
   // One headwater candidate per quadrant, stable identities and deterministic
   // terrain suitability. Reject complete paths rather than truncate a river.
   for(int q=0;q<4;q++){
    int source=-1;double best=-1;
    for(int i=0;i<count;i++)if((i%GridSize<GridSize/2?0:1)+(i/GridSize<GridSize/2?0:2)==q&&distance[i]>=800){double merit=distance[i]+height[i]*8;if(merit<=best)continue;if(usable[i]){best=merit;source=i;}}
    if(source<0){rejected++;continue;}for(int a=source;a>=0;a=parent[a])accumulation[a]++;
   }
   foreach(int a in sequence){int b=parent[a];if(b<0||accumulation[a]==0)continue;double width=(2+Math.Sqrt(accumulation[a])*2)*size/100.0;
    reaches.Add(new RiverReach(id+":"+a,x[a],z[a],x[b],z[b],water[a],water[b],width,1+Math.Sqrt(accumulation[a])*.55,accumulation[a]));}
   LakePlan lakePlan=null;if((reaches.Count>0||isolatedLake)&&AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1401)%100<(ulong)lakeFrequency)lakePlan=LakePlan.Build(terrain,x[sink],z[sink],reaches.Count==0?height[sink]-2:lake,lakeRadius,terrain.Profile.Seed);if(lakePlan!=null)lake=lakePlan.WaterHeight;
   return new CatchmentPlan(id,x[sink],z[sink],lake,lakePlan==null?0:lakeRadius,reaches,rejected,dry,lakePlan);
  }
  public bool Intersects(long minX,long minZ,long maxX,long maxZ)
  {
   long ax=CoordinateConverter.FloorDivide(minX,CatchmentSize),az=CoordinateConverter.FloorDivide(minZ,CatchmentSize),bx=CoordinateConverter.FloorDivide(maxX,CatchmentSize),bz=CoordinateConverter.FloorDivide(maxZ,CatchmentSize);
   if(bx-ax>4||bz-az>4)throw new ArgumentException("Hydrology reservation window too large");
   for(long cz=az;cz<=bz;cz++)for(long cx=ax;cx<=bx;cx++){var p=Plan(cx,cz);if(p.LakeRadius>0&&p.LakeX+1.4*p.LakeRadius+96>=minX&&p.LakeX-1.4*p.LakeRadius-96<=maxX&&p.LakeZ+1.4*p.LakeRadius+96>=minZ&&p.LakeZ-1.4*p.LakeRadius-96<=maxZ)return true;foreach(var r in p.Reaches)if(Math.Max(r.X0,r.X1)+160>=minX&&Math.Min(r.X0,r.X1)-160<=maxX&&Math.Max(r.Z0,r.Z1)+160>=minZ&&Math.Min(r.Z0,r.Z1)-160<=maxZ)return true;}return false;
  }
  private static double Length(long x,long z){double dx=x,dz=z;return Math.Sqrt(dx*dx+dz*dz);}
  public HydrologySample Sample(long x,long z){return Sample(x,z,double.NaN);}
  /// <summary>ground is terrain.Ground(x,z) if the caller already knows it, otherwise NaN.</summary>
  public HydrologySample Sample(long x,long z,double ground)
  {
   var plan=Plan(CoordinateConverter.FloorDivide(x,CatchmentSize),CoordinateConverter.FloorDivide(z,CatchmentSize));if(terrain.Natural!=null)return SampleNatural(plan,x,z,ground);var result=new HydrologySample{WaterDistance=-1000000};double distanceToWater=-1000000,wetLevel=double.NegativeInfinity;if(double.IsNaN(ground))ground=terrain.Ground(x,z);double best=ground;
   foreach(var r in plan.Reaches){
    double dx=r.X1-r.X0,dz=r.Z1-r.Z0,px=CoordinateConverter.Difference(x,r.X0),pz=CoordinateConverter.Difference(z,r.Z0),t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/(dx*dx+dz*dz)));double d=Math.Sqrt((px-dx*t)*(px-dx*t)+(pz-dz*t)*(pz-dz*t)),water=r.Water0+(r.Water1-r.Water0)*t;
    double valley=Math.Min(160,Math.Max(r.Width+24,Math.Max(0,ground-water)/.14+r.Width));distanceToWater=Math.Max(distanceToWater,r.Width-d);if(d<r.Width)wetLevel=Math.Max(wetLevel,water);if(d>=valley)continue;double relative=d/r.Width,bank=Math.Max(0,(d-r.Width)/(valley-r.Width)),smooth=bank*bank*(3-2*bank),weight=1-smooth;double bed=d<=r.Width?water-r.Depth*.5*(1+Math.Cos(Math.PI*Math.Min(1,relative))):water+Math.Min(1.2,(d-r.Width)*.05);var candidate=new HydrologySample{Wet=!plan.IsDry&&d<r.Width,WaterDistance=r.Width-d,WaterHeight=water,BedHeight=bed,Weight=weight,ReachId=r.Id};double carved=ground+weight*(bed-ground);
    if(candidate.Wet||!result.Wet&&carved<best){if(result.Wet&&candidate.Wet&&best<carved)continue;result=candidate;best=carved;}
   }
   if(plan.Lake!=null){var lake=plan.Lake.Sample(x,z,terrain,plan.IsDry,plan.Id);distanceToWater=Math.Max(distanceToWater,lake.WaterDistance);if(lake.WaterDistance>0)wetLevel=Math.Max(wetLevel,lake.WaterHeight);double carved=ground+lake.Weight*(lake.BedHeight-ground);if(lake.Weight>0&&(lake.Wet||!result.Wet)&&(carved<best||lake.ReachId.EndsWith(":island",StringComparison.Ordinal)))result=lake;}
   result.WaterDistance=plan.IsDry?-1000000:distanceToWater;result.Wet=result.WaterDistance>0;if(result.Wet)result.WaterHeight=wetLevel;return result;
  }
 }
}
