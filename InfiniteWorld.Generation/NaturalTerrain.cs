using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct NaturalPoint
 {
  // Wetness is a 0..1 logarithmic measure of upslope drainage area, Relief the
  // 0..1 strength of the surrounding mountain system.
  public double Height,SlopeX,SlopeZ,Temperature,Humidity,Wetness,Relief,Ruggedness,Blight;
  public double Slope{get{return Math.Sqrt(SlopeX*SlopeX+SlopeZ*SlopeZ);}}
 }
 /// <summary>
 /// Terrain of the "natural-v1" profile: warped gradient noise forms continuous
 /// mountain belts, which are then eroded on a 32m lattice.
 ///
 /// Every erosion step reads direct neighbours only and the number of steps is
 /// fixed. A halo wider than that number therefore makes the tile interior bit
 /// identical to an erosion of the infinite plane: no seams, no load order.
 /// Only + - * / and sqrt are used, so results do not depend on a platform libm.
 /// </summary>
 public sealed class NaturalTerrain
 {
  public const string Shape="natural-v1";
  public const int Cell=32,TileCells=128,TileSize=Cell*TileCells;
  private const int Rounds=6,FlowSteps=8,StepsPerRound=FlowSteps+4,Halo=Rounds*StepsPerRound+4,Ring=2;
  private const int Stored=TileCells+2*Ring+1,ClimateStep=4,ClimateStored=TileCells/ClimateStep+1,Upwind=48,Slots=256,Ways=4;
  private sealed class Tile
  {
   public long X,Z;public readonly float[] Height=new float[Stored*Stored];public readonly byte[] Wetness=new byte[Stored*Stored],Ruggedness=new byte[Stored*Stored],Relief=new byte[Stored*Stored];
   public readonly float[] Temperature=new float[ClimateStored*ClimateStored],Humidity=new float[ClimateStored*ClimateStored],Blight=new float[ClimateStored*ClimateStored];
  }
  private struct Node{public double Height,Relief,Ruggedness,Talus;}
  private readonly long seed;private readonly double heightVariation,mountainHeight,mountainFrequency,hills,roughness,incision,erosion,sharpness,biomeScale;private readonly int hillScale;
  // Bounded. A colliding tile is rebuilt, never approximated.
  private readonly Tile[] slots=new Tile[Slots];private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,Lazy<Tile>> building=new Dictionary<ChunkCoordinate,Lazy<Tile>>();private long built;
  public long BuiltTiles{get{return Interlocked.Read(ref built);}}
  public NaturalTerrain(long seed,WorldgenOptions options)
  {
   if(options==null)throw new ArgumentException("natural-v1 requires explicit world generation options.");
   this.seed=seed;heightVariation=options.Factor("heightVariation");mountainHeight=options.Factor("mountainHeight");mountainFrequency=options.Factor("mountainFrequency");hills=1;hillScale=(int)(620/options.Factor("hillFrequency"));roughness=options.Factor("roughness");incision=options.Factor("valleyDepth");erosion=options.Factor("erosion");sharpness=options.Factor("mountainSharpness");biomeScale=options.Factor("biomeScale");
  }

  private static readonly double[] gradientX={1,.9238795325112867,.7071067811865476,.3826834323650898,0,-.3826834323650898,-.7071067811865476,-.9238795325112867,-1,-.9238795325112867,-.7071067811865476,-.3826834323650898,0,.3826834323650898,.7071067811865476,.9238795325112867};
  private double Corner(long gx,long gz,int channel,double dx,double dz){int g=(int)(AdvancedWorldGenerator.Hash(gx,gz,seed,channel)>>60);return gradientX[g]*dx+gradientX[(g+12)&15]*dz;}
  /// <summary>Gradient noise, about -1..1. The offset is added in lattice space and keeps full precision at any Int64 position.</summary>
  public double Noise(long x,long z,int scale,int channel,double offsetX=0,double offsetZ=0)
  {
   // Exact integer rotation (4,3,5) moves lattice lines away from the block axes.
   unchecked{long rx=x*4+z*3,rz=z*4-x*3;double ox=offsetX*4+offsetZ*3,oz=offsetZ*4-offsetX*3;int size=scale*5;
    long gx=CoordinateConverter.FloorDivide(rx,size),gz=CoordinateConverter.FloorDivide(rz,size);double a=(rx-gx*(long)size+ox)/size,b=(rz-gz*(long)size+oz)/size,fa=Math.Floor(a),fb=Math.Floor(b);gx+=(long)fa;gz+=(long)fb;a-=fa;b-=fb;
    double u=a*a*a*(a*(a*6-15)+10),v=b*b*b*(b*(b*6-15)+10);
    double p=Corner(gx,gz,channel,a,b),q=Corner(gx+1,gz,channel,a-1,b),r=Corner(gx,gz+1,channel,a,b-1),s=Corner(gx+1,gz+1,channel,a-1,b-1);
    p+=(q-p)*u;r+=(s-r)*u;return (p+(r-p)*v)*1.55;}
  }
  internal static double Smooth(double low,double high,double v){v=Math.Max(0,Math.Min(1,(v-low)/(high-low)));return v*v*(3-2*v);}
  // A dry, temperate and gentle start region: every seed can offer a safe spawn.
  private static double Origin(long x,long z){double dx=x,dz=z;return 1-Smooth(700,2600,Math.Sqrt(dx*dx+dz*dz));}

  // Regional valleys. Every 4 km cell has one valley node whose floor lies on a
  // broad regional slope; it leads to its lowest lower neighbour. Floors only fall,
  // so the network has no cycles and terrain already offers rivers a way to go.
  public struct ValleyNode{public long X,Z;public double Floor;public int Next;}
  private struct Valley{public long X,Z;public double Dx,Dz,From,To;}
  public const int ValleyCell=4096;private static readonly int[] sideX={1,-1,0,0},sideZ={0,0,1,-1};
  private void Site(long cx,long cz,out long x,out long z,out double floor)
  {
   ulong h=AdvancedWorldGenerator.Hash(cx,cz,seed,2100);unchecked{x=cx*ValleyCell+1088+(long)(h%1920);z=cz*ValleyCell+1088+(long)((h>>20)%1920);}
   double wx=Noise(x,z,3300,2001)*620+Noise(x,z,1100,2002)*190,wz=Noise(x,z,3300,2003)*620+Noise(x,z,1100,2004)*190,belt=Math.Abs(Noise(x,z,6200,2007,wx,wz)),active=Smooth(-.30,.22,Noise(x,z,11000,2008)+(mountainFrequency-1)*.35);
   floor=54+12*Noise(x,z,24000,2101)+5*Noise(x,z,9000,2005)+34*(1-Smooth(.03,.45,belt))*active*(1-Origin(x,z))+((h>>40)%1000)*.0012;floor=Math.Max(41,64+(floor-64)*Math.Min(1.2,heightVariation));
  }
  /// <summary>Valley node of a cell; Next is the side (+X,-X,+Z,-Z) of the receiving cell or -1 for a closed basin.</summary>
  public ValleyNode ValleyAt(long cx,long cz)
  {
   var node=new ValleyNode{Next=-1};Site(cx,cz,out node.X,out node.Z,out node.Floor);double best=node.Floor-1;for(int k=0;k<4;k++){long x,z;double floor;Site(checked(cx+sideX[k]),checked(cz+sideZ[k]),out x,out z,out floor);if(floor<best){best=floor;node.Next=k;}}return node;
  }
  private List<Valley> Valleys(long minX,long minZ,long maxX,long maxZ)
  {
   var result=new List<Valley>();for(long cz=CoordinateConverter.FloorDivide(minZ,ValleyCell)-1;cz<=CoordinateConverter.FloorDivide(maxZ,ValleyCell)+1;cz++)for(long cx=CoordinateConverter.FloorDivide(minX,ValleyCell)-1;cx<=CoordinateConverter.FloorDivide(maxX,ValleyCell)+1;cx++){var a=ValleyAt(cx,cz);long tx=a.X,tz=a.Z;double to=a.Floor;if(a.Next>=0)Site(cx+sideX[a.Next],cz+sideZ[a.Next],out tx,out tz,out to);result.Add(new Valley{X=a.X,Z=a.Z,Dx=tx-a.X,Dz=tz-a.Z,From=a.Floor,To=to});}return result;
  }
  // Valley floors replace the height at the axis and fade out towards the slopes.
  private double Drain(long x,long z,double height,double wx,double wz,double core,List<Valley> valleys)
  {
   double keep=1,weight=0,floor=0,mx=Noise(x,z,2300,2105)*900+Noise(x,z,760,2102)*210,mz=Noise(x,z,2300,2106)*900+Noise(x,z,760,2103)*210,wide=430+380*(1-core)+170*Noise(x,z,2600,2104);
   foreach(var v in valleys)
   {
    double px=x-v.X,pz=z-v.Z;if(Math.Abs(px-v.Dx*.5)>Math.Abs(v.Dx)*.5+1500||Math.Abs(pz-v.Dz*.5)>Math.Abs(v.Dz)*.5+1500)continue;
    // Meanders vanish at the nodes, where valleys meet.
    double ex=px-v.Dx,ez=pz-v.Dz,free=Smooth(80,1300,Math.Sqrt(Math.Min(px*px+pz*pz,ex*ex+ez*ez)));px+=mx*free;pz+=mz*free;double square=v.Dx*v.Dx+v.Dz*v.Dz,t=square<=0?0:Math.Max(0,Math.Min(1,(px*v.Dx+pz*v.Dz)/square));px-=v.Dx*t;pz-=v.Dz*t;double d=Math.Sqrt(px*px+pz*pz),side=Smooth(36,wide,d);if(side>=1)continue;double w=(1-side)*(1-side);weight+=w;floor+=w*(v.From+(v.To-v.From)*t);keep*=side;
   }
   return weight<=0?height:floor/weight+(height-floor/weight)*keep;
  }

  private Node Uplift(long x,long z,List<Valley> valleys)
  {
   double wx=Noise(x,z,3300,2001)*620+Noise(x,z,1100,2002)*190,wz=Noise(x,z,3300,2003)*620+Noise(x,z,1100,2004)*190,calm=Origin(x,z);
   double continent=Noise(x,z,9000,2005)+Noise(x,z,3700,2006)*.45;
   // Belts follow the zero line of a very broad field and are therefore long
   // and connected; the orogeny field decides which regions have them at all.
   double belt=Math.Abs(Noise(x,z,6200,2007,wx,wz)),orogeny=Noise(x,z,11000,2008)+(mountainFrequency-1)*.35;
   double active=Smooth(-.30,.22,orogeny)*(1-calm),along=.80+.35*Noise(x,z,2300,2009,wx,wz);
   double core=(1-Smooth(.03,.30,belt))*active,foothill=(1-Smooth(.10,.62,belt))*Smooth(-.42,.10,orogeny)*(1-calm);
   double age=Smooth(-.35,.35,Noise(x,z,8200,2010)+(sharpness-1)*.5);
   double massif=Noise(x,z,1350,2011,wx,wz),spur=Noise(x,z,610,2012,wx*.6,wz*.6),crag=Noise(x,z,270,2013,wx*.3,wz*.3);
   double ridgeA=1-Math.Abs(massif),ridgeB=1-Math.Abs(spur),ridgeC=1-Math.Abs(crag);
   double young=ridgeA*ridgeA*.56+ridgeB*ridgeB*ridgeA*.36+ridgeC*ridgeC*ridgeB*.24-.10,old=.46+.32*massif+.24*spur+.10*crag;
   // Passes: broad saddles cross every range, so ranges stay passable for roads and vehicles.
   double pass=1-Smooth(.03,.17,Math.Abs(Noise(x,z,3000,2080,wx*.5,wz*.5)));
   double mountain=core*along*(old+(young-old)*age)*(1-.64*pass);
   // Tablelands with a dissected edge, only away from the high ranges.
   double table=Smooth(.18,.42,Noise(x,z,7000,2014))*(1-calm)*(1-core),mesa=Smooth(-.05,.12,Noise(x,z,1900,2015,wx,wz)+spur*.12);
   double hilliness=.30+.70*Smooth(-.30,.45,Noise(x,z,4800,2016)),hill=Noise(x,z,hillScale,2017,wx*.3,wz*.3)+.45*Noise(x,z,Math.Max(64,hillScale/2),2018);
   double height=62+continent*13+table*mesa*(16+hilliness*12)+foothill*17+mountain*172*mountainHeight+hill*hills*(3+hilliness*17*(1-calm*.75)+foothill*15)*(.55+.45*roughness)*(1-core*.55);
   // Climate shapes the lowlands: buttes and dunes in arid regions, hollows in cold ones.
   double warm=.40*Noise(x,z,(int)(10500*biomeScale),2030),moist=.42*Noise(x,z,(int)(8800*biomeScale),2032),low=(1-core)*(1-calm),arid=Smooth(.03,.12,warm)*Smooth(.02,.10,-moist)*low,cold=Smooth(.12,.24,-warm)*low;
   if(arid>0){double dune=1-Math.Abs(Noise(x,z,230,2082,wx*.4,wz*.2));height+=arid*(Smooth(.26,.40,Noise(x,z,560,2081,wx*.3,wz*.3))*(20+14*Noise(x,z,1700,2083))+dune*dune*5*(1-foothill));}
   if(cold>0)height-=cold*8*Smooth(.16,.46,Noise(x,z,760,2084));
   double mark=Landmark(x,z,wx,wz);height+=mark*(1-calm)*(1-core*.7);
   height=64+(height-64)*heightVariation;
   height=Drain(x,z,height,wx,wz,core,valleys);
   return new Node{Height=height,Relief=Math.Min(1,core*1.1+Smooth(30,90,mark)*.6),Ruggedness=Math.Max(0,Math.Min(1,.10+arid*.12+Smooth(14,60,mark)*.38+hilliness*.18+foothill*.25+core*(.25+.45*age))),Talus=(.72+.45*age*core)*Cell};
  }

  public enum LandmarkKind{None,Volcano,Crater,Domes,Escarpment,Basin,Canyon}
  public const int LandmarkCell=7168;
  /// <summary>One optional, recognisable landform per 7 km cell. It lies completely inside its cell.</summary>
  public LandmarkKind LandmarkAt(long x,long z,out long centerX,out long centerZ)
  {
   long gx=CoordinateConverter.FloorDivide(x,LandmarkCell),gz=CoordinateConverter.FloorDivide(z,LandmarkCell);ulong h=AdvancedWorldGenerator.Hash(gx,gz,seed,2090);unchecked{centerX=gx*LandmarkCell+2304+(long)((h>>8)%2560);centerZ=gz*LandmarkCell+2304+(long)((h>>24)%2560);}return h%100>=62?LandmarkKind.None:(LandmarkKind)(1+(h>>44)%6);
  }
  private double Landmark(long x,long z,double wx,double wz)
  {
   long cx,cz;var kind=LandmarkAt(x,z,out cx,out cz);if(kind==LandmarkKind.None)return 0;double dx=x-cx+wx*.22+Noise(x,z,820,2095)*230+Noise(x,z,310,2096)*70,dz=z-cz+wz*.22+Noise(x,z,820,2097)*230+Noise(x,z,310,2098)*70,r=Math.Sqrt(dx*dx+dz*dz);if(r>1900)return 0;
   ulong h=AdvancedWorldGenerator.Hash(cx,cz,seed,2091);double size=(h&1023)/1023.0,edge=1-Smooth(1500,1900,r);int g=(int)(h>>12)&15;double u=dx*gradientX[g]+dz*gradientX[(g+12)&15],v=dz*gradientX[g]-dx*gradientX[(g+12)&15];
   if(kind==LandmarkKind.Volcano){double R=760+size*340,top=112+size*38,t=r/R;if(t>=1)return 0;double rim=.17,cone=(1-t)*(1-t)*top;return t<rim?(1-rim)*(1-rim)*top-(1-t*t/(rim*rim))*26:cone;}
   if(kind==LandmarkKind.Crater){double t=r/(760+size*460);return (1-Smooth(0,.34,Math.Abs(t-.72)))*(30+size*14)*(.62+.62*Noise(x,z,1000,2099))-(1-Smooth(.38,.66,t))*13;}
   if(kind==LandmarkKind.Domes){double best=0;for(int i=0;i<6;i++){ulong k=AdvancedWorldGenerator.Hash(i,cx^cz,seed,2092);double ex=dx-((double)(k%1800)-900),ez=dz-((double)((k>>16)%1800)-900),R=150+(k>>32)%150;best=Math.Max(best,(1-Smooth(.30,1,Math.Sqrt(ex*ex+ez*ez)/R))*(38+(k>>42)%46));}return best;}
   if(kind==LandmarkKind.Escarpment){double s=v+90*Noise(x,z,420,2093);return edge*(34+size*16)*Smooth(-70,70,s)*(1-Smooth(250,1700,s))*(1-Smooth(1100,1700,Math.Abs(u)));}
   if(kind==LandmarkKind.Basin)return -(17+size*6)*(1-Smooth(.25,1,r/1750));
   // Canyon: a raised plateau cut by one winding gorge with a level, passable floor.
   double line=Math.Abs(v+Noise(x,z,900,2094)*420),lift=(30+size*14)*(1-Smooth(900,1650,r));return lift*Smooth(70,210,line)-4*(1-Smooth(40,190,line))*edge;
  }

  private static readonly double[] reach={1.4142135623730951,1,1.4142135623730951,1,1,1.4142135623730951,1,1.4142135623730951};
  // 4-way sets: a 16x16 tile neighbourhood fits completely, and players whose
  // positions differ by an exact multiple of the set period do not evict each other.
  private Tile Cached(int set,long tx,long tz){for(int i=set;i<set+Ways;i++){var tile=Volatile.Read(ref slots[i]);if(tile!=null&&tile.X==tx&&tile.Z==tz)return tile;}return null;}
  private void Store(int set,Tile tile){if(Cached(set,tile.X,tile.Z)!=null)return;for(int i=set+Ways-1;i>set;i--)Volatile.Write(ref slots[i],slots[i-1]);Volatile.Write(ref slots[set],tile);}
  // The uplift of a node depends on its position only. Neighbouring tiles overlap
  // in their halos, so nodes are kept in small blocks and computed once per area.
  private const int BlockCells=16,BlockSets=1024;
  private sealed class UpliftBlock{public long X,Z;public readonly double[] Height=new double[BlockCells*BlockCells],Talus=new double[BlockCells*BlockCells];public readonly byte[] Relief=new byte[BlockCells*BlockCells],Ruggedness=new byte[BlockCells*BlockCells];}
  private readonly UpliftBlock[] blocks=new UpliftBlock[BlockSets*Ways];
  private UpliftBlock Block(long bx,long bz)
  {
   int set=((int)(bx&31)|(int)(bz&31)<<5)*Ways;for(int i=set;i<set+Ways;i++){var known=Volatile.Read(ref blocks[i]);if(known!=null&&known.X==bx&&known.Z==bz)return known;}
   const int size=BlockCells*Cell;long x0=checked(bx*size),z0=checked(bz*size);var block=new UpliftBlock{X=bx,Z=bz};var valleys=Valleys(checked(x0-2000),checked(z0-2000),checked(x0+size+2000),checked(z0+size+2000));
   valleys.RemoveAll(v=>Math.Abs(x0+size/2-v.X-v.Dx*.5)>Math.Abs(v.Dx)*.5+1500+size/2||Math.Abs(z0+size/2-v.Z-v.Dz*.5)>Math.Abs(v.Dz)*.5+1500+size/2);
   for(int z=0,i=0;z<BlockCells;z++)for(int x=0;x<BlockCells;x++,i++){var node=Uplift(checked(x0+x*Cell),checked(z0+z*Cell),valleys);block.Height[i]=node.Height;block.Talus[i]=node.Talus;block.Relief[i]=(byte)(node.Relief*255+.5);block.Ruggedness[i]=(byte)(node.Ruggedness*255+.5);}
   // Losing a race only repeats work; every result is identical.
   for(int i=set+Ways-1;i>set;i--)Volatile.Write(ref blocks[i],Volatile.Read(ref blocks[i-1]));Volatile.Write(ref blocks[set],block);return block;
  }
  private Tile Build(long tx,long tz){long x=checked(tx*TileSize),z=checked(tz*TileSize);var tile=Erode(x,z);tile.X=tx;tile.Z=tz;Interlocked.Increment(ref built);return tile;}
  // originX/Z may be any multiple of the cell size; tests use this to prove that
  // overlapping windows are bit identical.
  private Tile Erode(long originX,long originZ)
  {
   int n=TileCells+1+2*Halo,count=n*n;var h=new double[count];var next=new double[count];var flow=new double[count];var flowNext=new double[count];var talus=new double[count];var relief=new byte[count];var rugged=new byte[count];var target=new int[count];
   long cellX=checked(originX/Cell-Halo),cellZ=checked(originZ/Cell-Halo),firstX=CoordinateConverter.FloorDivide(cellX,BlockCells),firstZ=CoordinateConverter.FloorDivide(cellZ,BlockCells);int across=(int)(CoordinateConverter.FloorDivide(cellX+n-1,BlockCells)-firstX)+1,down=(int)(CoordinateConverter.FloorDivide(cellZ+n-1,BlockCells)-firstZ)+1;
   Action<int> fill=row=>{for(int column=0;column<across;column++){var block=Block(firstX+column,firstZ+row);int dx=(int)((firstX+column)*BlockCells-cellX),dz=(int)((firstZ+row)*BlockCells-cellZ);for(int z=Math.Max(0,-dz);z<Math.Min(BlockCells,n-dz);z++)for(int x=Math.Max(0,-dx);x<Math.Min(BlockCells,n-dx);x++){int from=z*BlockCells+x,to=(z+dz)*n+x+dx;h[to]=block.Height[from];talus[to]=block.Talus[from];relief[to]=block.Relief[from];rugged[to]=block.Ruggedness[from];}}};
   int workers=PlanWork.Threads;if(workers==1)for(int row=0;row<down;row++)fill(row);else System.Threading.Tasks.Parallel.For(0,down,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=workers},fill);
   for(int i=0;i<count;i++)flow[i]=1;
   var raw=(double[])h.Clone();var near=new[]{-n-1,-n,-n+1,-1,1,n-1,n,n+1};double carve=.105*incision*erosion,creep=.05*Math.Min(1.4,erosion);
   if(erosion>0)for(int round=0;round<Rounds;round++)
   {
    // Outside of this margin a value can no longer reach the stored nodes.
    int m=1+round*StepsPerRound;
    // 1. Sediment closes single-cell pits, so drainage continues downhill.
    Buffer.BlockCopy(h,(m-1)*n*8,next,(m-1)*n*8,(n-2*m+2)*n*8);for(int z=m;z<n-m;z++)for(int i=z*n+m,e=i+n-2*m;i<e;i++){double low=double.MaxValue;for(int k=0;k<8;k++){double v=h[i+near[k]];if(v<low)low=v;}if(h[i]<=low)next[i]=low+.02;}Swap(ref h,ref next);
    // 2. Steepest descent receiver.
    for(int z=m;z<n-m;z++)for(int i=z*n+m,e=i+n-2*m;i<e;i++){double best=0,own=h[i];int to=-1;for(int k=0;k<8;k++){double drop=(own-h[i+near[k]])/reach[k];if(drop>best){best=drop;to=i+near[k];}}target[i]=to;}
    // 3. Bounded-length drainage accumulation, continued over the rounds.
    for(int step=0;step<FlowSteps;step++){for(int i=(m-1)*n,e=count-i;i<e;i++)flowNext[i]=1;for(int z=m;z<n-m;z++)for(int i=z*n+m,e=i+n-2*m;i<e;i++){int to=target[i];if(to>=0)flowNext[to]+=flow[i];}Swap(ref flow,ref flowNext);}
    // 4. Implicit stream-power incision: a channel never drops below its receiver.
    Buffer.BlockCopy(h,(m-1)*n*8,next,(m-1)*n*8,(n-2*m+2)*n*8);for(int z=m;z<n-m;z++)for(int i=z*n+m,e=i+n-2*m;i<e;i++){int to=target[i];if(to<0)continue;double f=carve*Math.Max(0,Math.Sqrt(flow[i])-.8);next[i]=(h[i]+f*h[to])/(1+f);}Swap(ref h,ref next);
    // 5. Slope failure above the talus angle plus slow soil creep.
    Buffer.BlockCopy(h,(m-1)*n*8,next,(m-1)*n*8,(n-2*m+2)*n*8);for(int z=m;z<n-m;z++)for(int i=z*n+m,e=i+n-2*m;i<e;i++){double own=h[i],sum=0,mean=0;for(int k=0;k<8;k++){double d=h[i+near[k]]-own,limit=.5*(talus[i]+talus[i+near[k]])*reach[k];mean+=d/reach[k];if(d>limit)sum+=d-limit;else if(d<-limit)sum+=d+limit;}next[i]=own+sum*.11*Math.Min(1,erosion)+mean*creep*(.045/(1+.05*flow[i]));}Swap(ref h,ref next);
   }
   var tile=new Tile();for(int z=0,o=0;z<Stored;z++)for(int x=0;x<Stored;x++,o++){int i=(z+Halo-Ring)*n+x+Halo-Ring;tile.Height[o]=(float)Compress(h[i]);
    // sqrt-of-sqrt instead of a logarithm: monotone and libm independent.
    tile.Wetness[o]=(byte)(255*Math.Max(0,Math.Min(1,(Math.Sqrt(Math.Sqrt(flow[i]))-1)/2.4))+.5);tile.Ruggedness[o]=rugged[i];tile.Relief[o]=relief[i];}
   for(int z=0,o=0;z<ClimateStored;z++)for(int x=0;x<ClimateStored;x++,o++){long wx=checked(originX+x*(long)(ClimateStep*Cell)),wz=checked(originZ+z*(long)(ClimateStep*Cell));int i=(z*ClimateStep+Halo)*n+x*ClimateStep+Halo;double calm=Origin(wx,wz);
    double temperature=.52+.40*Noise(wx,wz,(int)(10500*biomeScale),2030)+.13*Noise(wx,wz,(int)(3900*biomeScale),2031),humidity=.52+.42*Noise(wx,wz,(int)(8800*biomeScale),2032)+.16*Noise(wx,wz,(int)(3100*biomeScale),2033);
    // Prevailing west wind: air rises before a range and is dry behind it.
    // Averaging across the wind avoids streaks parallel to it.
    double lee=0,windward=0;for(int side=-24;side<=24;side+=8){int row=i+side*n;double barrier=0;for(int k=8;k<=Upwind;k+=8)barrier+=Math.Max(0,raw[row-k]-raw[row]);lee+=Math.Min(70,barrier/3)/7;windward+=Math.Max(0,Math.Min(40,raw[row+16]-raw[row]))/7;}humidity+=windward*.0030-lee*.0032;
    tile.Temperature[o]=(float)(temperature+(.55-temperature)*calm);tile.Humidity[o]=(float)(humidity+(.60-humidity)*calm);tile.Blight[o]=(float)(Noise(wx,wz,(int)(6400*biomeScale),2034)+.30*Noise(wx,wz,(int)(2300*biomeScale),2035)-calm*2);}
   return tile;
  }
  private static void Swap(ref double[] a,ref double[] b){var t=a;a=b;b=t;}
  // Soft limits instead of a clamp: summits and basins keep their shape.
  private static double Compress(double h){if(h>170)h=170+(h-170)/(1+(h-170)/62);if(h<48)h=48-(48-h)/(1+(48-h)/15);return h;}

  // Apart from Get: the captured coordinates would otherwise be a new object at every call, also when the tile is in memory.
  private Lazy<Tile> Order(long tx,long tz){return new Lazy<Tile>(()=>Build(tx,tz),LazyThreadSafetyMode.ExecutionAndPublication);}
  private Tile Get(long tx,long tz)
  {
   int set=((int)(tx&7)|(int)(tz&7)<<3)*Ways;var tile=Cached(set,tx,tz);if(tile!=null)return tile;
   var key=new ChunkCoordinate(tx,tz);Lazy<Tile> work;lock(gate){tile=Cached(set,tx,tz);if(tile!=null)return tile;if(!building.TryGetValue(key,out work)){work=Order(tx,tz);building.Add(key,work);}}
   try{tile=work.Value;}finally{lock(gate){if(work.IsValueCreated)Store(set,work.Value);Lazy<Tile> current;if(building.TryGetValue(key,out current)&&ReferenceEquals(current,work))building.Remove(key);}}return tile;
  }
  private static double Bilinear(byte[] v,int i,double a,double b){double p=v[i]+(v[i+1]-v[i])*a,q=v[i+Stored]+(v[i+Stored+1]-v[i+Stored])*a;return (p+(q-p)*b)/255;}
  private static double Climate(float[] v,int i,double a,double b){double p=v[i]+(v[i+1]-v[i])*a,q=v[i+ClimateStored]+(v[i+ClimateStored+1]-v[i+ClimateStored])*a;return p+(q-p)*b;}
  private static double Row(float[] v,int i,double a,double b,double c,double d){return v[i-1]*a+v[i]*b+v[i+1]*c+v[i+2]*d;}
  /// <summary>Height of Sample(x,z) without its climate fields.</summary>
  public double HeightAt(long x,long z){return Sample(x,z,false).Height;}
  /// <summary>Sample(x,z) with height, slope, wetness and ruggedness only.</summary>
  internal NaturalPoint Relief(long x,long z){return Sample(x,z,false);}
  public NaturalPoint Sample(long x,long z){return Sample(x,z,true);}
  private NaturalPoint Sample(long x,long z,bool climate)
  {
   long tx=CoordinateConverter.FloorDivide(x,TileSize),tz=CoordinateConverter.FloorDivide(z,TileSize);var tile=Get(tx,tz);int lx=(int)(x-tx*TileSize),lz=(int)(z-tz*TileSize),cx=lx/Cell,cz=lz/Cell;double u=(lx-cx*Cell)/(double)Cell,v=(lz-cz*Cell)/(double)Cell;int i=(cz+Ring)*Stored+cx+Ring;
   // Uniform cubic B-spline: C2, no overshoot, so ridges and channels stay smooth.
   double u2=u*u,u3=u2*u,v2=v*v,v3=v2*v,a0=(1-3*u+3*u2-u3)/6,a1=(4-6*u2+3*u3)/6,a2=(1+3*u+3*u2-3*u3)/6,a3=u3/6,b0=(1-3*v+3*v2-v3)/6,b1=(4-6*v2+3*v3)/6,b2=(1+3*v+3*v2-3*v3)/6,b3=v3/6;
   double r0=Row(tile.Height,i-Stored,a0,a1,a2,a3),r1=Row(tile.Height,i,a0,a1,a2,a3),r2=Row(tile.Height,i+Stored,a0,a1,a2,a3),r3=Row(tile.Height,i+2*Stored,a0,a1,a2,a3);
   double d0=(-1+2*u-u2)/2,d1=(-4*u+3*u2)/2,d2=(1+2*u-3*u2)/2,d3=u2/2;
   var p=new NaturalPoint{Height=r0*b0+r1*b1+r2*b2+r3*b3,SlopeZ=(r0*(-1+2*v-v2)+r1*(-4*v+3*v2)+r2*(1+2*v-3*v2)+r3*v2)/(2*Cell),SlopeX=(Row(tile.Height,i-Stored,d0,d1,d2,d3)*b0+Row(tile.Height,i,d0,d1,d2,d3)*b1+Row(tile.Height,i+Stored,d0,d1,d2,d3)*b2+Row(tile.Height,i+2*Stored,d0,d1,d2,d3)*b3)/Cell};
   p.Wetness=Bilinear(tile.Wetness,i,u,v);p.Ruggedness=Bilinear(tile.Ruggedness,i,u,v);
   // Resistant rock bands: cliffs and ledges on steep, young ranges only.
   // Block-scale relief: smooth soils in valleys, broken rock on steep ground.
   double rough=(.25+3.4*p.Ruggedness*p.Ruggedness+2.2*Math.Min(1,p.Slope))*roughness*(1-.6*p.Wetness);if(p.Ruggedness>.45&&p.Slope>.16){double mix=Smooth(.45,.68,p.Ruggedness)*Smooth(.16,.34,p.Slope)*.62,layer=p.Height/21+Noise(x,z,520,2022)*.8,step=Math.Floor(layer);p.Height+=mix*21*(Smooth(.30,.72,layer-step)-(layer-step));double t=Math.Max(0,Math.Min(1,(layer-step-.30)/.42)),steepness=1+mix*(6*t*(1-t)/.42-1);p.SlopeX*=steepness;p.SlopeZ*=steepness;}
   p.Height=Math.Max(32,Math.Min(224,p.Height+Noise(x,z,74,2020)*rough+Noise(x,z,29,2021)*rough*.38));if(!climate)return p;
   int kx=cx/ClimateStep,kz=cz/ClimateStep;double ca=lx/(double)(Cell*ClimateStep)-kx,cb=lz/(double)(Cell*ClimateStep)-kz;int k=kz*ClimateStored+kx;p.Relief=Bilinear(tile.Relief,i,u,v);
   p.Temperature=Climate(tile.Temperature,k,ca,cb)-(p.Height-68)/270;p.Humidity=Climate(tile.Humidity,k,ca,cb)+.10*p.Wetness;p.Blight=Climate(tile.Blight,k,ca,cb);return p;
  }
  public bool Verify(long originX,long originZ,int shift)
  {
   // Test hook: compare two overlapping, independently eroded windows.
   var a=Erode(originX,originZ);var b=Erode(checked(originX+shift*(long)Cell),checked(originZ+shift*(long)Cell));for(int z=0;z<Stored-shift;z++)for(int x=0;x<Stored-shift;x++){int i=(z+shift)*Stored+x+shift,j=z*Stored+x;if(a.Height[i]!=b.Height[j]||a.Wetness[i]!=b.Wetness[j]||a.Relief[i]!=b.Relief[j])return false;}return true;
  }
  public static LandscapeKind Landscape(NaturalPoint p){double s=p.Slope;return p.Relief>.45?(p.Wetness>.55&&s<.25?LandscapeKind.Valley:LandscapeKind.Mountains):p.Relief>.14?LandscapeKind.Highland:p.Wetness>.62&&s<.12?LandscapeKind.Valley:s>.10||p.Ruggedness>.34?LandscapeKind.Hills:LandscapeKind.Plains;}

  /// <summary>One climate decision for blocks, map, vegetation and LOD. Borders follow terrain and climate, not a random blend.</summary>
  public AdvancedBiome Biome(long x,long z,NaturalPoint p,WorldgenOptions o)
  {
   double jitter=Noise(x,z,410,2040)*.045+Noise(x,z,120,2041)*.020,t=p.Temperature+jitter,h=p.Humidity-jitter*.8,b=p.Blight+jitter*2;
   // Cold air collects in shaded, poleward (+Z) hollows; exposed slopes are warmer.
   t+=Math.Max(-.03,Math.Min(.03,p.SlopeZ*.05));
   double snow=(.345-t)*7,desert=Math.Min((t-.535)*7,(.50-h)*7),burnt=Math.Min((b-.36)*4,(t-.33)*8),waste=(b-.52)*7;
   // Vanilla-like succession: wasteland cores are surrounded by burnt forest.
   if(waste>0&&t>.30)waste+=.45;AdvancedBiome result=AdvancedBiome.Forest;double best=(o.Factor("forestWeight")-1)*.5;
   Pick(snow,o["snowWeight"],100,AdvancedBiome.Snow,ref best,ref result);Pick(desert,o["desertWeight"],100,AdvancedBiome.Desert,ref best,ref result);Pick(burnt,o["burntWeight"],55,AdvancedBiome.Burnt,ref best,ref result);Pick(waste,o["wastelandWeight"],75,AdvancedBiome.Wasteland,ref best,ref result);return result;
  }
  private static void Pick(double score,int weight,int neutral,AdvancedBiome biome,ref double best,ref AdvancedBiome result){if(weight==0)return;score+=(weight-neutral)*.006;if(score>best){best=score;result=biome;}}
 }
}
