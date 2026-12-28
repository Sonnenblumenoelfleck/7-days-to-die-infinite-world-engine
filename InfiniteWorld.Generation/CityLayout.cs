using System;using InfiniteWorld.Core;
using System.Collections.Generic;
using System.Linq;
namespace InfiniteWorld.Generation
{
 /// <summary>One straight street run between two crossings, in world blocks.</summary>
 public struct CityStreet
 {
  public readonly long X0,Z0,X1,Z1;public readonly int Width;public readonly bool Dirt,Main;
  public CityStreet(long x0,long z0,long x1,long z1,int width,bool dirt,bool main){X0=Math.Min(x0,x1);Z0=Math.Min(z0,z1);X1=Math.Max(x0,x1);Z1=Math.Max(z0,z1);Width=width;Dirt=dirt;Main=main;}
 }
 /// <summary>
 /// Settlements of natural-v1. A main street carries the regional road through the
 /// town; blocks of different length lie on both sides, each side with its own
 /// crossings. Districts are contiguous, the outline is irregular, and some cross
 /// streets are missing. A street is only left out if every remaining street stays
 /// connected and no lot loses the street it faces.
 /// Coordinates u/v are relative to the centre, u along the main street.
 /// </summary>
 public sealed class CityLayout
 {
  public const string Version="city-districts-v1";
  private const int Bucket=32,Margin=16;
  private sealed class Block{public int Side,Row,Column;public double U0,U1,V0,V1;public bool Active,Outer;public SettlementZone Zone;public double U{get{return (U0+U1)/2;}}public double V{get{return (V0+V1)/2;}}}
  private sealed class Run{public int A,B,Width;public double U0,V0,U1,V1;public bool Cross,Main,Kept=true;public double Drop;}
  public readonly CityStreet[] Streets;public readonly SettlementLot[] Lots;public readonly int Blocks,MissingStreets;
  private readonly long minX,minZ;private readonly int n;private readonly short[][] streetIndex,lotIndex;private readonly float[] distance;private readonly long centerX,centerZ;private readonly bool turned;private readonly ulong key;private readonly SettlementKind kind;private readonly SettlementCharacter? character;private readonly double half;

  internal CityLayout(string id,long x,long z,SettlementKind kind,int half,int orientation,ulong key,int density,Func<long,long,double> ground,SettlementCharacter? character=null)
  {
   this.character=character;
   centerX=x;centerZ=z;turned=orientation==90;this.key=key;this.kind=kind;this.half=half;
   var blocks=new List<Block>();var runs=new List<Run>();for(int side=-1;side<=1;side+=2)Side(side,blocks);Outline(blocks);Zones(blocks);int missing;Connect(blocks,runs,out missing);MissingStreets=missing;blocks.RemoveAll(b=>!b.Active);Blocks=blocks.Count;
   Streets=runs.Where(r=>r.Kept).Select(r=>{long x0,z0,x1,z1;World(r.U0,r.V0,out x0,out z0);World(r.U1,r.V1,out x1,out z1);bool dirt=!r.Main&&(kind==SettlementKind.Hamlet||kind==SettlementKind.Village&&r.Cross&&Unit((int)r.U0,(int)r.V0,7)<.45||character.HasValue&&kind<=SettlementKind.SmallTown&&Unit((int)r.U0,(int)r.V0,7)<RegionalCharacter.Dirt(character.Value));return new CityStreet(x0,z0,x1,z1,r.Width,dirt,r.Main);}).ToArray();
   var lots=new List<SettlementLot>();foreach(var block in blocks)Divide(id,block,density,ground,lots);Lots=lots.ToArray();
   // Square buckets for the per-column lookup and the distance to the built-up area.
   int reach=half+IweSettlementPlanner.BlendWidth+Bucket;n=2*((reach+Bucket-1)/Bucket);minX=checked(x-n/2*Bucket);minZ=checked(z-n/2*Bucket);var streets=new List<short>[n*n];var own=new List<short>[n*n];distance=new float[n*n];for(int i=0;i<distance.Length;i++)distance[i]=1e6f;
   for(int i=0;i<Streets.Length;i++){var s=Streets[i];int w=s.Width/2+1;Cover(streets,i,s.X0-w,s.Z0-w,s.X1+w,s.Z1+w);}for(int i=0;i<Lots.Length;i++){var l=Lots[i];Cover(own,i,l.X-l.Width/2,l.Z-l.Depth/2,l.X+(l.Width+1)/2,l.Z+(l.Depth+1)/2);}
   for(int i=0;i<distance.Length;i++)if(streets[i]!=null||own[i]!=null)distance[i]=0;
   for(int pass=0;pass<2;pass++){int d=pass==0?1:-1;for(int iz=pass==0?0:n-1;iz>=0&&iz<n;iz+=d)for(int ix=pass==0?0:n-1;ix>=0&&ix<n;ix+=d)for(int k=0;k<4;k++){int ax=ix+(k==0?-1:k==1?0:k==2?1:-1)*d,az=iz+(k==3?0:-1)*d;if(ax<0||az<0||ax>=n||az>=n)continue;distance[iz*n+ix]=Math.Min(distance[iz*n+ix],distance[az*n+ax]+(k==0||k==2?Bucket*1.4142f:Bucket));}}
   streetIndex=streets.Select(v=>v==null?null:v.ToArray()).ToArray();lotIndex=own.Select(v=>v==null?null:v.ToArray()).ToArray();
  }
  private double Unit(int a,int b,int stream){return (AdvancedWorldGenerator.Hash(a,b,unchecked((long)key),stream)>>11)*(1.0/9007199254740992.0);}
  private void World(double u,double v,out long x,out long z){long a=(long)Math.Round(u),b=(long)Math.Round(v);x=centerX+(turned?b:a);z=centerZ+(turned?a:b);}
  private void Cover(List<short>[] index,int item,long x0,long z0,long x1,long z1){for(int iz=(int)Math.Max(0,(z0-minZ)/Bucket);iz<=Math.Min(n-1,(z1-minZ)/Bucket);iz++)for(int ix=(int)Math.Max(0,(x0-minX)/Bucket);ix<=Math.Min(n-1,(x1-minX)/Bucket);ix++){int i=iz*n+ix;if(index[i]==null)index[i]=new List<short>();index[i].Add((short)item);}}

