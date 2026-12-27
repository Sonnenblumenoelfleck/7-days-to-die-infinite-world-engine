using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Rivers of natural-v1. Channels follow eroded valley floors as smooth curves.
 // Catchments are linked: a river leaves its basin through the lowest pass into a
 // lower neighbour, so systems run for many kilometres. The 160-block influence
 // limit is that of the release planner.
 public sealed partial class HydrologyPlanner
 {
  public const string NaturalVersion="natural-valley-drainage-v1";
  private const int NaturalStep=64,NaturalGrid=(CatchmentSize-2*Margin)/NaturalStep+1,Headwaters=9,CurveParts=4,Bucket=128;
  private sealed class NodeHeap
  {
   private readonly List<KeyValuePair<double,int>> items=new List<KeyValuePair<double,int>>();public int Count{get{return items.Count;}}
   private static bool Before(KeyValuePair<double,int> a,KeyValuePair<double,int> b){return a.Key<b.Key||a.Key==b.Key&&a.Value<b.Value;}
   public void Add(double cost,int node){var v=new KeyValuePair<double,int>(cost,node);int i=items.Count;items.Add(v);while(i>0){int p=(i-1)/2;if(!Before(v,items[p]))break;items[i]=items[p];i=p;}items[i]=v;}
   public KeyValuePair<double,int> Pop(){var first=items[0];var last=items[items.Count-1];items.RemoveAt(items.Count-1);if(items.Count>0){int i=0;while(i*2+1<items.Count){int c=i*2+1;if(c+1<items.Count&&Before(items[c+1],items[c]))c++;if(!Before(items[c],last))break;items[i]=items[c];i=c;}items[i]=last;}return first;}
  }
  // Stage 1 of a catchment depends on terrain only. Neighbours read each other's
  // stage 1, never a finished plan, so linked rivers need no recursion.
  private sealed class Basin
  {
   public long[] X=new long[NaturalGrid*NaturalGrid],Z=new long[NaturalGrid*NaturalGrid];public double[] Height=new double[NaturalGrid*NaturalGrid],Wet=new double[NaturalGrid*NaturalGrid],Distance=new double[NaturalGrid*NaturalGrid],Water=new double[NaturalGrid*NaturalGrid],Floor=new double[NaturalGrid*NaturalGrid];public int[] Parent=new int[NaturalGrid*NaturalGrid];public List<int> Sequence=new List<int>(NaturalGrid*NaturalGrid);public bool[] Blocked;public int Sink;public double Radius;public bool WantsLake;
   public double Level{get{return Water[Sink];}}
  }
  // A river that leaves one catchment and enters the next one through a shared pass.
  private sealed class RiverLink{public long FromX,FromZ,ToX,ToZ;public int Exit,Entry;public long[] X,Z;public double[] Water;public Dictionary<int,double> Outlet;public int Flow;}
  private const int BasinCache=48,LinkCache=192;private const double Gap=34;// deepest water gap a linking river may cut
  private readonly Dictionary<ChunkCoordinate,Lazy<Basin>> basins=new Dictionary<ChunkCoordinate,Lazy<Basin>>();private readonly Queue<ChunkCoordinate> basinOrder=new Queue<ChunkCoordinate>();
  private readonly Dictionary<ChunkCoordinate,Lazy<RiverLink>> links=new Dictionary<ChunkCoordinate,Lazy<RiverLink>>();private readonly Queue<ChunkCoordinate> linkOrder=new Queue<ChunkCoordinate>();private readonly object stageGate=new object();
  private T Stage<T>(Dictionary<ChunkCoordinate,Lazy<T>> cache,Queue<ChunkCoordinate> order,int limit,long cx,long cz,Func<T> build)
  {
   Lazy<T> found;var key=new ChunkCoordinate(cx,cz);lock(stageGate){if(!cache.TryGetValue(key,out found)){found=new Lazy<T>(build,LazyThreadSafetyMode.ExecutionAndPublication);if(cache.Count==limit)cache.Remove(order.Dequeue());cache.Add(key,found);order.Enqueue(key);}}
   // Lazy keeps an error for good. The next caller gets a fresh attempt instead; its place in the order stays, so the limit holds.
   try{return found.Value;}catch{lock(stageGate){Lazy<T> current;if(cache.TryGetValue(key,out current)&&ReferenceEquals(current,found))cache[key]=new Lazy<T>(build,LazyThreadSafetyMode.ExecutionAndPublication);}throw;}
  }
  private Basin BasinAt(long cx,long cz){return Stage(basins,basinOrder,BasinCache,cx,cz,()=>BuildBasin(cx,cz));}
  private RiverLink LinkFrom(long cx,long cz){return Stage(links,linkOrder,LinkCache,cx,cz,()=>BuildLink(cx,cz));}
  // River density selects contiguous wet regions instead of isolated catchments.
  private bool Flows(long cx,long cz){if(density>=100)return true;if(density<=0)return false;double u=.5+.80*terrain.Natural.Noise(cx*CatchmentSize+2048,cz*CatchmentSize+2048,15000,2075)+((AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1400)%100)/100.0-.5)*.16;return u<density/100.0;}
  private static readonly int[] sideX={1,-1,0,0},sideZ={0,0,1,-1};
  // The receiving neighbour of a river, or -1. Valley floors strictly fall: no cycles.
  private int Downstream(long cx,long cz){if(!Flows(cx,cz))return -1;int k=terrain.Natural.ValleyAt(cx,cz).Next;return k>=0&&Flows(checked(cx+sideX[k]),checked(cz+sideZ[k]))?k:-1;}
  private int Upstream(long cx,long cz,int depth){int sum=1;if(depth>0)for(int k=0;k<4;k++){long nx=checked(cx+sideX[k]),nz=checked(cz+sideZ[k]);int down=Downstream(nx,nz);if(down>=0&&nx+sideX[down]==cx&&nz+sideZ[down]==cz)sum+=Upstream(nx,nz,depth-1);}return sum;}
  private void Snap(long bx,long bz,out long x,out long z,out double height,out double wet)
  {
   // Move every routing node to the lowest nearby ground: the lattice then
   // follows real valley floors and leaves no 45-degree channel pattern.
   var natural=terrain.Natural;double best=double.PositiveInfinity;x=bx;z=bz;height=wet=0;for(int dz=-20;dz<=20;dz+=10)for(int dx=-20;dx<=20;dx+=10){var p=natural.Relief(bx+dx,bz+dz);double score=p.Height+(dx*dx+dz*dz)*.0008-p.Wetness*2+natural.Noise(bx+dx,bz+dz,70,2070)*1.1;if(score<best){best=score;x=bx+dx;z=bz+dz;height=p.Height;wet=p.Wetness;}}
  }
  // Lowest ground of a 24-block corridor: smoothed channels stay inside their valley.
  private double CorridorLow(long ax,long az,long bx,long bz){double low=double.PositiveInfinity,length=Math.Max(1,Length(ax-bx,az-bz));int steps=(int)Math.Ceiling(length/6);for(int k=0;k<=steps;k++)for(int side=-12;side<=12;side+=12){double t=k/(double)steps;long px=checked(ax+(long)Math.Round((bx-ax)*t-(bz-az)/length*side)),pz=checked(az+(long)Math.Round((bz-az)*t+(bx-ax)/length*side));low=Math.Min(low,terrain.Natural.HeightAt(px,pz));}return low;}
  private Basin BuildBasin(long cx,long cz)
  {
   var natural=terrain.Natural;long ox=checked(cx*CatchmentSize),oz=checked(cz*CatchmentSize),seed=terrain.Profile.Seed;int n=NaturalGrid,count=n*n,sink=0;var basin=new Basin{WantsLake=AdvancedWorldGenerator.Hash(cx,cz,seed,1401)%100<(ulong)lakeFrequency};long[] x=basin.X,z=basin.Z;double[] height=basin.Height,wet=basin.Wet,distance=basin.Distance,water=basin.Water,floor=basin.Floor;int[] parent=basin.Parent;
   ulong hash=AdvancedWorldGenerator.Hash(cx,cz,seed,1440);bool large=hash%100<(ulong)largeLakeFrequency;double radius=basin.Radius=Math.Min(1024,(large?480+(hash>>16)%320:(hash>>24)%100<35?144+(hash>>32)%112:48+(hash>>40)%64)/100.0*lakeSize),minimum=double.PositiveInfinity;
   // The basin collects at its valley node, which every linked river also uses.
   var site=natural.ValleyAt(cx,cz);basin.Radius=radius=Math.Max(24,Math.Min(radius,(Math.Min(Math.Min(site.X-ox,ox+CatchmentSize-site.X),Math.Min(site.Z-oz,oz+CatchmentSize-site.Z))-256)/1.4));
   for(int i=0;i<count;i++){Snap(checked(ox+Margin+i%n*NaturalStep),checked(oz+Margin+i/n*NaturalStep),out x[i],out z[i],out height[i],out wet[i]);if(Math.Abs(x[i]-site.X)<=130&&Math.Abs(z[i]-site.Z)<=130&&height[i]<minimum){minimum=height[i];sink=i;}}
   basin.Sink=sink;var detour=new double[count];
   // Low-energy rivers wander: broad soft and hard ground lengthens straight runs.
   for(int i=0;i<count;i++)detour[i]=1+1.5*NaturalTerrain.Smooth(-.35,.45,natural.Noise(x[i],z[i],260,2071)+.4*natural.Noise(x[i],z[i],120,2072));
   var visited=new bool[count];var sequence=basin.Sequence;for(int i=0;i<count;i++){distance[i]=double.PositiveInfinity;parent[i]=-1;}distance[sink]=0;var heap=new NodeHeap();heap.Add(0,sink);
   while(heap.Count>0){int a=heap.Pop().Value;if(visited[a])continue;visited[a]=true;sequence.Add(a);int ax=a%n,az=a/n;
    for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){int bx=ax+dx,bz=az+dz;if(dx==0&&dz==0||bx<0||bz<0||bx>=n||bz>=n)continue;int b=bz*n+bx;if(visited[b])continue;
     // Upstream ground below downstream ground would have to be cut open.
     double length=Length(x[b]-x[a],z[b]-z[a]),rise=height[b]-height[a],cost=length*detour[b]*(3.2-2.4*wet[b])+Math.Max(0,-rise)*70+Math.Max(0,rise-length*.025)*14,next=distance[a]+cost;if(next<distance[b]){distance[b]=next;parent[b]=a;heap.Add(next,b);}}}
   for(int i=0;i<count;i++)water[i]=height[i]-2.4;
   foreach(int a in sequence){int b=parent[a];if(b<0)continue;double low=CorridorLow(x[a],z[a],x[b],z[b]);floor[a]=low;if(b==sink&&low-2.4<water[sink]&&low>minimum-3)water[sink]=low-2.4;}
   // Ground below the basin level cannot drain into it; everything above it can.
   double level=water[sink];var blocked=new bool[count];foreach(int a in sequence){int b=parent[a];if(b<0)continue;blocked[a]=blocked[b]||floor[a]-2.4<level||height[a]-2.4<level;if(!blocked[a])water[a]=Math.Min(water[a],floor[a]-2.4);}
   for(int i=count-1;i>0;i--){int a=sequence[i],b=parent[a];if(!blocked[a]&&b!=sink)water[b]=Math.Min(water[b],Math.Min(water[a],floor[a]-2.4));}basin.Blocked=blocked;
   for(int i=1;i<count;i++)Grade(basin,water,sequence[i],parent[sequence[i]]);
   return basin;
  }
  // Reaches meet a lake at its own level instead of stepping down at the shore.
  private static void Grade(Basin b,double[] water,int a,int down){double grade=b.WantsLake&&Length(b.X[a]-b.X[b.Sink],b.Z[a]-b.Z[b.Sink])<b.Radius*1.45+48?0:.021;water[a]=Math.Min(water[a],water[down]+Length(b.X[a]-b.X[down],b.Z[a]-b.Z[down])*grade);}
  private static bool[] Usable(Basin b,double[] water){var usable=new bool[water.Length];usable[b.Sink]=water[b.Sink]>=8;for(int i=1;i<water.Length;i++){int a=b.Sequence[i],down=b.Parent[a];usable[a]=usable[down]&&!b.Blocked[a]&&b.Height[a]-water[a]<=15&&b.Floor[a]-water[down]<=15;}return usable;}
  private RiverLink BuildLink(long cx,long cz){int k=Downstream(cx,cz);return k<0?null:Route(cx,cz,k);}
  private RiverLink Route(long cx,long cz,int side)
  {
   int dx=sideX[side],dz=sideZ[side],n=NaturalGrid,rows=n,columns=2*Margin/NaturalStep-1;long tx=checked(cx+dx),tz=checked(cz+dz);var a=BasinAt(cx,cz);var b=BasinAt(tx,tz);if(b.Level>a.Level-.3||a.Level<8)return null;var usable=Usable(b,b.Water);
   // Highest ground an outlet has to cut on its way from the sink to each node.
   var cut=new double[n*n];foreach(int i in a.Sequence){int p=a.Parent[i];cut[i]=p<0?0:Math.Max(cut[p],Math.Max(a.Height[i],a.Floor[i])-a.Level);}
   Func<int,int> exit=r=>dx!=0?r*n+(dx>0?n-1:0):(dz>0?n-1:0)*n+r,entry=r=>dx!=0?r*n+(dx>0?0:n-1):(dz>0?0:n-1)*n+r;
   int total=rows*columns;var x=new long[total];var z=new long[total];var height=new double[total];var wet=new double[total];var cost=new double[total];var from=new int[total];var done=new bool[total];long ox=checked(cx*CatchmentSize),oz=checked(cz*CatchmentSize);
   for(int i=0;i<total;i++){int r=i/columns,c=i%columns+1;long along=Margin+r*NaturalStep,across=dx+dz>0?CatchmentSize-Margin+c*NaturalStep:Margin-c*NaturalStep;Snap(checked(ox+(dx!=0?across:along)),checked(oz+(dx!=0?along:across)),out x[i],out z[i],out height[i],out wet[i]);cost[i]=double.PositiveInfinity;from[i]=-1;}
   var heap=new NodeHeap();Func<int,double> dig=i=>Math.Max(0,height[i]-2.4-a.Level);
   for(int r=0;r<rows;r++)for(int e=Math.Max(0,r-1);e<=Math.Min(rows-1,r+1);e++){int start=exit(e),i=r*columns;if(cut[start]>Gap||dig(i)>Gap-2)continue;double c=cut[start]*90+a.Distance[start]*.25+Length(x[i]-a.X[start],z[i]-a.Z[start])*(3-2*wet[i])+dig(i)*40;if(c<cost[i]){cost[i]=c;from[i]=-2-start;heap.Add(c,i);}}
   while(heap.Count>0){int i=heap.Pop().Value;if(done[i])continue;done[i]=true;int r=i/columns,c=i%columns;for(int er=-1;er<=1;er++)for(int ec=-1;ec<=1;ec++){int qr=r+er,qc=c+ec;if(qr<0||qc<0||qr>=rows||qc>=columns)continue;int q=qr*columns+qc;if(done[q]||dig(q)>Gap-2)continue;double next=cost[i]+Length(x[q]-x[i],z[q]-z[i])*(3-2*wet[q])+dig(q)*40;if(next<cost[q]){cost[q]=next;from[q]=i;heap.Add(next,q);}}}
   int last=-1,into=-1;double best=double.PositiveInfinity;for(int r=0;r<rows;r++)for(int e=Math.Max(0,r-1);e<=Math.Min(rows-1,r+1);e++){int i=r*columns+columns-1,end=entry(e);if(!usable[end]||b.Water[end]>a.Level-.2)continue;double c=cost[i]+b.Distance[end]*.25+Length(x[i]-b.X[end],z[i]-b.Z[end])*(3-2*wet[i]);if(c<best){best=c;last=i;into=end;}}
   if(last<0||double.IsInfinity(best))return null;
   var strip=new List<int>();int at=last;while(at>=0){strip.Add(at);at=from[at];}strip.Reverse();int leave=-2-at;var way=new List<int>();for(int i=leave;i>=0;i=a.Parent[i])way.Add(i);way.Reverse();
   var px=new List<long>();var pz=new List<long>();var ground=new List<double>();foreach(int i in way){px.Add(a.X[i]);pz.Add(a.Z[i]);ground.Add(a.Height[i]);}foreach(int i in strip){px.Add(x[i]);pz.Add(z[i]);ground.Add(height[i]);}px.Add(b.X[into]);pz.Add(b.Z[into]);ground.Add(b.Height[into]);
   // Falling water surface between both fixed ends, below every corridor.
   int m=px.Count;var w=new double[m];for(int i=0;i<m;i++)w[i]=i==0?a.Level:Math.Max(b.Water[into],Math.Min(w[i-1],ground[i]-2.4));for(int i=1;i<m;i++){double low=CorridorLow(px[i-1],pz[i-1],px[i],pz[i])-2.4;if(low<b.Water[into]-3.4)return null;low=Math.Max(low,b.Water[into]);if(i>1)w[i-1]=Math.Min(w[i-1],low);w[i]=Math.Min(w[i],Math.Min(w[i-1],low));}
   if(w[m-1]<b.Water[into])return null;w[m-1]=b.Water[into];for(int i=m-2;i>=0;i--)w[i]=Math.Min(w[i],w[i+1]+Length(px[i]-px[i+1],pz[i]-pz[i+1])*.03);if(w[0]<a.Level-.01)return null;for(int i=1;i<m;i++)if(ground[i]-w[i]>Gap+2||w[i]>w[i-1]+1e-9)return null;
   var link=new RiverLink{FromX=cx,FromZ=cz,ToX=tx,ToZ=tz,Exit=leave,Entry=into,X=new long[strip.Count],Z=new long[strip.Count],Water=new double[strip.Count],Outlet=new Dictionary<int,double>(),Flow=4+3*Math.Min(9,Upstream(cx,cz,3))};for(int i=0;i<way.Count;i++)link.Outlet[way[i]]=w[i];for(int i=0;i<strip.Count;i++){link.X[i]=px[way.Count+i];link.Z[i]=pz[way.Count+i];link.Water[i]=w[way.Count+i];}return link;
  }
  private CatchmentPlan BuildNatural(long cx,long cz)
  {
   long ox=checked(cx*CatchmentSize),oz=checked(cz*CatchmentSize),seed=terrain.Profile.Seed;int n=NaturalGrid,count=n*n;string id=NaturalVersion+":"+terrain.Profile.Fingerprint+":"+cx+":"+cz;
   bool inactive=!Flows(cx,cz),dry=inactive&&dryRiverbeds,isolated=lakeFrequency>0&&AdvancedWorldGenerator.Hash(cx,cz,seed,1449)%100<25;if(inactive&&!dryRiverbeds&&!isolated)return new CatchmentPlan(id,checked(ox+2048),checked(oz+2048),0,0,new List<RiverReach>(),0);
   var basin=BasinAt(cx,cz);long[] x=basin.X,z=basin.Z;double[] height=basin.Height;int sink=basin.Sink;double radius=basin.Radius;bool wantsLake=basin.WantsLake;var reaches=new List<RiverReach>();
   if(inactive&&!dryRiverbeds){var pond=wantsLake?LakePlan.Build(terrain,x[sink],z[sink],height[sink]-2,radius,seed):null;return new CatchmentPlan(id,x[sink],z[sink],height[sink]-2,pond==null?0:radius,reaches,0,false,pond);}
   RiverLink outlet=dry?null:LinkFrom(cx,cz);var inlets=new List<RiverLink>();if(!dry)for(int k=0;k<4;k++){long ux=checked(cx+sideX[k]),uz=checked(cz+sideZ[k]);int d=Downstream(ux,uz);if(d<0||ux+sideX[d]!=cx||uz+sideZ[d]!=cz)continue;var link=LinkFrom(ux,uz);if(link!=null&&link.ToX==cx&&link.ToZ==cz)inlets.Add(link);}
   // One drainage tree. The outlet runs along a branch of it in reverse; every
   // other branch that reaches the outlet joins it, so channels never cross.
   var next=(int[])basin.Parent.Clone();var water=(double[])basin.Water.Clone();var fixedLevel=new bool[count];var discharge=new int[count];
   if(outlet!=null){int previous=-1;for(int i=outlet.Exit;i>=0;i=basin.Parent[i]){next[i]=previous;previous=i;water[i]=outlet.Outlet[i];fixedLevel[i]=true;}}
   foreach(var link in inlets)for(int i=link.Entry;i>=0&&!(outlet!=null&&outlet.Outlet.ContainsKey(i));i=basin.Parent[i])fixedLevel[i]=true;
   for(int i=1;i<count;i++){int a=basin.Sequence[i];if(!fixedLevel[a])Grade(basin,water,a,basin.Parent[a]);}
   var usable=Usable(basin,water);var channel=new List<int>();var entering=new Dictionary<int,List<RiverLink>>();
   Action<int,int> flow=(start,amount)=>{for(int a=start;a>=0;a=next[a]){if(discharge[a]==0)channel.Add(a);discharge[a]+=amount;}};
   foreach(var link in inlets){List<RiverLink> list;if(!entering.TryGetValue(link.Entry,out list))entering.Add(link.Entry,list=new List<RiverLink>());list.Add(link);flow(link.Entry,link.Flow);}
   // Headwaters: strongest remaining drainage first, separated from channels
   // that already exist. Later sources join the network at confluences.
   var candidates=new List<int>();for(int i=0;i<count;i++)if(usable[i]&&Length(x[i]-x[sink],z[i]-z[sink])>=640)candidates.Add(i);
   var merit=new double[count];foreach(int i in candidates)merit[i]=basin.Wet[i]*900+(height[i]-height[sink])*14+Length(x[i]-x[sink],z[i]-z[sink])*.55;candidates.Sort((a,b)=>merit[a]!=merit[b]?merit[b].CompareTo(merit[a]):a.CompareTo(b));int sources=0,limit=Headwaters-2*inlets.Count;
   if(outlet!=null)foreach(int i in outlet.Outlet.Keys)channel.Add(i);
   foreach(int i in candidates){if(sources>=limit)break;bool free=true;foreach(int c in channel)if(Math.Abs(x[c]-x[i])<420&&Math.Abs(z[c]-z[i])<420){free=false;break;}if(!free)continue;sources++;flow(i,1);}
   // The outgoing river has the same width on both sides of the border.
   if(outlet!=null)foreach(int i in outlet.Outlet.Keys)discharge[i]=Math.Max(discharge[i],outlet.Flow);
   foreach(int a in basin.Sequence)
   {
    if(discharge[a]==0)continue;int b=next[a];bool leaves=outlet!=null&&a==outlet.Exit;if(b<0&&!leaves)continue;long bx=leaves?outlet.X[0]:x[b],bz=leaves?outlet.Z[0]:z[b];double bw=leaves?outlet.Water[0]:water[b],mx=(x[a]+bx)*.5,mz=(z[a]+bz)*.5,mw=(water[a]+bw)*.5;bool source=true;
    for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){int ux=a%n+dx,uz=a/n+dz;if(ux<0||uz<0||ux>=n||uz>=n)continue;int up=uz*n+ux;if(up==a||discharge[up]==0||next[up]!=a)continue;source=false;Curve(reaches,id+":"+up+">"+a,(x[up]+x[a])*.5,(z[up]+z[a])*.5,(water[up]+water[a])*.5,x[a],z[a],water[a],mx,mz,mw,Math.Min(discharge[up],discharge[a]),discharge[a]);}
    List<RiverLink> arriving;if(entering.TryGetValue(a,out arriving))foreach(var link in arriving){source=false;int e=link.X.Length-1;Curve(reaches,id+":in"+link.FromX+","+link.FromZ,(link.X[e]+x[a])*.5,(link.Z[e]+z[a])*.5,(link.Water[e]+water[a])*.5,x[a],z[a],water[a],mx,mz,mw,Math.Min(link.Flow,discharge[a]),discharge[a]);}
    if(source)Curve(reaches,id+":"+a,x[a],z[a],water[a],(x[a]+mx)*.5,(z[a]+mz)*.5,(water[a]+mw)*.5,mx,mz,mw,discharge[a],discharge[a]);
    if(!leaves&&next[b]<0&&!(outlet!=null&&b==outlet.Exit))Curve(reaches,id+":"+a+">"+b,mx,mz,mw,(x[b]+mx)*.5,(z[b]+mz)*.5,(water[b]+mw)*.5,x[b],z[b],water[b],discharge[a],discharge[a]);
   }
   if(outlet!=null)Strip(reaches,outlet,x[outlet.Exit],z[outlet.Exit],water[outlet.Exit],BasinAt(outlet.ToX,outlet.ToZ));
   foreach(var link in inlets){var up=BasinAt(link.FromX,link.FromZ);Strip(reaches,link,up.X[link.Exit],up.Z[link.Exit],link.Outlet[link.Exit],basin);}
   // Through-flowing rivers widen into a lake only in part of the basins.
   if(outlet!=null&&inlets.Count>0&&AdvancedWorldGenerator.Hash(cx,cz,seed,1450)%100>=55)wantsLake=false;
   LakePlan lake=null;if((reaches.Count>0||isolated)&&wantsLake)lake=LakePlan.Build(terrain,x[sink],z[sink],reaches.Count==0?height[sink]-2:water[sink],radius,seed);
   return new CatchmentPlan(id,x[sink],z[sink],lake==null?water[sink]:lake.WaterHeight,lake==null?0:radius,reaches,Math.Max(0,limit-sources),dry,lake,new ReachIndex(ox,oz,reaches));
  }
  // Identical on both sides of the border: every value comes from the shared link.
  private void Strip(List<RiverReach> output,RiverLink link,long ax,long az,double aw,Basin to)
  {
   string id=NaturalVersion+":link:"+link.FromX+":"+link.FromZ;int m=link.X.Length;Func<int,double> px=i=>i<0?ax:i>=m?to.X[link.Entry]:link.X[i],pz=i=>i<0?az:i>=m?to.Z[link.Entry]:link.Z[i],pw=i=>i<0?aw:i>=m?to.Water[link.Entry]:link.Water[i];
   for(int i=0;i<m;i++)Curve(output,id+":"+i,(px(i-1)+px(i))*.5,(pz(i-1)+pz(i))*.5,(pw(i-1)+pw(i))*.5,px(i),pz(i),pw(i),(px(i)+px(i+1))*.5,(pz(i)+pz(i+1))*.5,(pw(i)+pw(i+1))*.5,link.Flow,link.Flow);
  }
  private void Curve(List<RiverReach> output,string id,double x0,double z0,double w0,double x1,double z1,double w1,double x2,double z2,double w2,int from,int to)
  {
   // Nearly straight pieces need no subdivision; deviation is a quarter of |P0-2P1+P2|.
   double bx=x0-2*x1+x2,bz=z0-2*z1+z2,bend=Math.Sqrt(bx*bx+bz*bz)*.25;int parts=bend<.8?1:bend<3?2:bend<8?3:CurveParts;long px=(long)Math.Round(x0),pz=(long)Math.Round(z0);double pw=w0;for(int k=1;k<=parts;k++){double t=k/(double)parts,s=1-t;long nx=(long)Math.Round(s*s*x0+2*s*t*x1+t*t*x2),nz=(long)Math.Round(s*s*z0+2*s*t*z1+t*t*z2);double nw=s*s*w0+2*s*t*w1+t*t*w2;if(nx==px&&nz==pz&&k<parts)continue;double flow=from+(to-from)*t,root=Math.Sqrt(flow);if(nx!=px||nz!=pz)output.Add(new RiverReach(id+":"+k,px,pz,nx,nz,pw,nw,(1.6+root*1.9)*size/100.0,1+root*.5,k==parts?to:from));px=nx;pz=nz;pw=nw;}
  }
  /// <summary>Reaches near a 128-block bucket; a sample never scans a whole river network.</summary>
  internal sealed class ReachIndex
  {
   private readonly long ox,oz;private readonly RiverReach[][] cells=new RiverReach[(CatchmentSize/Bucket)*(CatchmentSize/Bucket)][];private static readonly RiverReach[] none=new RiverReach[0];
   public ReachIndex(long ox,long oz,List<RiverReach> reaches){this.ox=ox;this.oz=oz;int n=CatchmentSize/Bucket;for(int z=0;z<n;z++)for(int x=0;x<n;x++){long ax=ox+x*Bucket,az=oz+z*Bucket;List<RiverReach> near=null;foreach(var r in reaches)if(Math.Max(r.X0,r.X1)+160>=ax&&Math.Min(r.X0,r.X1)-160<=ax+Bucket&&Math.Max(r.Z0,r.Z1)+160>=az&&Math.Min(r.Z0,r.Z1)-160<=az+Bucket)(near??(near=new List<RiverReach>())).Add(r);cells[z*n+x]=near==null?none:near.ToArray();}}
   public RiverReach[] Near(long x,long z){return cells[(int)((z-oz)/Bucket)*(CatchmentSize/Bucket)+(int)((x-ox)/Bucket)];}
  }
  private HydrologySample SampleNatural(CatchmentPlan plan,long x,long z,double ground)
  {
   var result=new HydrologySample{WaterDistance=-1000000};if(plan.Index==null&&plan.Lake==null)return result;var near=plan.Index==null?null:plan.Index.Near(x,z);if((near==null||near.Length==0)&&(plan.Lake==null||plan.Lake.ShoreDistance(x,z)<-96))return result;
   if(double.IsNaN(ground))ground=terrain.Ground(x,z);double edge=-1000000,level=0,depth=0,half=1,surface=ground,weight=0,hold=double.NegativeInfinity;string owner=null;
   if(near!=null)foreach(var r in near){double dx=r.X1-r.X0,dz=r.Z1-r.Z0,px=x-r.X0,pz=z-r.Z0,t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/(dx*dx+dz*dz)));px-=dx*t;pz-=dz*t;double d=Math.Sqrt(px*px+pz*pz)-r.Width,water=r.Water0+(r.Water1-r.Water0)*t;
    if(d<4)hold=Math.Max(hold,water+.3);if(-d>edge){edge=-d;level=water;depth=r.Depth;half=r.Width;owner=r.Id;}
    // Valley sides rise 1:4 to 1:5 on average, wider where more has to be removed.
    double valley=Math.Min(154,24+r.Width+Math.Max(0,ground-water)*7.5);if(d>=valley||d<0)continue;double w=1-NaturalTerrain.Smooth(0,1,d/valley),carved=ground+w*(water+.35+Math.Min(2.2,d*.045)-ground);weight=Math.Max(weight,w);if(carved<surface)surface=carved;}
   if(edge>0){double t=1-edge/half;surface=level-depth*(1-t*t);weight=1;}
   else if(edge>-26){double levee=level+.35;if(surface<levee){double w=1-NaturalTerrain.Smooth(5,26,-edge);surface+=w*(levee-surface);weight=Math.Max(weight,w);}if(surface<hold){surface=hold;weight=1;}}
   bool wet=edge>0;double distance=edge;
   if(plan.Lake!=null){var lake=plan.Lake.Sample(x,z,terrain,plan.IsDry,plan.Id);double shore=plan.IsDry?-1000000:lake.WaterDistance;if(lake.Weight>0){double h=ground+lake.Weight*(lake.BedHeight-ground);bool island=lake.ReachId.EndsWith(":island",StringComparison.Ordinal);
     if(island){surface=h;wet=false;distance=shore;weight=1;owner=lake.ReachId;}
     else if(shore>0){surface=wet?Math.Min(surface,h):h;level=lake.WaterHeight;wet=true;distance=Math.Max(distance,shore);weight=1;owner=lake.ReachId;}
     else if(!wet){if(shore>-14)hold=Math.Max(hold,lake.WaterHeight+.3);surface=Math.Max(hold,weight>0?Math.Min(surface,h):h);weight=Math.Max(weight,lake.Weight);distance=Math.Max(distance,shore);if(owner==null||lake.Weight>=weight)owner=lake.ReachId;}}}
   if(plan.IsDry){wet=false;distance=-1000000;}
   result.WaterDistance=distance;result.Wet=wet;result.WaterHeight=level;result.Weight=weight;result.BedHeight=weight>0?ground+(surface-ground)/weight:ground;result.ReachId=owner;return result;
  }
 }
}
