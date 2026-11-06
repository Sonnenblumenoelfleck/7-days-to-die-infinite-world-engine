using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public sealed class RuralPoiPlan
 {
  public readonly SettlementLot Lot;public readonly long JunctionX,JunctionZ,EntranceX,EntranceZ;public readonly double JunctionY,Grade,Earthwork;public readonly ulong Priority;public readonly string RoadId;
  public string Id{get{return Lot.Id;}}
  public RuralPoiPlan(SettlementLot lot,long jx,long jz,double jy,long ex,long ez,double grade,double earth,ulong priority,string road){Lot=lot;JunctionX=jx;JunctionZ=jz;JunctionY=jy;EntranceX=ex;EntranceZ=ez;Grade=grade;Earthwork=earth;Priority=priority;RoadId=road;}
 }
 public sealed class RuralPoiPlanner
 {
  public const string Version="rural-access-v1";private readonly CoherentTerrainProvider terrain;private readonly IweSettlementPlanner cities;private readonly RegionalRoadPlanner roads;private readonly RegionalWorldSettings settings;private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,RuralPoiPlan[]> cache=new Dictionary<ChunkCoordinate,RuralPoiPlan[]>();private readonly Queue<ChunkCoordinate> order=new Queue<ChunkCoordinate>();
  public RuralPoiPlanner(CoherentTerrainProvider terrain,IweSettlementPlanner cities,RegionalRoadPlanner roads,RegionalWorldSettings settings){this.terrain=terrain;this.cities=cities;this.roads=roads;this.settings=settings;}
  public RuralPoiPlan[] Plan(long cx,long cz){lock(gate){var key=new ChunkCoordinate(cx,cz);RuralPoiPlan[] result;if(cache.TryGetValue(key,out result))return result;result=Build(cx,cz);if(cache.Count>=64)cache.Remove(order.Dequeue());cache.Add(key,result);order.Enqueue(key);return result;}}
  private RuralPoiPlan[] Build(long cx,long cz){var result=new List<RuralPoiPlan>();for(int candidate=0;candidate<16;candidate++){
   if(candidate%2==1&&!roads.HasNorthEdge(cx,cz))continue;ulong hash=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,460+candidate);if(hash%100>=(ulong)settings.WildernessPoiDensity)continue;var road=roads.Edge(cx,cz,candidate%2==1);int at=Math.Max(1,Math.Min(road.X.Length-2,road.X.Length*(candidate/2+1)/9));long jx=road.X[at],jz=road.Z[at];double jy=road.Y[at];double dx=road.X[at+1]-road.X[at-1],dz=road.Z[at+1]-road.Z[at-1];bool acrossX=Math.Abs(dz)>Math.Abs(dx);int side=((hash>>16)&1)==0?-1:1;
   for(int attempt=0;attempt<6;attempt++){int distance=128+attempt*32;long x=checked(jx+(acrossX?side*distance:0)),z=checked(jz+(acrossX?0:side*distance));double mean=0,low=255,high=0;bool valid=true;
    for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){long px=x+ix*48,pz=z+iz*48;double h=terrain.Sample(px,pz).Height;mean+=h;low=Math.Min(low,h);high=Math.Max(high,h);if(cities.Sample(px,pz).Weight>0||roads.Sample(px,pz).Weight>0)valid=false;}mean/=9;if(!valid||high-low>10||mean<32||mean>170)continue;
    var lot=new SettlementLot("rural-v1:"+cx+":"+cz+":"+candidate,x,z,(int)Math.Round(mean),96,96,acrossX?(side>0?1:3):(side>0?0:2),SettlementZone.Outskirts);lot.Rural=true;lot.Kind=SettlementKind.Hamlet;lot.Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z);lot.PreferredCategory=new[]{"Farmhouse","Barn","Cabin","Industrial","Commercial"}[candidate%5];var prefab=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);if(prefab==null)continue;
    long ex=x-(acrossX?side*(prefab.Width/2+6):0),ez=z-(acrossX?0:side*(prefab.Depth/2+6));double length=Math.Sqrt((double)(ex-jx)*(ex-jx)+(double)(ez-jz)*(ez-jz));double grade=Math.Abs(lot.GroundY-jy)/Math.Max(1,length),earth=0;if(grade>.10)continue;
    for(int step=0;step<=16;step++){double t=step/16.0;long px=checked(jx+(long)Math.Round((ex-jx)*t)),pz=checked(jz+(long)Math.Round((ez-jz)*t));double deck=jy+(lot.GroundY-jy)*t;earth=Math.Max(earth,Math.Abs(terrain.Sample(px,pz).Height-deck));if(cities.Sample(px,pz).Weight>0)valid=false;}if(!valid||earth>12)continue;
    result.Add(new RuralPoiPlan(lot,jx,jz,jy,ex,ez,grade,earth,hash,road.Id));break;
   }
  }return result.ToArray();}
  private static bool Conflicts(RuralPoiPlan a,RuralPoiPlan b){if(Math.Abs((decimal)a.Lot.X-b.Lot.X)<256&&Math.Abs((decimal)a.Lot.Z-b.Lot.Z)<256)return true;return NearBranch(a,b.Lot.X,b.Lot.Z)||NearBranch(b,a.Lot.X,a.Lot.Z);}
  private static bool NearBranch(RuralPoiPlan p,long x,long z){double dx=p.EntranceX-p.JunctionX,dz=p.EntranceZ-p.JunctionZ,px=(double)((decimal)x-p.JunctionX),pz=(double)((decimal)z-p.JunctionZ),t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz)));return Math.Abs(px-t*dx)<80&&Math.Abs(pz-t*dz)<80;}
  public RuralPoiPlan[] Nearby(long x,long z){long cx=CoordinateConverter.FloorDivide(x,4096),cz=CoordinateConverter.FloorDivide(z,4096);var all=new List<RuralPoiPlan>();var selected=new HashSet<string>();for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++){var plans=Plan(cx+dx,cz+dz);all.AddRange(plans);if(Math.Abs(dx)<=1&&Math.Abs(dz)<=1)foreach(var p in plans)selected.Add(p.Id);}return all.Where(a=>selected.Contains(a.Id)&&!all.Any(b=>(b.Priority<a.Priority||b.Priority==a.Priority&&string.CompareOrdinal(b.Id,a.Id)<0)&&Conflicts(a,b))).ToArray();}
  private static double Smooth(double v){v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v);}
  private readonly Dictionary<ChunkCoordinate,RuralPoiPlan[]> tiles=new Dictionary<ChunkCoordinate,RuralPoiPlan[]>();private readonly Queue<ChunkCoordinate> tileOrder=new Queue<ChunkCoordinate>();
  private RuralPoiPlan[] Relevant(long x,long z){var key=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,256),CoordinateConverter.FloorDivide(z,256));lock(gate){RuralPoiPlan[] result;if(tiles.TryGetValue(key,out result))return result;long minX=key.X*256,minZ=key.Z*256;result=Nearby(minX+128,minZ+128).Where(p=>Math.Max(p.Lot.X+64,p.JunctionX+16)>=minX&&Math.Min(p.Lot.X-64,p.JunctionX-16)<=minX+255&&Math.Max(p.Lot.Z+64,p.JunctionZ+16)>=minZ&&Math.Min(p.Lot.Z-64,p.JunctionZ-16)<=minZ+255).ToArray();if(tiles.Count>=128)tiles.Remove(tileOrder.Dequeue());tiles.Add(key,result);tileOrder.Enqueue(key);return result;}}
  public SettlementSample Sample(long x,long z){var sample=new SettlementSample();foreach(var p in Relevant(x,z)){var lot=p.Lot;double distance=Math.Max(Math.Abs((double)((decimal)x-lot.X)),Math.Abs((double)((decimal)z-lot.Z)));double weight=Smooth((64-distance)/16);if(weight>sample.Weight)sample=new SettlementSample{Weight=weight,Height=lot.GroundY,Reserved=true,Lot=lot.Contains(x,z)?lot:null};
   double dx=p.EntranceX-p.JunctionX,dz=p.EntranceZ-p.JunctionZ,px=(double)((decimal)x-p.JunctionX),pz=(double)((decimal)z-p.JunctionZ),t=(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz);if(t<0||t>1)continue;double d=Math.Sqrt((px-t*dx)*(px-t*dx)+(pz-t*dz)*(pz-t*dz));double w=Smooth((14-d)/11);if(w>0&&w>=sample.Weight)sample=new SettlementSample{Lot=sample.Lot,Weight=w,Height=p.JunctionY+(lot.GroundY-p.JunctionY)*t,Reserved=true,Road=d<=3,DirtRoad=true,RoadWidth=6};
  }return sample;}
 }
}
