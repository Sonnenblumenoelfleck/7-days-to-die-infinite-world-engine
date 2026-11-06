using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum IweRoadKind { None, Asphalt, Dirt }
 public struct IweRoadSample { public IweRoadKind Kind;public double Weight;public float Height;public bool Reserved; }
 public sealed class IweRoadSegment
 {
  public readonly long CellX,Row;public readonly long[] Z;public readonly float[] Heights;public readonly bool HasHut,Usable;public readonly long HutX,HutZ;public readonly float HutHeight;
  internal IweRoadSegment(long cx,long row,long[] z,float[] heights,bool hut,long hx,long hz,float hy,bool usable){Usable=usable;CellX=cx;Row=row;Z=z;Heights=heights;HasHut=hut;HutX=hx;HutZ=hz;HutHeight=hy;}
  public string Id{get{return "road-preview-v1:"+CellX+":"+Row;}}
 }
 /// <summary>Global reservation shared by native prefab placement and diagnostics.
 /// Native integer projection is fallible; the stable identity remains Int64.</summary>
 public sealed class IweVanillaPoiPlan
 {
  public const string PrefabName="remnant_oldwest_03";public const int Width=8,Height=7,Depth=8;
  public readonly long CellX,Row,X,Z;public readonly int Y;public byte Rotation{get{return 0;}}
  public string Id{get{return "pp3:"+CellX.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+Row.ToString(System.Globalization.CultureInfo.InvariantCulture);}}
  // Derived from the original b10 prefab's y=0 terrain cells by the native
  // catalog probe. Native loading verifies all 64 cells against this summary.
  private static readonly byte[] gravelRows={132,106,80,39,2,92,2,20};
  public static bool OriginalGravel(int x,int z){if(x<0||x>=Width||z<0||z>=Depth)throw new ArgumentOutOfRangeException();return (gravelRows[z]&(1<<x))!=0;}
  public bool GravelAt(long x,long z){long dx=checked(x-X),dz=checked(z-Z);return dx>=0&&dx<Width&&dz>=0&&dz<Depth&&OriginalGravel((int)dx,(int)dz);}
  public IweVanillaPoiPlan(long cellX,long row,long centerX,long centerZ,float ground){CellX=cellX;Row=row;X=checked(centerX-4);Z=checked(centerZ-4);Y=checked((int)Math.Round(ground,MidpointRounding.AwayFromZero));}
  public static IweVanillaPoiPlan From(IweRoadSegment s){return s.HasHut?new IweVanillaPoiPlan(s.CellX,s.Row,s.HutX,s.HutZ,s.HutHeight):null;}
  public bool TryNativeOrigin(out int x,out int z){x=z=0;if(X<NativeCoordinateWindow.MinimumNativeBlock||Z<NativeCoordinateWindow.MinimumNativeBlock||X>NativeCoordinateWindow.NativeBlockLimit-Width||Z>NativeCoordinateWindow.NativeBlockLimit-Depth)return false;x=checked((int)X);z=checked((int)Z);return true;}
 }
 /// <summary>Bounded deterministic corridor routing. No world-size array, native chunks or Unity access.</summary>
 public sealed class IweInfrastructurePlanner
 {
  public const string Version="cities-native-pois-preview-v5";
  private readonly RegionalWorldSettings settings;private readonly CoherentTerrainProvider terrain;private readonly object gate=new object();
  private readonly Dictionary<ChunkCoordinate,IweRoadSegment> cache=new Dictionary<ChunkCoordinate,IweRoadSegment>();private readonly Queue<ChunkCoordinate> order=new Queue<ChunkCoordinate>();
  public IweInfrastructurePlanner(CoherentTerrainProvider terrain,RegionalWorldSettings settings=null){this.settings=settings??RegionalWorldSettings.Default;this.terrain=terrain;}
  private int Anchor(long x,long row){int best=16;double cost=double.MaxValue;for(int k=12;k<=20;k++){long z=checked(row*2048+(k-16)*32);double h=terrain.Sample(x,z).Height;double c=h+Math.Abs(k-16)*1.5;if(c<cost){cost=c;best=k;}}return best;}
  public IweRoadSegment Segment(long cellX,long row){var key=new ChunkCoordinate(cellX,row);lock(gate){IweRoadSegment found;if(cache.TryGetValue(key,out found))return found;found=Build(cellX,row);if(cache.Count==64)cache.Remove(order.Dequeue());cache.Add(key,found);order.Enqueue(key);return found;}}
  private IweRoadSegment Build(long cx,long row)
  {
   long origin=checked(cx*1024),baseZ=checked(row*2048);int start=Anchor(origin,row),end=Anchor(checked(origin+1024),row);var ground=new float[33,33];for(int i=0;i<33;i++)for(int k=0;k<33;k++)ground[i,k]=terrain.Sample(checked(origin+i*32),checked(baseZ+(k-16)*32)).Height;
   // Joint route/elevation DP. Each node is (longitudinal station, lateral
   // station, integer road elevation). Hard bounds: +/-6m earthworks and
   // <=2m per 32m station (6.25%, below the 8% target).
   var lattice=new double[33,33,256];var parent=new ushort[33,33,256];int startH=(int)(ground[0,start]+.5f),endH=(int)(ground[32,end]+.5f);lattice[0,start,startH]=1;
   for(int i=1;i<33;i++)for(int k=0;k<33;k++){if(i==32&&k!=end)continue;int lo=Math.Max(1,(int)Math.Ceiling(ground[i,k]-6)),hi=Math.Min(250,(int)Math.Floor(ground[i,k]+6));for(int y=lo;y<=hi;y++){if(i==32&&y!=endH)continue;double best=double.MaxValue;int selected=0;for(int pk=Math.Max(0,k-1);pk<=Math.Min(32,k+1);pk++)for(int py=Math.Max(1,y-2);py<=Math.Min(250,y+2);py++){double old=lattice[i-1,pk,py];if(old==0)continue;double cut=y-ground[i,k],value=old+1+Math.Abs(k-pk)*2+cut*cut*.2+Math.Abs(y-py)*.1;if(value<best){best=value;selected=pk*256+py;}}if(selected!=0){lattice[i,k,y]=best;parent[i,k,y]=(ushort)selected;}}}
   var z=new long[33];var h=new float[33];bool usable=lattice[32,end,endH]>0;int at=end,atH=endH;
   if(usable){for(int i=32;i>=0;i--){z[i]=checked(baseZ+(at-16)*32);h[i]=atH;if(i>0){int previous=parent[i,at,atH];at=previous/256;atH=previous%256;}}}
   else for(int i=0;i<33;i++){int k=(int)Math.Round(start+(end-start)*i/32.0);z[i]=checked(baseZ+(k-16)*32);h[i]=ground[i,k];}
   if(usable)for(int i=0;i<32;i++)for(int part=0;part<8;part++){float t=part/8f;long gx=origin+i*32+part*4,gz=(long)Math.Round(z[i]+(z[i+1]-z[i])*t);float deck=h[i]+(h[i+1]-h[i])*t;foreach(int lateral in new[]{-5,0,5})if(Math.Abs(terrain.Sample(gx,gz+lateral).Height-deck)>6)usable=false;}
   bool hut=false;long hx=checked(origin+512),hz=z[16];float hy=h[16];
   if(usable&&AdvancedWorldGenerator.Hash(cx,row,terrain.Profile.Seed,311)%100<(ulong)settings.WildernessPoiDensity){double best=double.MaxValue;foreach(int side in new[]{-1,1})foreach(int length in new[]{96,128,160,192,224,256}){long candidate=checked(z[16]+side*length);float target=terrain.Sample(hx,candidate).Height;if(Math.Abs(target-h[16])>length*.12)continue;double cost=0;bool valid=true;for(int d=0;d<=length;d+=8){float desired=h[16]+(target-h[16])*d/length;double cut=Math.Abs(terrain.Sample(hx,z[16]+side*d).Height-desired);cost+=cut;if(cut>6)valid=false;}for(int dz=-8;dz<=8;dz+=4)for(int dx=-8;dx<=8;dx+=4)if(Math.Abs(terrain.Sample(hx+dx,candidate+dz).Height-target)>2.5)valid=false;if(valid&&cost<best){best=cost;hut=true;hz=candidate;hy=target;}}}
   return new IweRoadSegment(cx,row,z,h,hut,hx,hz,hy,usable);
  }
  public IweRoadSegment[] Nearby(long x,long z,int radius=2){if(radius<0||radius>4)throw new ArgumentOutOfRangeException("radius");var result=new List<IweRoadSegment>();long cx=CoordinateConverter.FloorDivide(x,1024),row=CoordinateConverter.FloorDivide(z+1024,2048);for(int dz=-1;dz<=1;dz++)for(int dx=-radius;dx<=radius;dx++)result.Add(Segment(cx+dx,row+dz));return result.ToArray();}
  private static void Offer(ref IweRoadSample result,double distance,double halfWidth,float height,IweRoadKind kind){double w=Math.Max(0,Math.Min(1,(halfWidth+24-distance)/24));w=w*w*(3-2*w);if(w>result.Weight){result.Weight=w;result.Height=height;result.Kind=distance<=halfWidth?kind:IweRoadKind.None;result.Reserved=w>0;}}
  public IweRoadSample Sample(long x,long z)
  {
   long row=CoordinateConverter.FloorDivide(checked(z+1024),2048),baseZ=checked(row*2048);var result=new IweRoadSample();if(Math.Abs((decimal)z-baseZ)>850)return result;
   long cx=CoordinateConverter.FloorDivide(x,1024);var segment=Segment(cx,row);if(!segment.Usable)return result;int i=(int)CoordinateConverter.PositiveRemainder(x,1024)/32;double u=CoordinateConverter.PositiveRemainder(x,32)/32.0;double distance=(double)((decimal)z-segment.Z[i])-(segment.Z[i+1]-segment.Z[i])*u;float height=(float)(segment.Heights[i]+(segment.Heights[i+1]-segment.Heights[i])*u);Offer(ref result,Math.Abs(distance),5,height,IweRoadKind.Asphalt);
   if(segment.HasHut){double dz=(double)((decimal)z-segment.Z[16]),length=(double)((decimal)segment.HutZ-segment.Z[16]),t=dz/length;if(t>=0&&t<=1){float branch=(float)(segment.Heights[16]+(segment.HutHeight-segment.Heights[16])*t);Offer(ref result,(double)Math.Abs((decimal)x-segment.HutX),2,branch,IweRoadKind.Dirt);}double pad=(double)Math.Max(Math.Abs((decimal)x-segment.HutX),Math.Abs((decimal)z-segment.HutZ));if(pad<=7)result=new IweRoadSample{Kind=IweRoadKind.Dirt,Weight=1,Height=segment.HutHeight,Reserved=true};else Offer(ref result,pad,7,segment.HutHeight,IweRoadKind.Dirt);}
   return result;
  }
 }
}
