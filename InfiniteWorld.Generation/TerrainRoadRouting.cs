using System;using InfiniteWorld.Core;
using System.Collections.Generic;
using System.Diagnostics;
namespace InfiniteWorld.Generation
{
 public sealed partial class RegionalRoadPlanner
 {
  private struct RouteState:IEquatable<RouteState>{public int X,Z,Y;public bool Equals(RouteState b){return X==b.X&&Z==b.Z&&Y==b.Y;}public override bool Equals(object b){return b is RouteState&&Equals((RouteState)b);}public override int GetHashCode(){unchecked{return X*73856093^Z*19349663^Y*83492791;}}}
  private sealed class RouteRecord{public double Cost,Height;public RouteState Parent;public bool HasParent;}
  private struct RouteQueue{public RouteState State;public double Cost,Priority;}
  private sealed class RouteHeap
  {
   private readonly List<RouteQueue> items=new List<RouteQueue>();public int Count{get{return items.Count;}}
   private static bool Before(RouteQueue a,RouteQueue b){if(a.Priority!=b.Priority)return a.Priority<b.Priority;if(a.State.X!=b.State.X)return a.State.X<b.State.X;if(a.State.Z!=b.State.Z)return a.State.Z<b.State.Z;return a.State.Y<b.State.Y;}
   public void Add(RouteQueue v){int i=items.Count;items.Add(v);while(i>0){int p=(i-1)/2;if(!Before(v,items[p]))break;items[i]=items[p];i=p;}items[i]=v;}
   public RouteQueue Pop(){var first=items[0];var last=items[items.Count-1];items.RemoveAt(items.Count-1);if(items.Count>0){int i=0;while(i*2+1<items.Count){int c=i*2+1;if(c+1<items.Count&&Before(items[c+1],items[c]))c++;if(!Before(items[c],last))break;items[i]=items[c];i=c;}items[i]=last;}return first;}
  }
  private struct RoutePoint{public long X,Z;public double Y;public RoutePoint(long x,long z,double y){X=x;Z=z;Y=y;}}
  private struct RouteConstraint{public double T,Low,High,Ground;}
  private sealed class RouteEnvelope{public bool Blocked;public double WaterFraction;public RouteConstraint[] Samples;}
  private double NaturalRoadHeight(long x,long z){double ground=terrain.Ground(x,z),h=(float)ground;if(hydrology!=null){var water=hydrology.Sample(x,z,ground);h+=water.Weight*(water.BedHeight-h);}var city=settlements.Sample(x,z);return h+city.Weight*(city.Height-h);}
  private struct RouteGround{public double Height,Water;public bool Wet,Occupied;}
  private RouteGround Survey(long x,long z)
  {
   var city=settlements.Sample(x,z);if(city.Lot!=null&&city.Lot.Occupied)return new RouteGround{Occupied=true};double ground=terrain.Ground(x,z),h=(float)ground;var result=new RouteGround();
   if(hydrology!=null){var water=hydrology.Sample(x,z,ground);h+=water.Weight*(water.BedHeight-h);result.Wet=water.Wet;result.Water=water.WaterHeight;}result.Height=h+city.Weight*(city.Height-h);return result;
  }
  private static double RouteDistance(RoutePoint a,RoutePoint b){double x=CoordinateConverter.Difference(a.X,b.X),z=CoordinateConverter.Difference(a.Z,b.Z);return Math.Sqrt(x*x+z*z);}
  private RoutePoint Point(long x,long z){return new RoutePoint(x,z,NaturalRoadHeight(x,z));}
  private readonly Dictionary<InfiniteWorld.Core.ChunkCoordinate,RoutePoint> routingNodes=new Dictionary<InfiniteWorld.Core.ChunkCoordinate,RoutePoint>();private readonly Queue<InfiniteWorld.Core.ChunkCoordinate> routingNodeOrder=new Queue<InfiniteWorld.Core.ChunkCoordinate>();
  private RoutePoint RoutingNode(SettlementPlan city)
  {
   if(city.Accepted)return Point(city.X,city.Z);var key=new InfiniteWorld.Core.ChunkCoordinate(city.CellX,city.CellZ);RoutePoint node;lock(routingNodes)if(routingNodes.TryGetValue(key,out node))return node;double best=double.PositiveInfinity;node=Point(city.X,city.Z);
   for(int iz=0;iz<17;iz++)for(int ix=0;ix<17;ix++){long x=checked(city.CellX*4096+256+ix*224),z=checked(city.CellZ*4096+256+iz*224);if(hydrology!=null&&hydrology.Intersects(x-16,z-16,x+16,z+16))continue;double h=NaturalRoadHeight(x,z);var grades=new double[8];int at=0;double spread=0;
    for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){if(dx==0&&dz==0)continue;double delta=Math.Abs(NaturalRoadHeight(x+dx*32,z+dz*32)-h);grades[at++]=delta/(32*Math.Sqrt(dx*dx+dz*dz));spread=Math.Max(spread,delta);}Array.Sort(grades);double px=CoordinateConverter.Difference(x,city.X),pz=CoordinateConverter.Difference(z,city.Z);double cost=grades[1]*200+spread*2+h*.1+Math.Sqrt(px*px+pz*pz)*.002;if(cost<best){best=cost;node=new RoutePoint(x,z,h);}}
   lock(routingNodes)if(!routingNodes.ContainsKey(key)){if(routingNodes.Count>=256)routingNodes.Remove(routingNodeOrder.Dequeue());routingNodes.Add(key,node);routingNodeOrder.Enqueue(key);}return node;
  }
  private List<RoutePoint> Route(RoutePoint start,RoutePoint goal,out int expanded)
  {
   const int step=32;expanded=0;double dx=CoordinateConverter.Difference(goal.X,start.X),dz=CoordinateConverter.Difference(goal.Z,start.Z);int gx=(int)Math.Round(dx/step),gz=(int)Math.Round(dz/step);int minX=Math.Min(0,gx)-24,maxX=Math.Max(0,gx)+24,minZ=Math.Min(0,gz)-24,maxZ=Math.Max(0,gz)+24;
   long cellX0=InfiniteWorld.Core.CoordinateConverter.FloorDivide(Math.Min(start.X,goal.X),4096),cellX1=InfiniteWorld.Core.CoordinateConverter.FloorDivide(Math.Max(start.X,goal.X),4096),cellZ0=InfiniteWorld.Core.CoordinateConverter.FloorDivide(Math.Min(start.Z,goal.Z),4096),cellZ1=InfiniteWorld.Core.CoordinateConverter.FloorDivide(Math.Max(start.Z,goal.Z),4096);
   minX=((int)Math.Ceiling((double)((decimal)cellX0*4096+32-start.X)/32));maxX=((int)Math.Floor((double)((decimal)(cellX1+1)*4096-32-start.X)/32));minZ=((int)Math.Ceiling((double)((decimal)cellZ0*4096+32-start.Z)/32));maxZ=((int)Math.Floor((double)((decimal)(cellZ1+1)*4096-32-start.Z)/32));
   var origin=new RouteState{Y=(int)Math.Round(start.Y+.5)};var closed=new HashSet<RouteState>();var records=new Dictionary<RouteState,RouteRecord>();records.Add(origin,new RouteRecord{Cost=0,Height=start.Y});var heap=new RouteHeap();heap.Add(new RouteQueue{State=origin,Priority=RouteDistance(start,goal)});var environment=new Dictionary<long,RouteEnvelope>();var known=new Dictionary<long,RouteGround>(8192);var samples=new List<RouteConstraint>(48);
   while(heap.Count>0&&expanded<120000&&records.Count<240000&&heap.Count<320000){var row=heap.Pop();RouteRecord previous=records[row.State];if(row.Cost!=previous.Cost||!closed.Add(row.State))continue;var state=row.State;expanded++;
    long ax=checked(start.X+state.X*32L),az=checked(start.Z+state.Z*32L);if(state.X==gx&&state.Z==gz){ax=goal.X;az=goal.Z;if(Math.Abs(previous.Height-goal.Y)<.001){var points=new List<RoutePoint>();while(true){var rec=records[state];long x=checked(start.X+state.X*32L),z=checked(start.Z+state.Z*32L);if(state.X==gx&&state.Z==gz){x=goal.X;z=goal.Z;}points.Add(new RoutePoint(x,z,rec.Height));if(!rec.HasParent)break;state=rec.Parent;}points.Reverse();return points;}}
    for(int nz=-1;nz<=1;nz++)for(int nx=-1;nx<=1;nx++){if(nx==0&&nz==0)continue;int bx=state.X+nx,bz=state.Z+nz;if(bx<minX||bx>maxX||bz<minZ||bz>maxZ)continue;bool target=bx==gx&&bz==gz;long wx=target?goal.X:checked(start.X+bx*32L),wz=target?goal.Z:checked(start.Z+bz*32L);double vx=wx-ax,vz=wz-az,length=Math.Sqrt(vx*vx+vz*vz);if(length<1)continue;
     long key=(((long)(state.X-minX)*(maxZ-minZ+1)+state.Z-minZ)*9+(nz+1)*3+nx+1);RouteEnvelope bounds;if(!environment.TryGetValue(key,out bounds)){
      samples.Clear();int wetSamples=0;bool blocked=false;int steps=Math.Max(1,(int)Math.Ceiling(length/8));for(int k=0;k<=steps;k++){double t=k/(double)steps;for(int side=-1;side<=1;side++){long px=checked(ax+(long)Math.Round(vx*t-side*vz/length*6)),pz=checked(az+(long)Math.Round(vz*t+side*vx/length*6));long spot=((px-start.X)<<24)^((pz-start.Z)&0xffffff);RouteGround at;if(!known.TryGetValue(spot,out at)){at=Survey(px,pz);if(known.Count<400000)known.Add(spot,at);}if(at.Occupied){blocked=true;break;}double h=at.Height,minHeight=h-12,maxHeight=h+4;if(at.Wet){minHeight=Math.Max(minHeight,at.Water+4);maxHeight=Math.Max(maxHeight,at.Water+32);wetSamples++;}samples.Add(new RouteConstraint{T=t,Low=minHeight,High=maxHeight,Ground=h});}if(blocked)break;}
      bounds=new RouteEnvelope{Blocked=blocked,WaterFraction=wetSamples/(double)Math.Max(1,samples.Count),Samples=blocked?null:samples.ToArray()};if(environment.Count<120000)environment.Add(key,bounds);
     }if(bounds.Blocked)continue;// Reserve grade headroom for integer-coordinate resampling and bridge approaches.
     double low=previous.Height-length*.085,high=previous.Height+length*.085;
     foreach(var sample in bounds.Samples){if(sample.T==0){if(previous.Height<sample.Low||previous.Height>sample.High){low=1;high=0;break;}}else{low=Math.Max(low,(sample.Low-previous.Height*(1-sample.T))/sample.T);high=Math.Min(high,(sample.High-previous.Height*(1-sample.T))/sample.T);}}
     int first=target?(int)Math.Round(goal.Y+.5):(int)Math.Ceiling(low+.5),last=target?first:(int)Math.Floor(high+.5);int ideal=(int)Math.Round(NaturalRoadHeight(wx,wz)+.5);for(int band=first;band<=last;band++){if(band!=first&&band!=last&&band!=Math.Max(first,Math.Min(last,ideal)))continue;double y=target?goal.Y:band-.5;if(y<low-1e-6||y>high+1e-6||band<4||band>248)continue;double earth=0;foreach(var sample in bounds.Samples)earth+=Math.Abs(previous.Height+(y-previous.Height)*sample.T-sample.Ground);double cost=row.Cost+length*(1+earth/Math.Max(1,bounds.Samples.Length)*.03+bounds.WaterFraction*2)+Math.Abs(y-previous.Height)*8;var next=new RouteState{X=bx,Z=bz,Y=band};if(closed.Contains(next))continue;RouteRecord old;if(records.TryGetValue(next,out old)&&old.Cost<=cost)continue;records[next]=new RouteRecord{Cost=cost,Height=y,Parent=state,HasParent=true};double ox=CoordinateConverter.Difference(goal.X,wx),oz=CoordinateConverter.Difference(goal.Z,wz);heap.Add(new RouteQueue{State=next,Cost=cost,Priority=cost+2.5*(Math.Sqrt(ox*ox+oz*oz)+8*Math.Abs(goal.Y-y))});}
    }
   }return null;
  }
  private bool FlattenTerrainBridges(List<long> xs,List<long> zs,List<double> ys,string id,out bool[] bridgeDeck)
  {
   var flat=new bool[ys.Count];bridgeDeck=flat;if(hydrology==null)return true;for(int i=0;i<ys.Count;i++)if(hydrology.Sample(xs[i],zs[i]).Wet)for(int j=Math.Max(0,i-1);j<=Math.Min(ys.Count-1,i+1);j++)flat[j]=true;
   var plans=new Dictionary<InfiniteWorld.Core.ChunkCoordinate,CatchmentPlan>();for(int i=0;i<xs.Count;i++){var key=new InfiniteWorld.Core.ChunkCoordinate(InfiniteWorld.Core.CoordinateConverter.FloorDivide(xs[i],4096),InfiniteWorld.Core.CoordinateConverter.FloorDivide(zs[i],4096));if(!plans.ContainsKey(key))plans.Add(key,hydrology.Plan(key.X,key.Z));}
   var temporary=new RegionalRoadPlan(id,xs.ToArray(),zs.ToArray(),ys.ToArray(),0,0);foreach(var crossing in BridgePlanner.Crossings(temporary,plans.Values)){if(crossing.RequiresReroute)return false;double radius=crossing.Span/2+8;for(int i=0;i<xs.Count;i++){double dx=CoordinateConverter.Difference(xs[i],crossing.X),dz=CoordinateConverter.Difference(zs[i],crossing.Z);if(dx*dx+dz*dz<=radius*radius)flat[i]=true;}}
   for(int pass=0;pass<32;pass++){double change=0;for(int i=0;i<ys.Count;i++){if(!flat[i])continue;int last=i;double high=ys[i];while(last+1<ys.Count&&flat[last+1])high=Math.Max(high,ys[++last]);if(Distance(xs[last],zs[last],xs[i],zs[i])>128)return false;high=Math.Ceiling(high-1e-7);for(int j=i;j<=last;j++){change=Math.Max(change,high-ys[j]);ys[j]=high;}i=last;}
    for(int i=1;i<ys.Count;i++){double low=ys[i-1]-(flat[i]&&flat[i-1]?0:.09*Distance(xs[i],zs[i],xs[i-1],zs[i-1]));if(ys[i]<low){change=Math.Max(change,low-ys[i]);ys[i]=low;}}
    for(int i=ys.Count-2;i>=0;i--){double low=ys[i+1]-(flat[i]&&flat[i+1]?0:.09*Distance(xs[i],zs[i],xs[i+1],zs[i+1]));if(ys[i]<low){change=Math.Max(change,low-ys[i]);ys[i]=low;}}
    if(change<1e-6)return true;
   }return false;
  }
  private RegionalRoadPlan BuildTerrainEdge(long cx,long cz,bool north,string id)
  {
   var timer=Stopwatch.StartNew();var a=settlements.Plan(cx,cz);var b=settlements.Plan(cx+(north?0:1),cz+(north?1:0));int sign=north?(b.Z>a.Z?1:-1):(b.X>a.X?1:-1);
   var start=RoutingNode(a);var end=RoutingNode(b);var gateA=a.Accepted?Point(a.X+(a.Orientation==0?sign*(a.HalfSize+16):0),a.Z+(a.Orientation==90?sign*(a.HalfSize+16):0)):start;var gateB=b.Accepted?Point(b.X-(b.Orientation==0?sign*(b.HalfSize+16):0),b.Z-(b.Orientation==90?sign*(b.HalfSize+16):0)):end;
   int expanded;var path=Route(gateA,gateB,out expanded);if(path==null)return new RegionalRoadPlan(id,new long[0],new long[0],new double[0],0,0,"bounded terrain route unavailable from "+gateA.X+","+gateA.Z+" y="+gateA.Y+" to "+gateB.X+","+gateB.Z+" y="+gateB.Y,expanded,timer.Elapsed.TotalMilliseconds);
   if(RouteDistance(start,gateA)>0)path.Insert(0,start);if(RouteDistance(gateB,end)>0)path.Add(end);var xs=new List<long>();var zs=new List<long>();var ys=new List<double>();
   for(int i=1;i<path.Count;i++){var p=path[i-1];var q=path[i];int steps=Math.Max(1,(int)Math.Ceiling(RouteDistance(p,q)/8));for(int j=0;j<steps;j++){double t=j/(double)steps;xs.Add(checked(p.X+(long)Math.Round((q.X-p.X)*t)));zs.Add(checked(p.Z+(long)Math.Round((q.Z-p.Z)*t)));ys.Add(p.Y+(q.Y-p.Y)*t);}}xs.Add(end.X);zs.Add(end.Z);ys.Add(end.Y);
   bool[] bridgeDeck;if(!FlattenTerrainBridges(xs,zs,ys,id,out bridgeDeck))return new RegionalRoadPlan(id,new long[0],new long[0],new double[0],0,0,"bridge span/deck constraints require reroute",expanded,timer.Elapsed.TotalMilliseconds);
   double earthwork=0,grade=0,fill=0,cut=0;for(int i=0;i<ys.Count;i++){double delta=ys[i]-NaturalRoadHeight(xs[i],zs[i]);if(!bridgeDeck[i]){earthwork=Math.Max(earthwork,Math.Abs(delta));fill=Math.Max(fill,delta);cut=Math.Max(cut,-delta);}else if(delta>32)return new RegionalRoadPlan(id,new long[0],new long[0],new double[0],0,0,"bridge exceeds supported vertical clearance",expanded,timer.Elapsed.TotalMilliseconds);if(i>0)grade=Math.Max(grade,Math.Abs(ys[i]-ys[i-1])/Math.Max(1,Distance(xs[i],zs[i],xs[i-1],zs[i-1])));}
   if(cut>12.001||fill>4.001||grade>.11||Math.Abs(ys[0]-start.Y)>.001||Math.Abs(ys[ys.Count-1]-end.Y)>.001)return new RegionalRoadPlan(id,new long[0],new long[0],new double[0],grade,earthwork,"terrain envelope rejected fill="+fill+" cut="+cut+" grade="+grade+" startDelta="+(ys[0]-start.Y)+" endDelta="+(ys[ys.Count-1]-end.Y),expanded,timer.Elapsed.TotalMilliseconds);
   return new RegionalRoadPlan(id,xs.ToArray(),zs.ToArray(),ys.ToArray(),grade,earthwork,null,expanded,timer.Elapsed.TotalMilliseconds,fill,cut,bridgeDeck);
  }
 }
}
