using System;
using System.Collections.Generic;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct RegionalRoadSample {public bool Bridge;public double Distance,Along,Weight,Height;public bool Asphalt;public string Id;}
 public sealed class RegionalRoadPlan
 {
  public readonly bool[] BridgeDeck;public readonly string Id;public readonly long[] X,Z;public readonly double[] Y;public readonly double MaximumGrade;public readonly double MaximumEarthwork;public readonly string Rejection;public readonly int ExpandedNodes;public readonly double PlanningMilliseconds,MaximumFill,MaximumCut;
  internal RegionalRoadPlan(string id,long[] x,long[] z,double[] y,double grade,double earthwork,string rejection=null,int expanded=0,double planning=0,double maximumFill=double.NaN,double maximumCut=double.NaN,bool[] bridgeDeck=null){if(bridgeDeck!=null&&bridgeDeck.Length!=x.Length)throw new ArgumentException("Bridge deck dimensions");BridgeDeck=bridgeDeck;MaximumFill=maximumFill;MaximumCut=maximumCut;Rejection=rejection;ExpandedNodes=expanded;PlanningMilliseconds=planning;Id=id;X=x;Z=z;Y=y;MaximumGrade=grade;MaximumEarthwork=earthwork;}
 }
 // An infinite four-neighbor backbone. A rejected settlement is a junction,
 // never a missing graph vertex. East/north edge ownership is canonical.
 public sealed partial class RegionalRoadPlanner
 {
  public const string Version="regional-backbone-v4-terrain-routes";private readonly HydrologyPlanner hydrology;private readonly RegionalWorldSettings settings;private readonly IweSettlementPlanner settlements;private readonly CoherentTerrainProvider terrain;private readonly object gate=new object();private readonly RoadPlanStore planStore;
  private readonly Dictionary<string,RegionalRoadPlan> cache=new Dictionary<string,RegionalRoadPlan>();private readonly Queue<string> fifo=new Queue<string>();
  public RegionalRoadPlanner(CoherentTerrainProvider terrain,IweSettlementPlanner settlements,RegionalWorldSettings settings=null,HydrologyPlanner hydrology=null,string cacheDirectory=null,string cacheIdentity=null){if(cacheDirectory!=null)planStore=new RoadPlanStore(cacheDirectory,cacheIdentity);this.hydrology=hydrology;this.settings=settings??RegionalWorldSettings.Default;this.terrain=terrain;this.settlements=settlements;}
  private double NodeHeight(SettlementPlan p){return p.Accepted?p.ReferenceHeight:terrain.Sample(p.X,p.Z).Height;}
  public RegionalRoadPlan Edge(long cx,long cz,bool north)
  {
   string id="regional-v1:"+cx+":"+cz+":"+(north?"N":"E");lock(gate){RegionalRoadPlan found;if(cache.TryGetValue(id,out found)){CacheHits++;return found;}CacheMisses++;
    if(terrain.Profile.Options!=null){found=planStore==null?null:planStore.Read(id);if(found!=null)DiskCacheHits++;else{found=BuildTerrainEdge(cx,cz,north,id);RoutePlanningMilliseconds+=found.PlanningMilliseconds;if(planStore!=null)planStore.Write(found);}if(cache.Count>=256)cache.Remove(fifo.Dequeue());cache.Add(id,found);fifo.Enqueue(id);return found;}
    var a=settlements.Plan(cx,cz);var b=settlements.Plan(checked(cx+(north?0:1)),checked(cz+(north?1:0)));
    var wx=new List<long>();var wz=new List<long>();wx.Add(a.X);wz.Add(a.Z);
    // Leave along each city's main street. Outside the city, route through
    // a shared boundary portal selected by both ends of this canonical edge.
    int sa=north?(b.Z>a.Z?1:-1):(b.X>a.X?1:-1);
    long ax=a.X+(a.Orientation==0?sa*(a.HalfSize+160):0),az=a.Z+(a.Orientation==90?sa*(a.HalfSize+160):0);
    long bx=b.X-(b.Orientation==0?sa*(b.HalfSize+160):0),bz=b.Z-(b.Orientation==90?sa*(b.HalfSize+160):0);
    wx.Add(ax);wz.Add(az);
    long portalX=north?cx*4096+2048:(cx+1)*4096,portalZ=north?(cz+1)*4096:cz*4096+2048;
    // Bounded terrain-aware portal search, independent of discovery order.
    double best=double.MaxValue;long chosenX=portalX,chosenZ=portalZ;
    for(int offset=-640;offset<=640;offset+=160){long px=portalX+(north?offset:0),pz=portalZ+(north?0:offset);double cost=0;double previous=terrain.Sample(ax,az).Height;
     for(int i=1;i<=16;i++){double t=i/16.0;long x=(long)Math.Round(ax+(px-ax)*t),z=(long)Math.Round(az+(pz-az)*t);double h=terrain.Sample(x,z).Height;cost+=Math.Abs(h-previous);previous=h;}
     cost+=Math.Abs(previous-terrain.Sample(bx,bz).Height)+Math.Abs(offset)*.005;if(cost<best){best=cost;chosenX=px;chosenZ=pz;}}
    if(north&&a.Orientation==0){wx.Add(ax);wz.Add(chosenZ);}else if(!north&&a.Orientation==90){wx.Add(chosenX);wz.Add(az);}
    wx.Add(chosenX);wz.Add(chosenZ);
    if(north&&b.Orientation==0){wx.Add(bx);wz.Add(chosenZ);}else if(!north&&b.Orientation==90){wx.Add(chosenX);wz.Add(bz);}
    wx.Add(bx);wz.Add(bz);wx.Add(b.X);wz.Add(b.Z);
    // Remove redundant boundary portals, including collinear reversals. Keep
    // the two city gates: their approach profiles are shared by every edge.
    for(int i=2;i<wx.Count-2;){long ux=wx[i]-wx[i-1],uz=wz[i]-wz[i-1],vx=wx[i+1]-wx[i],vz=wz[i+1]-wz[i];if(ux*vz==uz*vx){wx.RemoveAt(i);wz.RemoveAt(i);if(i>2)i--;}else i++;}
    var xs=new List<long>();var zs=new List<long>();var ys=new List<double>();var fixedHeights=new List<bool>();
    for(int leg=0;leg<wx.Count-1;leg++){double dx=wx[leg+1]-wx[leg],dz=wz[leg+1]-wz[leg],length=Math.Sqrt(dx*dx+dz*dz);int steps=Math.Max(1,(int)Math.Ceiling(length/(hydrology==null?32:8)));for(int i=0;i<steps;i++){double t=i/(double)steps;long x=(long)Math.Round(wx[leg]+dx*t),z=(long)Math.Round(wz[leg]+dz*t);xs.Add(x);zs.Add(z);bool fixedA=leg==0||(leg==1&&i==0),fixedB=leg==wx.Count-2;fixedHeights.Add(fixedA||fixedB);ys.Add(fixedA?NodeHeight(a)+(x-a.X)*a.SlopeX+(z-a.Z)*a.SlopeZ:fixedB?NodeHeight(b)+(x-b.X)*b.SlopeX+(z-b.Z)*b.SlopeZ:terrain.Sample(x,z).Height);}}
    xs.Add(b.X);zs.Add(b.Z);ys.Add(NodeHeight(b));fixedHeights.Add(true);ys[0]=NodeHeight(a);
    // A continuous grade-bounded deck with fixed shared node elevations.
    // Forward/backward envelope projections converge without load-order state.
    for(int pass=0;pass<12;pass++){
     for(int i=1;i<ys.Count-1;i++){if(fixedHeights[i])continue;double d=Distance(xs[i],zs[i],xs[i-1],zs[i-1])*.09;ys[i]=Math.Max(ys[i-1]-d,Math.Min(ys[i-1]+d,ys[i]));}
     for(int i=ys.Count-2;i>0;i--){if(fixedHeights[i])continue;double d=Distance(xs[i],zs[i],xs[i+1],zs[i+1])*.09;ys[i]=Math.Max(ys[i+1]-d,Math.Min(ys[i+1]+d,ys[i]));}
    }
    if(hydrology!=null){
     var flat=new bool[ys.Count];for(int i=0;i<ys.Count;i++){var water=hydrology.Sample(xs[i],zs[i]);if(water.Weight<=0)continue;ys[i]=Math.Max(ys[i],Math.Ceiling(water.WaterHeight+4));for(int j=Math.Max(0,i-2);j<=Math.Min(ys.Count-1,i+2);j++)flat[j]=true;}
     // Zero grade across each deck, an 8% approach envelope outside it. Half-
     // block terrain heights put the MC approach surface at the concrete top.
     for(int pass=0;pass<32;pass++){double change=0;
      for(int i=0;i<ys.Count;i++){if(!flat[i])continue;int last=i;double high=ys[i];while(last+1<ys.Count&&flat[last+1])high=Math.Max(high,ys[++last]);high=Math.Ceiling(high+.5-1e-7)-.5;for(int j=i;j<=last;j++){change=Math.Max(change,Math.Abs(high-ys[j]));ys[j]=high;}i=last;}
      for(int i=1;i<ys.Count;i++){double lower=ys[i-1]-(flat[i]&&flat[i-1]?0:.08*Distance(xs[i],zs[i],xs[i-1],zs[i-1]));if(ys[i]<lower){change=Math.Max(change,lower-ys[i]);ys[i]=lower;}}
      for(int i=ys.Count-2;i>=0;i--){double lower=ys[i+1]-(flat[i]&&flat[i+1]?0:.08*Distance(xs[i],zs[i],xs[i+1],zs[i+1]));if(ys[i]<lower){change=Math.Max(change,lower-ys[i]);ys[i]=lower;}}
      if(change<1e-6)break;
     }
    }
    double max=0,earth=0;for(int i=0;i<ys.Count;i++){earth=Math.Max(earth,Math.Abs(ys[i]-terrain.Sample(xs[i],zs[i]).Height));if(i>0)max=Math.Max(max,Math.Abs(ys[i]-ys[i-1])/Math.Max(1,Distance(xs[i],zs[i],xs[i-1],zs[i-1])));}
    found=new RegionalRoadPlan(id,xs.ToArray(),zs.ToArray(),ys.ToArray(),max,earth);if(cache.Count>=256)cache.Remove(fifo.Dequeue());cache.Add(id,found);fifo.Enqueue(id);return found;
   }
  }
  private static double Distance(long x,long z,long xx,long zz){double dx=(double)((decimal)x-xx),dz=(double)((decimal)z-zz);return Math.Sqrt(dx*dx+dz*dz);}
  public bool HasNorthEdge(long cx,long cz){return CoordinateConverter.PositiveRemainder(cx,4)==(long)(AdvancedWorldGenerator.Hash(0,cz,terrain.Profile.Seed,448)%4)||AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,449)%100<(ulong)settings.RoadConnectivityDensity;}
  public RegionalRoadPlan[] Nearby(long x,long z){long cx=CoordinateConverter.FloorDivide(x,4096),cz=CoordinateConverter.FloorDivide(z,4096);var plans=new List<RegionalRoadPlan>();for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){plans.Add(Edge(cx+dx,cz+dz,false));if(HasNorthEdge(cx+dx,cz+dz))plans.Add(Edge(cx+dx,cz+dz,true));}return plans.ToArray();}
  private struct SegmentRef {public RegionalRoadPlan Plan;public int Index;}
  private readonly Dictionary<ChunkCoordinate,SegmentRef[]> tiles=new Dictionary<ChunkCoordinate,SegmentRef[]>();private readonly Queue<ChunkCoordinate> tileOrder=new Queue<ChunkCoordinate>();
  private SegmentRef[] Segments(long x,long z){var key=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,256),CoordinateConverter.FloorDivide(z,256));lock(gate){SegmentRef[] found;if(tiles.TryGetValue(key,out found))return found;long minX=key.X*256,minZ=key.Z*256;var list=new List<SegmentRef>();foreach(var p in Nearby(minX+128,minZ+128))for(int i=1;i<p.X.Length;i++)if(Math.Max(p.X[i-1],p.X[i])+24>=minX&&Math.Min(p.X[i-1],p.X[i])-24<=minX+255&&Math.Max(p.Z[i-1],p.Z[i])+24>=minZ&&Math.Min(p.Z[i-1],p.Z[i])-24<=minZ+255)list.Add(new SegmentRef{Plan=p,Index=i});found=list.ToArray();if(tiles.Count>=128)tiles.Remove(tileOrder.Dequeue());tiles.Add(key,found);tileOrder.Enqueue(key);return found;}}
  public long DiskCacheHits{get;private set;}public long CacheHits{get;private set;}public long CacheMisses{get;private set;}public double RoutePlanningMilliseconds{get;private set;}
  public RegionalRoadSample Sample(long x,long z)
  {
   var result=new RegionalRoadSample();double nearest=24;
   foreach(var segment in Segments(x,z)){var p=segment.Plan;int i=segment.Index;
    if(x<Math.Min(p.X[i-1],p.X[i])-24||x>Math.Max(p.X[i-1],p.X[i])+24||z<Math.Min(p.Z[i-1],p.Z[i])-24||z>Math.Max(p.Z[i-1],p.Z[i])+24)continue;
    double dx=p.X[i]-p.X[i-1],dz=p.Z[i]-p.Z[i-1],px=(double)((decimal)x-p.X[i-1]),pz=(double)((decimal)z-p.Z[i-1]);double t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz)));double distance=Math.Sqrt((px-t*dx)*(px-t*dx)+(pz-t*dz)*(pz-t*dz));
    if(distance>=nearest)continue;nearest=distance;double v=Math.Max(0,Math.Min(1,(24-distance)/18));result=new RegionalRoadSample{Bridge=p.BridgeDeck!=null&&(p.BridgeDeck[i-1]||p.BridgeDeck[i]),Distance=distance,Along=(i-1)*8+t*Math.Sqrt(dx*dx+dz*dz),Weight=v*v*(3-2*v),Height=p.Y[i-1]+t*(p.Y[i]-p.Y[i-1]),Asphalt=distance<=6,Id=p.Id};
   }return result;
  }
 }
}
