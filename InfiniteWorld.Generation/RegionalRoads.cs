using System;
using System.Collections.Generic;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct RegionalRoadSample {public RoadClass Class;public bool Dirt,Bridge;public double Distance,Along,Weight,Height;public bool Asphalt;public string Id;}
 public sealed class RegionalRoadPlan
 {
  public readonly bool[] BridgeDeck;public readonly string Id;public readonly long[] X,Z;public readonly double[] Y;public readonly double MaximumGrade;public readonly double MaximumEarthwork;public readonly string Rejection;public readonly int ExpandedNodes;public readonly double PlanningMilliseconds,MaximumFill,MaximumCut;
  /// <summary>Highway in all worlds without region character, which is the width they have always had.</summary>
  public RoadClass Class{get;internal set;}
  internal RegionalRoadPlan(string id,long[] x,long[] z,double[] y,double grade,double earthwork,string rejection=null,int expanded=0,double planning=0,double maximumFill=double.NaN,double maximumCut=double.NaN,bool[] bridgeDeck=null){if(bridgeDeck!=null&&bridgeDeck.Length!=x.Length)throw new ArgumentException("Bridge deck dimensions");BridgeDeck=bridgeDeck;MaximumFill=maximumFill;MaximumCut=maximumCut;Rejection=rejection;ExpandedNodes=expanded;PlanningMilliseconds=planning;Id=id;X=x;Z=z;Y=y;MaximumGrade=grade;MaximumEarthwork=earthwork;}
 }
 // An infinite four-neighbor backbone. A rejected settlement is a junction,
 // never a missing graph vertex. East/north edge ownership is canonical.
 public sealed partial class RegionalRoadPlanner
 {
  public const string Version="regional-backbone-v5-shared-decks";private readonly HydrologyPlanner hydrology;private readonly RegionalWorldSettings settings;private readonly IweSettlementPlanner settlements;private readonly CoherentTerrainProvider terrain;private readonly object gate=new object();private readonly RoadPlanStore planStore;
  private readonly PlanCache<EdgeKey,RegionalRoadPlan> cache;private readonly PlanCache<ChunkCoordinate,SegmentRef[]> tiles;private long diskHits;private double planningMilliseconds;
  public RegionalRoadPlanner(CoherentTerrainProvider terrain,IweSettlementPlanner settlements,RegionalWorldSettings settings=null,HydrologyPlanner hydrology=null,string cacheDirectory=null,string cacheIdentity=null){if(cacheDirectory!=null)planStore=new RoadPlanStore(cacheDirectory,cacheIdentity);this.hydrology=hydrology;this.settings=settings??RegionalWorldSettings.Default;this.terrain=terrain;this.settlements=settlements;cache=new PlanCache<EdgeKey,RegionalRoadPlan>(512,BuildEdge);tiles=new PlanCache<ChunkCoordinate,SegmentRef[]>(4096,FindSegments);}
  private double NodeHeight(SettlementPlan p){return p.Accepted?p.ReferenceHeight:terrain.Height(p.X,p.Z);}
  public RegionalRoadPlan Edge(long cx,long cz,bool north)
  {
   return cache.Counted(new EdgeKey(cx,cz,north));
  }
  // Different edges are independent and may be planned by several workers.
  private RegionalRoadPlan BuildEdge(EdgeKey key)
  {
   var plan=RouteEdge(key);if(RegionalCharacter.Enabled(terrain))plan.Class=RegionalCharacter.Road(settlements.Plan(key.X,key.Z),settlements.Plan(checked(key.X+(key.North?0:1)),checked(key.Z+(key.North?1:0))),terrain.Profile.Seed);return plan;
  }
  private RegionalRoadPlan RouteEdge(EdgeKey key)
  {
   long cx=key.X,cz=key.Z;bool north=key.North;string id="regional-v1:"+cx+":"+cz+":"+(north?"N":"E");
    if(terrain.Profile.Options!=null){var stored=planStore==null?null:planStore.Read(id);if(stored!=null){System.Threading.Interlocked.Increment(ref diskHits);return stored;}stored=BuildTerrainEdge(cx,cz,north,id);lock(gate)planningMilliseconds+=stored.PlanningMilliseconds;if(planStore!=null)planStore.Write(stored);return stored;}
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
    for(int offset=-640;offset<=640;offset+=160){long px=portalX+(north?offset:0),pz=portalZ+(north?0:offset);double cost=0;double previous=terrain.Height(ax,az);
     for(int i=1;i<=16;i++){double t=i/16.0;long x=(long)Math.Round(ax+(px-ax)*t),z=(long)Math.Round(az+(pz-az)*t);double h=terrain.Height(x,z);cost+=Math.Abs(h-previous);previous=h;}
     cost+=Math.Abs(previous-terrain.Height(bx,bz))+Math.Abs(offset)*.005;if(cost<best){best=cost;chosenX=px;chosenZ=pz;}}
    if(north&&a.Orientation==0){wx.Add(ax);wz.Add(chosenZ);}else if(!north&&a.Orientation==90){wx.Add(chosenX);wz.Add(az);}
    wx.Add(chosenX);wz.Add(chosenZ);
    if(north&&b.Orientation==0){wx.Add(bx);wz.Add(chosenZ);}else if(!north&&b.Orientation==90){wx.Add(chosenX);wz.Add(bz);}
    wx.Add(bx);wz.Add(bz);wx.Add(b.X);wz.Add(b.Z);
    // Remove redundant boundary portals, including collinear reversals. Keep
    // the two city gates: their approach profiles are shared by every edge.
    for(int i=2;i<wx.Count-2;){long ux=wx[i]-wx[i-1],uz=wz[i]-wz[i-1],vx=wx[i+1]-wx[i],vz=wz[i+1]-wz[i];if(ux*vz==uz*vx){wx.RemoveAt(i);wz.RemoveAt(i);if(i>2)i--;}else i++;}
    var xs=new List<long>();var zs=new List<long>();var ys=new List<double>();var fixedHeights=new List<bool>();
    for(int leg=0;leg<wx.Count-1;leg++){double dx=wx[leg+1]-wx[leg],dz=wz[leg+1]-wz[leg],length=Math.Sqrt(dx*dx+dz*dz);int steps=Math.Max(1,(int)Math.Ceiling(length/(hydrology==null?32:8)));for(int i=0;i<steps;i++){double t=i/(double)steps;long x=(long)Math.Round(wx[leg]+dx*t),z=(long)Math.Round(wz[leg]+dz*t);xs.Add(x);zs.Add(z);bool fixedA=leg==0||(leg==1&&i==0),fixedB=leg==wx.Count-2;fixedHeights.Add(fixedA||fixedB);ys.Add(fixedA?NodeHeight(a)+(x-a.X)*a.SlopeX+(z-a.Z)*a.SlopeZ:fixedB?NodeHeight(b)+(x-b.X)*b.SlopeX+(z-b.Z)*b.SlopeZ:terrain.Height(x,z));}}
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
    double max=0,earth=0;for(int i=0;i<ys.Count;i++){earth=Math.Max(earth,Math.Abs(ys[i]-terrain.Height(xs[i],zs[i])));if(i>0)max=Math.Max(max,Math.Abs(ys[i]-ys[i-1])/Math.Max(1,Distance(xs[i],zs[i],xs[i-1],zs[i-1])));}
    return new RegionalRoadPlan(id,xs.ToArray(),zs.ToArray(),ys.ToArray(),max,earth);
  }
  private static double Distance(long x,long z,long xx,long zz){double dx=CoordinateConverter.Difference(x,xx),dz=CoordinateConverter.Difference(z,zz);return Math.Sqrt(dx*dx+dz*dz);}
  public bool HasNorthEdge(long cx,long cz){return CoordinateConverter.PositiveRemainder(cx,4)==(long)(AdvancedWorldGenerator.Hash(0,cz,terrain.Profile.Seed,448)%4)||AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,449)%100<(ulong)settings.RoadConnectivityDensity;}
  public RegionalRoadPlan[] Nearby(long x,long z){long cx=CoordinateConverter.FloorDivide(x,4096),cz=CoordinateConverter.FloorDivide(z,4096);var plans=new List<RegionalRoadPlan>();for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){plans.Add(Edge(cx+dx,cz+dz,false));if(HasNorthEdge(cx+dx,cz+dz))plans.Add(Edge(cx+dx,cz+dz,true));}return plans.ToArray();}
  private struct SegmentRef {public RegionalRoadPlan Plan;public int Index;}
  private SegmentRef[] Segments(long x,long z){return tiles.Get(new ChunkCoordinate(CoordinateConverter.FloorDivide(x,256),CoordinateConverter.FloorDivide(z,256)));}
  private SegmentRef[] FindSegments(ChunkCoordinate key){long minX=key.X*256,minZ=key.Z*256;var list=new List<SegmentRef>();foreach(var p in Touching(minX,minZ,minX+255,minZ+255))for(int i=1;i<p.X.Length;i++)if(Math.Max(p.X[i-1],p.X[i])+24>=minX&&Math.Min(p.X[i-1],p.X[i])-24<=minX+255&&Math.Max(p.Z[i-1],p.Z[i])+24>=minZ&&Math.Min(p.Z[i-1],p.Z[i])-24<=minZ+255)list.Add(new SegmentRef{Plan=p,Index=i});return list.ToArray();}
  public long DiskCacheHits{get{return System.Threading.Interlocked.Read(ref diskHits);}}public long CacheHits{get{return cache.Hits;}}public long CacheMisses{get{return cache.Misses;}}public double RoutePlanningMilliseconds{get{lock(gate)return planningMilliseconds;}}
  /// <summary>
  /// Roads that can come within 24 blocks of an area smaller than a cell. Terrain
  /// routes stay at least 32 blocks inside the two cells they connect, so only
  /// these edges are planned; older profiles keep their complete neighbourhood.
  /// </summary>
  public IEnumerable<RegionalRoadPlan> Touching(long minX,long minZ,long maxX,long maxZ)
  {
   if(terrain.Profile.Options==null){foreach(var plan in Nearby(minX+(maxX-minX+1)/2,minZ+(maxZ-minZ+1)/2))yield return plan;yield break;}
   long x0=CoordinateConverter.FloorDivide(minX,4096),x1=CoordinateConverter.FloorDivide(maxX,4096),z0=CoordinateConverter.FloorDivide(minZ,4096),z1=CoordinateConverter.FloorDivide(maxZ,4096);
   int workers=PlanWork.Threads;if(workers>1){List<EdgeKey> cold=null;for(long z=z0-1;z<=z1;z++)for(long x=x0-1;x<=x1;x++)for(int side=0;side<2;side++){if(side==0?z<z0:x<x0||!HasNorthEdge(x,z))continue;var key=new EdgeKey(x,z,side==1);if(cache.Ready(key))continue;if(cold==null)cold=new List<EdgeKey>();cold.Add(key);}if(cold!=null&&cold.Count>1)System.Threading.Tasks.Parallel.ForEach(cold,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=workers},key=>cache.Get(key));}
   for(long z=z0-1;z<=z1;z++)for(long x=x0-1;x<=x1;x++){if(z>=z0)yield return Edge(x,z,false);if(x>=x0&&HasNorthEdge(x,z))yield return Edge(x,z,true);}
  }
  /// <summary>Plans all roads owned by a range of cells on at most half of the cores, so gameplay keeps the rest.</summary>
  public void Prepare(long minCellX,long minCellZ,long maxCellX,long maxCellZ)
  {
   if((decimal)maxCellX-minCellX>64||(decimal)maxCellZ-minCellZ>64)throw new ArgumentOutOfRangeException("maxCellX","Road planning is limited to 65x65 cells of 4096 blocks");
   var missing=new List<EdgeKey>();for(long z=minCellZ;z<=maxCellZ;z++)for(long x=minCellX;x<=maxCellX;x++){var east=new EdgeKey(x,z,false);if(!cache.Ready(east))missing.Add(east);if(HasNorthEdge(x,z)){var north=new EdgeKey(x,z,true);if(!cache.Ready(north))missing.Add(north);}}
   int workers=PlanWork.Threads;if(missing.Count<2||workers<2)return;
   System.Threading.Tasks.Parallel.ForEach(missing,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=workers},key=>cache.Get(key));
  }
  /// <summary>True if every road that can influence this 4096 cell is planned, so sampling there does not start route planning.</summary>
  public bool Planned(long cx,long cz)
  {
   if(terrain.Profile.Options==null)return true;
   return cache.Ready(new EdgeKey(cx,cz,false))&&cache.Ready(new EdgeKey(cx-1,cz,false))&&(!HasNorthEdge(cx,cz)||cache.Ready(new EdgeKey(cx,cz,true)))&&(!HasNorthEdge(cx,cz-1)||cache.Ready(new EdgeKey(cx,cz-1,true)));
  }
  public RegionalRoadSample Sample(long x,long z)
  {
   var result=new RegionalRoadSample();double nearest=24;
   foreach(var segment in Segments(x,z)){var p=segment.Plan;int i=segment.Index;
    if(x<Math.Min(p.X[i-1],p.X[i])-24||x>Math.Max(p.X[i-1],p.X[i])+24||z<Math.Min(p.Z[i-1],p.Z[i])-24||z>Math.Max(p.Z[i-1],p.Z[i])+24)continue;
    double dx=p.X[i]-p.X[i-1],dz=p.Z[i]-p.Z[i-1],px=CoordinateConverter.Difference(x,p.X[i-1]),pz=CoordinateConverter.Difference(z,p.Z[i-1]);double t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz)));double distance=Math.Sqrt((px-t*dx)*(px-t*dx)+(pz-t*dz)*(pz-t*dz));
    if(distance>=nearest)continue;nearest=distance;bool bridge=p.BridgeDeck!=null&&(p.BridgeDeck[i-1]&&p.BridgeDeck[i]);bool paved=distance<=(bridge?6:RegionalCharacter.HalfWidth(p.Class)),track=p.Class==RoadClass.Track&&!bridge;double v=Math.Max(0,Math.Min(1,(24-distance)/18));result=new RegionalRoadSample{Class=p.Class,Dirt=paved&&track,Bridge=bridge,Distance=distance,Along=(i-1)*8+t*Math.Sqrt(dx*dx+dz*dz),Weight=v*v*(3-2*v),Height=p.Y[i-1]+t*(p.Y[i]-p.Y[i-1]),Asphalt=paved&&!track,Id=p.Id};
   }return result;
  }
 }
}
