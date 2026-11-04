using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum IweRoadKind { None, Asphalt, Dirt }
 public struct IweRoadSample { public IweRoadKind Kind;public double Weight;public float Height;public bool Reserved; }
 public sealed class IweRoadSegment
 {
  public readonly long CellX,Row;public readonly long[] Z;public readonly float[] Heights;public readonly bool HasHut;public readonly long HutX,HutZ;public readonly float HutHeight;
  internal IweRoadSegment(long cx,long row,long[] z,float[] heights,bool hut,long hx,long hz,float hy){CellX=cx;Row=row;Z=z;Heights=heights;HasHut=hut;HutX=hx;HutZ=hz;HutHeight=hy;}
  public string Id{get{return "road-preview-v1:"+CellX+":"+Row;}}
 }
 /// <summary>Bounded deterministic corridor routing. No world-size array, native chunks or Unity access.</summary>
 public sealed class IweInfrastructurePlanner
 {
  public const string Version="roads-huts-native-deco-preview-v1";
  private readonly CoherentTerrainProvider terrain;private readonly object gate=new object();
  private readonly Dictionary<ChunkCoordinate,IweRoadSegment> cache=new Dictionary<ChunkCoordinate,IweRoadSegment>();private readonly Queue<ChunkCoordinate> order=new Queue<ChunkCoordinate>();
  public IweInfrastructurePlanner(CoherentTerrainProvider terrain){this.terrain=terrain;}
  private int Anchor(long x,long row){int best=16;double cost=double.MaxValue;for(int k=12;k<=20;k++){long z=checked(row*2048+(k-16)*32);double h=terrain.Sample(x,z).Height;double c=h+Math.Abs(k-16)*1.5;if(c<cost){cost=c;best=k;}}return best;}
  public IweRoadSegment Segment(long cellX,long row){var key=new ChunkCoordinate(cellX,row);lock(gate){IweRoadSegment found;if(cache.TryGetValue(key,out found))return found;found=Build(cellX,row);if(cache.Count==64)cache.Remove(order.Dequeue());cache.Add(key,found);order.Enqueue(key);return found;}}
  private IweRoadSegment Build(long cx,long row)
  {
   long origin=checked(cx*1024),baseZ=checked(row*2048);int start=Anchor(origin,row),end=Anchor(checked(origin+1024),row);var ground=new float[33,33];var costs=new double[33,33];var previous=new int[33,33];
   for(int i=0;i<33;i++)for(int k=0;k<33;k++){ground[i,k]=terrain.Sample(checked(origin+i*32),checked(baseZ+(k-16)*32)).Height;costs[i,k]=double.MaxValue;}costs[0,start]=0;
   for(int i=1;i<33;i++)for(int k=0;k<33;k++)for(int p=Math.Max(0,k-1);p<=Math.Min(32,k+1);p++){if(costs[i-1,p]==double.MaxValue)continue;double slope=Math.Abs(ground[i,k]-ground[i-1,p])/32;double cost=costs[i-1,p]+Math.Abs(k-p)*2+slope*slope*800+ground[i,k]*.04+Math.Abs(k-16)*.03;if(cost<costs[i,k]){costs[i,k]=cost;previous[i,k]=p;}}
   var z=new long[33];var h=new float[33];int at=end;for(int i=32;i>=0;i--){z[i]=checked(baseZ+(at-16)*32);h[i]=ground[i,at];if(i>0)at=previous[i,at];}
   // Identical endpoint heights on both sides of a segment seam. A 15% grade
   // envelope is feasible because endpoint heights are limited to 64..168m.
   h[0]=Math.Max(64,Math.Min(168,h[0]));h[32]=Math.Max(64,Math.Min(168,h[32]));float first=h[0],last=h[32];
   for(int i=1;i<32;i++){float low=Math.Max(first-i*4.8f,last-(32-i)*4.8f),high=Math.Min(first+i*4.8f,last+(32-i)*4.8f);h[i]=Math.Max(low,Math.Min(high,h[i]));}
   for(int i=1;i<32;i++)h[i]=Math.Max(h[i-1]-4.8f,Math.Min(h[i-1]+4.8f,h[i]));for(int i=31;i>0;i--)h[i]=Math.Max(h[i+1]-4.8f,Math.Min(h[i+1]+4.8f,h[i]));
   bool hut=(AdvancedWorldGenerator.Hash(cx,row,terrain.Profile.Seed,311)&3)==0;int side=(AdvancedWorldGenerator.Hash(cx,row,terrain.Profile.Seed,312)&1)==0?1:-1;long hx=checked(origin+512),hz=checked(z[16]+side*256);float hy=terrain.Sample(hx,hz).Height;hy=Math.Max(h[16]-28,Math.Min(h[16]+28,hy));
   return new IweRoadSegment(cx,row,z,h,hut,hx,hz,hy);
  }
  private static void Offer(ref IweRoadSample result,double distance,double halfWidth,float height,IweRoadKind kind){double w=Math.Max(0,Math.Min(1,(halfWidth+10-distance)/10));w=w*w*(3-2*w);if(w>result.Weight){result.Weight=w;result.Height=height;result.Kind=distance<=halfWidth?kind:IweRoadKind.None;result.Reserved=w>0;}}
  public IweRoadSample Sample(long x,long z)
  {
   long row=CoordinateConverter.FloorDivide(checked(z+1024),2048),baseZ=checked(row*2048);var result=new IweRoadSample();if(Math.Abs((decimal)z-baseZ)>850)return result;
   long cx=CoordinateConverter.FloorDivide(x,1024);var segment=Segment(cx,row);int i=(int)CoordinateConverter.PositiveRemainder(x,1024)/32;double u=CoordinateConverter.PositiveRemainder(x,32)/32.0;double distance=(double)((decimal)z-segment.Z[i])-(segment.Z[i+1]-segment.Z[i])*u;float height=(float)(segment.Heights[i]+(segment.Heights[i+1]-segment.Heights[i])*u);Offer(ref result,Math.Abs(distance),5,height,IweRoadKind.Asphalt);
   if(segment.HasHut){double dz=(double)((decimal)z-segment.Z[16]),length=(double)((decimal)segment.HutZ-segment.Z[16]),t=dz/length;if(t>=0&&t<=1){float branch=(float)(segment.Heights[16]+(segment.HutHeight-segment.Heights[16])*t);Offer(ref result,(double)Math.Abs((decimal)x-segment.HutX),2,branch,IweRoadKind.Dirt);}double pad=(double)Math.Max(Math.Abs((decimal)x-segment.HutX),Math.Abs((decimal)z-segment.HutZ));Offer(ref result,pad,7,segment.HutHeight,IweRoadKind.Dirt);}
   return result;
  }
 }
}