  // Rows are two lots deep. The rows at the main street and at the edge of town
  // take larger lots. Every row keeps the crossings of its side of the town.
  private void Side(int side,List<Block> blocks)
  {
   // A hamlet is a single row of houses on each side of the road.
   if(kind==SettlementKind.Hamlet){for(int k=0;k<2;k++)blocks.Add(new Block{Side=side,Column=k,U0=k==0?4-half:0,U1=k==0?0:half-4,V1=side*62});return;}
   var lines=new List<double>{0};bool town=kind>=SettlementKind.SmallTown;double v=0;for(int row=0;;row++){double depth=row==0&&town||row>=3?138:104;if(v+depth>half-4){if(v+104<=half-4)depth=104;else break;}v+=depth;lines.Add(v);}
   var cuts=new List<double>{0};foreach(int direction in new[]{-1,1}){double u=0;for(int i=0;;i++){double pick=Unit(side*direction,i,1);int length=pick<.34?104:pick<.78?152:200;if(u+length>half-4){if(half-4-u<104)break;length=104;}u+=length;cuts.Add(direction*u);}}cuts.Sort();
   for(int row=1;row<lines.Count;row++)for(int column=1;column<cuts.Count;column++)blocks.Add(new Block{Side=side,Row=row-1,Column=column-1,U0=cuts[column-1],U1=cuts[column],V0=side*lines[row-1],V1=side*lines[row]});
  }
  private double Radius(Block b){double u=b.U/half,v=b.V/(half*(character.HasValue?RegionalCharacter.Breadth(character.Value):.92));return Math.Sqrt(u*u+v*v);}
  private void Outline(List<Block> blocks)
  {
   foreach(var b in blocks)b.Active=Radius(b)+(Unit(b.Side*(b.Row+1),b.Column,2)-.5)*.34<.86||b.Row==0&&Math.Abs(b.U)<half*.55;
   // Every block is reached over a row of active blocks towards the main street.
   foreach(var b in blocks.OrderBy(v=>v.Row))if(b.Row>0&&b.Active&&!blocks.Any(c=>c.Active&&c.Side==b.Side&&c.Row==b.Row-1&&c.Column==b.Column))b.Active=false;
   foreach(var b in blocks)b.Outer=!blocks.Any(c=>c.Active&&c.Side==b.Side&&c.Row==b.Row+1&&c.Column==b.Column);
  }
  private void Zones(List<Block> blocks)
  {
   // Industry fills one end of one side of the town, away from the centre.
   int end=(key&1)==0?1:-1,side=(key&2)==0?1:-1;Block civic=null;double best=double.MaxValue;
   foreach(var b in blocks)
   {
    if(!b.Active)continue;double r=Radius(b)+(Unit(b.Side*(b.Row+1),b.Column,3)-.5)*.08,along=b.U*end/half;
    if(kind<=SettlementKind.Village)b.Zone=r<.45?SettlementZone.MixedUse:r<.80?SettlementZone.Residential:SettlementZone.Outskirts;
    else if(kind==SettlementKind.SmallTown)b.Zone=b.Side==side&&along>.42?SettlementZone.Industrial:b.Row==0&&r<.50?SettlementZone.Commercial:r<.78?SettlementZone.MediumDensityResidential:r<.95?SettlementZone.LowDensityResidential:SettlementZone.Outskirts;
    else b.Zone=r<.30?SettlementZone.Downtown:b.Side==side&&along>.40?SettlementZone.Industrial:b.Row==0&&r<.72?SettlementZone.Commercial:r<.40?SettlementZone.Commercial:r<.66?SettlementZone.MediumDensityResidential:r<.88?SettlementZone.LowDensityResidential:SettlementZone.Outskirts;
    if(character.HasValue)b.Zone=RegionalCharacter.Zone(character.Value,kind,b.Zone,r,along,b.Row==0,b.Side==side);
    if(kind>=SettlementKind.SmallTown&&b.Zone!=SettlementZone.Industrial&&b.Zone!=SettlementZone.Downtown){double score=Math.Abs(r-.38)+(b.Side==side?.3:0);if(score<best){best=score;civic=b;}}
   }
   if(civic!=null)civic.Zone=SettlementZone.Civic;
  }
  private static double MissingShare(SettlementZone z){return z==SettlementZone.Downtown?.10:z==SettlementZone.Commercial?.16:z==SettlementZone.Industrial?.42:z==SettlementZone.Outskirts?.45:z==SettlementZone.Civic?.25:.32;}
  private void Connect(List<Block> blocks,List<Run> runs,out int missing)
  {
   var nodes=new Dictionary<long,int>();Func<double,double,int> node=(u,v)=>{long k=((long)Math.Round(u)<<32)^(uint)(int)Math.Round(v);int i;if(!nodes.TryGetValue(k,out i))nodes.Add(k,i=nodes.Count);return i;};
   int main=kind>=SettlementKind.MediumTown?12:10,street=kind>=SettlementKind.SmallTown?8:6;
   // The main street always crosses the whole town; both sides open onto it.
   var stops=new SortedSet<double>{-half,half};foreach(var b in blocks)if(b.Active&&b.Row==0){stops.Add(b.U0);stops.Add(b.U1);}double from=double.NaN;foreach(double u in stops){if(!double.IsNaN(from))runs.Add(new Run{A=node(from,0),B=node(u,0),U0=from,U1=u,Width=main,Main=true});from=u;}
   if(kind==SettlementKind.Hamlet){runs.Add(new Run{A=node(0,0),B=node(0,62),V1=((key>>8)&1)==0?62:-62,Width=street,Cross=true});missing=1;foreach(var b in blocks)b.Outer=true;return;}
   foreach(var row in blocks.Where(b=>b.Active).GroupBy(b=>b.Side*(b.Row+1)))
   {
    var list=row.OrderBy(b=>b.Column).ToArray();foreach(var b in list)runs.Add(new Run{A=node(b.U0,b.V1),B=node(b.U1,b.V1),U0=b.U0,U1=b.U1,V0=b.V1,V1=b.V1,Width=street,Drop=b.Outer?Unit(row.Key,b.Column,5)-(b.Zone==SettlementZone.Outskirts?.55:.22):1});
    foreach(double u in list.SelectMany(b=>new[]{b.U0,b.U1}).Distinct()){var near=list.Where(b=>b.U0==u||b.U1==u).ToArray();bool avenue=u==0&&kind>=SettlementKind.MediumTown;double share=near.Average(b=>MissingShare(b.Zone));runs.Add(new Run{A=node(u,near[0].V0),B=node(u,near[0].V1),U0=u,U1=u,V0=near[0].V0,V1=near[0].V1,Width=avenue?10:street,Cross=true,Drop=avenue?1:Unit(row.Key,(int)u,6)-share});}
   }
   missing=0;foreach(var run in runs.Where(r=>!r.Main&&r.Drop<0).OrderBy(r=>r.Drop).ToArray())
   {
    run.Kept=false;// Everything that remains has to be reachable from the main street, without new dead ends.
    var parent=Enumerable.Range(0,nodes.Count).ToArray();var degree=new int[nodes.Count];Func<int,int> find=null;find=i=>parent[i]==i?i:parent[i]=find(parent[i]);foreach(var r in runs)if(r.Kept){parent[find(r.A)]=find(r.B);degree[r.A]++;degree[r.B]++;}
    int root=find(runs[0].A);if(runs.Any(r=>r.Kept&&find(r.A)!=root)||degree[run.A]==1||degree[run.B]==1){run.Kept=true;continue;}if(run.Cross)missing++;
   }
   // A row whose rear street is missing has lots at its front street only.
   foreach(var b in blocks)if(b.Active)b.Outer=b.Outer&&runs.Any(r=>!r.Kept&&!r.Cross&&r.V0==b.V1&&r.U0==b.U0);
  }
  private static readonly int[] sizes={27,44,62,102};
  private static double Preference(SettlementZone z,int size)
  {
   switch(z){case SettlementZone.Downtown:return size==44?5:size==62?4:size==102?1.6:.2;case SettlementZone.Commercial:return size==44?5:size==62?4:size==102?1.2:.9;case SettlementZone.Industrial:return size==62?4:size==44?3:size==102?1.8:1.2;case SettlementZone.Civic:return size==62?6:3;case SettlementZone.Outskirts:return size==62?4:size==102?.8:size==44?3:.6;default:return size==44?9:size==27?1.4:size==62?.5:0;}
  }
  private static double Built(SettlementZone z){return z==SettlementZone.Downtown?.97:z==SettlementZone.Commercial?.93:z==SettlementZone.Outskirts?.62:z==SettlementZone.LowDensityResidential?.84:.90;}
  private void Divide(string id,Block b,int density,Func<long,long,double> ground,List<SettlementLot> lots)
  {
   double low=Math.Min(b.V0,b.V1),high=Math.Max(b.V0,b.V1);bool lowIsFront=b.V0<b.V1;double inset=(b.Row==0?(kind>=SettlementKind.MediumTown?6:5):4)+1;int front=(int)Math.Ceiling(lowIsFront?low+inset:low+5),rear=(int)Math.Floor(lowIsFront?high-5:high-inset),depth=(rear-front)/2;
   for(int edge=0;edge<2;edge++)
   {
    bool atLow=edge==0;if(b.Outer&&atLow!=lowIsFront)continue;double u=b.U0+7,end=b.U1-7;var row=new List<int>();double used=0;
    while(true)
    {
     double total=0;foreach(int s in sizes)if(s<=(b.Outer?depth*2:depth)&&used+s<=end-u)total+=Preference(b.Zone,s);if(total<=0)break;double pick=Unit(b.Side*(b.Row*8+edge+1),b.Column*32+row.Count,8)*total;int chosen=0;foreach(int s in sizes)if(s<=(b.Outer?depth*2:depth)&&used+s<=end-u&&Preference(b.Zone,s)>0){chosen=s;if((pick-=Preference(b.Zone,s))<0)break;}row.Add(chosen);used+=chosen;
    }
    if(row.Count==0)continue;double gap=(end-u-used)/row.Count;double at=u+gap/2;for(int i=0;i<row.Count;i++)
    {
     int size=row[i];int cu=(int)Math.Floor(at)+size/2,cv=atLow?front+size/2:rear-(size+1)/2;at+=size+gap;long x,z;World(cu,cv,out x,out z);int rotation=turned?(atLow?1:3):(atLow?0:2);
     bool built=Unit(b.Side*(b.Row*8+edge+1),b.Column*32+i,9)<Built(b.Zone)*(character.HasValue?RegionalCharacter.Built(character.Value):1)*density/100.0;lots.Add(new SettlementLot(id+":lot:"+b.Side*(b.Row+1)+":"+b.Column+":"+edge+":"+i,x,z,(int)Math.Round(ground(x,z),MidpointRounding.AwayFromZero),size,size,rotation,b.Zone,built){Fill=true});
    }
   }
  }
  /// <summary>Blocks to the nearest street or lot, about zero inside of the town.</summary>
  internal double Distance(long x,long z)
  {
   double u=CoordinateConverter.Difference(x,minX)/Bucket-.5,v=CoordinateConverter.Difference(z,minZ)/Bucket-.5;if(u<0||v<0||u>=n-1||v>=n-1)return 1e6;int ix=(int)u,iz=(int)v,i=iz*n+ix;u-=ix;v-=iz;return (distance[i]*(1-u)+distance[i+1]*u)*(1-v)+(distance[i+n]*(1-u)+distance[i+n+1]*u)*v;
  }
  internal bool Find(long x,long z,out CityStreet street,out bool road,out SettlementLot lot)
  {
   street=default(CityStreet);road=false;lot=null;if(x<minX||z<minZ||x>=minX+n*(long)Bucket||z>=minZ+n*(long)Bucket)return false;int i=(int)((z-minZ)/Bucket)*n+(int)((x-minX)/Bucket);
   if(streetIndex[i]!=null)foreach(short k in streetIndex[i]){var s=Streets[k];int w=s.Width/2;if(x>=s.X0-w&&x<=s.X1+w&&z>=s.Z0-w&&z<=s.Z1+w&&(!road||s.Width>street.Width)){street=s;road=true;}}
   if(lotIndex[i]!=null)foreach(short k in lotIndex[i])if(Lots[k].Contains(x,z)){lot=Lots[k];break;}return road||lot!=null;
  }
 }
}
