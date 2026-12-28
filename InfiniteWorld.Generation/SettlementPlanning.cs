using System;
using System.Collections.Generic;
using InfiniteWorld.Core;

namespace InfiniteWorld.Generation
{
 public enum SettlementKind { Hamlet, Village, SmallTown, MediumTown, LargeCity }
 public enum SettlementZone { Residential, Commercial, Industrial, Outskirts, LowDensityResidential, MediumDensityResidential, Downtown, MixedUse, Civic }
 public sealed class SettlementLot
 {
  public bool Occupied;internal bool Fill;internal bool SelectionReady;internal long SelectionSeed;internal VanillaPrefabDescriptor Selection;internal System.Collections.Generic.HashSet<string> UsedNames;public SettlementKind Kind=SettlementKind.SmallTown;public AdvancedBiome Biome=AdvancedBiome.Forest;public bool Rural;public int FarmFrequency=100;public string PreferredCategory;public readonly string Id;public readonly long X,Z;public readonly int GroundY;
  public readonly int Width,Depth,Rotation;public readonly SettlementZone Zone;
  public SettlementLot(string id,long x,long z,int ground,int width,int depth,int rotation,SettlementZone zone,bool occupied=true)
  {Occupied=occupied;Id=id;X=x;Z=z;GroundY=ground;Width=width;Depth=depth;Rotation=rotation;Zone=zone;}
  /// <summary>Building fixed by the planner itself, as for traders; otherwise null until one has been chosen.</summary>
  public VanillaPrefabDescriptor Building{get{return Selection;}}
  public bool Contains(long x,long z,int margin=0){return (decimal)x>=X-Width/2-margin&&(decimal)x<X+(Width+1)/2+margin&&(decimal)z>=Z-Depth/2-margin&&(decimal)z<Z+(Depth+1)/2+margin;}
 }
 public sealed class SettlementPlan
 {
  public readonly long CellX,CellZ,X,Z;public readonly SettlementKind Kind;
  public readonly int HalfSize,Orientation,Spacing;public readonly double ReferenceHeight,SlopeX,SlopeZ;
  public readonly double[] ExitHeights;public readonly bool[] ExitValid;public readonly SettlementLot[] Lots;public readonly CityStreet[] Streets;public readonly CityLayout Layout;public readonly bool Accepted;public readonly string Rejection;
  public string Id{get{return "settlement-v1:"+CellX+":"+CellZ;}}
  /// <summary>General in all worlds without region character.</summary>
  public SettlementCharacter Character{get;internal set;}
  internal SettlementPlan(long cx,long cz,long x,long z,SettlementKind kind,int half,int orientation,int spacing,double h,double sx,double sz,SettlementLot[] lots,bool accepted,string rejection,double[] exitHeights,bool[] exitValid,CityLayout layout=null)
  {Layout=layout;Streets=layout==null?Grid(x,z,kind,half,orientation,spacing,accepted):layout.Streets;ExitHeights=exitHeights;ExitValid=exitValid;CellX=cx;CellZ=cz;X=x;Z=z;Kind=kind;HalfSize=half;Orientation=orientation;Spacing=spacing;ReferenceHeight=h;SlopeX=sx;SlopeZ=sz;Lots=lots;Accepted=accepted;Rejection=rejection;}
  // The uniform street grid of the release settlements, as Sample paints it.
  private static CityStreet[] Grid(long x,long z,SettlementKind kind,int half,int orientation,int spacing,bool accepted)
  {
   if(!accepted)return new CityStreet[0];var result=new List<CityStreet>();bool alongX=orientation==0;result.Add(alongX?new CityStreet(x-half,z,x+half,z,10,false,true):new CityStreet(x,z-half,x,z+half,10,false,true));bool dirt=kind==SettlementKind.Hamlet;
   if(kind<SettlementKind.SmallTown){result.Add(new CityStreet(x,z-half,x,z+half,4,dirt,false));return result.ToArray();}
   for(int o=-half/spacing*spacing;o<=half;o+=spacing){if(alongX||o!=0)result.Add(new CityStreet(x+o,z-half,x+o,z+half,6,dirt,false));if(!alongX||o!=0)result.Add(new CityStreet(x-half,z+o,x+half,z+o,6,dirt,false));}return result.ToArray();
  }
  public double Plane(long x,long z){return ReferenceHeight+CoordinateConverter.Difference(x,X)*SlopeX+CoordinateConverter.Difference(z,Z)*SlopeZ;}
 }
 public struct SettlementSample
 {
  public double Weight,Height;public bool Reserved,Road,DirtRoad;public int RoadWidth;
  public SettlementPlan Settlement;public SettlementLot Lot;
 }
 /// <summary>Pure lazy regional plans; at most 128 resident cells, no native chunk work.</summary>
 public sealed class IweSettlementPlanner
 {
  public const string Version="settlements-zoned-v3";public const int CellSize=4096,BlendWidth=128;
  private readonly HydrologyPlanner hydrology;private readonly RegionalWorldSettings settings;public readonly int DensityPercent;private readonly CoherentTerrainProvider terrain;
  private readonly PlanCache<ChunkCoordinate,SettlementPlan> cache;
  public int CachedPlans{get{return cache.Count;}}
  public IweSettlementPlanner(CoherentTerrainProvider terrain,int densityPercent=65,RegionalWorldSettings settings=null,HydrologyPlanner hydrology=null){this.hydrology=hydrology;if(densityPercent<0||densityPercent>100)throw new ArgumentOutOfRangeException("densityPercent");this.settings=settings??RegionalWorldSettings.Default;DensityPercent=densityPercent;this.terrain=terrain??throw new ArgumentNullException("terrain");cache=new PlanCache<ChunkCoordinate,SettlementPlan>(128,k=>Build(k.X,k.Z));}
  private ulong Hash(long x,long z){return AdvancedWorldGenerator.Hash(x,z,terrain.Profile.Seed,440);}
  public SettlementPlan Plan(long cx,long cz){return cache.Get(new ChunkCoordinate(cx,cz));}
  private SettlementPlan Build(long cx,long cz)
  {
   ulong hash=Hash(cx,cz);long x=checked(cx*CellSize+1024+(long)(hash%2048)),z=checked(cz*CellSize+1024+(long)((hash>>16)%2048));
   var character=SettlementCharacter.General;var kind=settings.Kind(hash>>32);bool regions=RegionalCharacter.Enabled(terrain);if(regions)character=RegionalCharacter.Of(terrain,hydrology,cx,cz,hash,(ax,az)=>settings.Kind(Hash(ax,az)>>32),out kind);int spacing=kind==SettlementKind.LargeCity?176:kind==SettlementKind.MediumTown?128:80+(int)((hash>>44)%3)*16;int half=((int)kind+1)*spacing,orientation=(int)((hash>>40)&1)*90;
   int margin=Math.Max(1024,(int)Math.Ceiling(half*1.415)+BlendWidth+256);int span=CellSize-2*margin;x=checked(cx*CellSize+margin+(long)(hash%(ulong)span));z=checked(cz*CellSize+margin+(long)((hash>>16)%(ulong)span));
   double mean=0,sx=0,sz=0,residual=double.MaxValue,grade=0,best=double.MaxValue;long selectedX=x,selectedZ=z;
   // natural-v1 looks further for open, dry ground; release worlds keep their nine sites.
   bool natural=terrain.Natural!=null;var offsets=natural?new[]{-1024,-768,-512,-256,0,256,512,768,1024}:new[]{-256,0,256};long minimumX=checked(cx*CellSize+margin-256),minimumZ=checked(cz*CellSize+margin-256),maximumX=checked(cx*CellSize+CellSize-margin+256),maximumZ=checked(cz*CellSize+CellSize-margin+256);int around=(int)Math.Ceiling(half*1.415)+BlendWidth;
   foreach(int offsetZ in offsets)foreach(int offsetX in offsets){
    long px=checked(x+offsetX),pz=checked(z+offsetZ);if(natural&&(px<minimumX||pz<minimumZ||px>maximumX||pz>maximumZ))continue;double mh=0,ax=0,az=0,low=255,high=0;var heights=new double[25];int k=0;
    for(int iz=-2;iz<=2;iz++)for(int ix=-2;ix<=2;ix++){double h=terrain.Height(checked(px+ix*half/2),checked(pz+iz*half/2));heights[k++]=h;mh+=h;low=Math.Min(low,h);high=Math.Max(high,h);ax+=ix*h;az+=iz*h;}
    mh/=25;ax/=25*half/1.0;az/=25*half/1.0;double g=Math.Sqrt(ax*ax+az*az);ax=Math.Max(-.025,Math.Min(.025,ax));az=Math.Max(-.025,Math.Min(.025,az));double error=0;k=0;for(int iz=-2;iz<=2;iz++)for(int ix=-2;ix<=2;ix++)error=Math.Max(error,Math.Abs(heights[k++]-(mh+ix*half/2*ax+iz*half/2*az)));
    double cost=error+g*50+(high-low)*.1;if(natural){cost+=Math.Sqrt((double)offsetX*offsetX+(double)offsetZ*offsetZ)*.003;if(cost<best&&hydrology!=null&&hydrology.Intersects(checked(px-around),checked(pz-around),checked(px+around),checked(pz+around)))cost+=1000;
     // A river town lies at its river, but outside of it.
     else if(character==SettlementCharacter.Riverside&&cost<best+8&&hydrology.Intersects(checked(px-around-224),checked(pz-around-224),checked(px+around+224),checked(pz+around+224)))cost-=8;}if(cost<best){best=cost;selectedX=px;selectedZ=pz;if(character==SettlementCharacter.Mountain||character==SettlementCharacter.Riverside)orientation=Math.Abs(ax)>Math.Abs(az)?90:0;mean=mh;sx=ax;sz=az;residual=error;grade=g;}
   }
   x=selectedX;z=selectedZ;bool accepted=hash%100<(ulong)(character==SettlementCharacter.Outpost?DensityPercent*45/100:DensityPercent)&&residual<=20&&grade<=.10&&mean>35&&mean<170;
   if(accepted&&hydrology!=null){int reservation=(int)Math.Ceiling(half*1.415)+BlendWidth;accepted=!hydrology.Intersects(checked(x-reservation),checked(z-reservation),checked(x+reservation),checked(z+reservation));}
   string id="settlement-v1:"+cx+":"+cz;var lots=new List<SettlementLot>();CityLayout layout=null;
   if(accepted&&natural)
   {
    layout=new CityLayout(id,x,z,kind,half,orientation,AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,444),settings.UrbanPoiDensity,(px,pz)=>mean+(px-x)*sx+(pz-z)*sz,regions?character:(SettlementCharacter?)null);var used=new HashSet<string>();
    foreach(var lot in layout.Lots){lot.FarmFrequency=terrain.Profile.Options["farmFrequency"]*(character==SettlementCharacter.Farming?3:1);lot.Kind=kind;lot.Biome=AdvancedWorldGenerator.SampleBiome(terrain,lot.X,lot.Z);lot.UsedNames=used;var chosen=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);if(chosen==null)lot.Occupied=false;else if(lot.Occupied)used.Add(chosen.Name);lot.UsedNames=null;lots.Add(lot);}
   }
   else if(accepted){var used=new HashSet<string>();int count=half/spacing;for(int iz=-count;iz<count;iz++)for(int ix=-count;ix<count;ix++){
    long lx=checked(x+ix*spacing+spacing/2),lz=checked(z+iz*spacing+spacing/2);double elevation=mean+(lx-x)*sx+(lz-z)*sz;
    double radial=Math.Sqrt(ix*ix+iz*iz)/Math.Max(1,count);ulong zoneHash=AdvancedWorldGenerator.Hash(ix/2+cx*16,iz/2+cz*16,terrain.Profile.Seed,443);
    SettlementZone zone;
    if(kind<=SettlementKind.SmallTown){int pick=(int)(zoneHash%100);zone=pick<45?SettlementZone.MixedUse:pick<65?SettlementZone.Residential:pick<77?SettlementZone.Commercial:pick<86?SettlementZone.Outskirts:pick<94?SettlementZone.Industrial:SettlementZone.Civic;}
    else {bool axis=orientation==0?Math.Abs(iz)<=1:Math.Abs(ix)<=1;zone=radial<.4?SettlementZone.Downtown:radial>1?SettlementZone.Outskirts:ix>=count-2&&zoneHash%3!=0?SettlementZone.Industrial:axis?SettlementZone.Commercial:zoneHash%9==0?SettlementZone.Civic:radial<.8?SettlementZone.MediumDensityResidential:SettlementZone.LowDensityResidential;}
    var lot=new SettlementLot(id+":lot:"+ix+":"+iz,lx,lz,(int)Math.Round(elevation,MidpointRounding.AwayFromZero),spacing-16,spacing-16,orientation==90?(ix<0?3:1):(iz<0?2:0),zone,AdvancedWorldGenerator.Hash(lx,lz,terrain.Profile.Seed,447)%100<(ulong)(settings.UrbanPoiDensity*(kind>=SettlementKind.MediumTown&&radial>1?.8:1)));
    lot.FarmFrequency=terrain.Profile.Options==null?100:terrain.Profile.Options["farmFrequency"];lot.Kind=kind;lot.Biome=AdvancedWorldGenerator.SampleBiome(terrain,lx,lz);lot.UsedNames=used;var chosen=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);if(chosen==null)lot.Occupied=false;else if(lot.Occupied)used.Add(chosen.Name);lot.UsedNames=null;lots.Add(lot);
   }}
   var exits=new double[2];var validExits=new bool[2];for(int exit=0;exit<2;exit++){int side=exit==0?-1:1;long ex=checked(x+(orientation==0?side*(half+256):0)),ez=checked(z+(orientation==90?side*(half+256):0));exits[exit]=terrain.Height(ex,ez);double start=mean+side*half*(orientation==0?sx:sz);bool valid=Math.Abs(exits[exit]-start)<=25.6;
    for(int d=0;d<=256&&valid;d+=16){long gx=checked(x+(orientation==0?side*(half+d):0)),gz=checked(z+(orientation==90?side*(half+d):0));double deck=start+(exits[exit]-start)*d/256;if(Math.Abs(terrain.Height(gx,gz)-deck)>12)valid=false;}validExits[exit]=valid;}
   return new SettlementPlan(cx,cz,x,z,kind,half,orientation,spacing,mean,sx,sz,lots.ToArray(),accepted,accepted?null:hash%100>=(ulong)DensityPercent?"density thinning":"terrain grade/earthworks",exits,validExits,layout){Character=character};
  }
  public SettlementPlan[] Nearby(long x,long z){long cx=CoordinateConverter.FloorDivide(x,CellSize),cz=CoordinateConverter.FloorDivide(z,CellSize);return new[]{Plan(cx,cz)};}
  private static double Smooth(double v){v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v);}
  // Ground outside of the built-up area keeps its natural shape.
  private static SettlementSample SampleLayout(SettlementPlan p,long x,long z)
  {
   double weight=Smooth(1-(p.Layout.Distance(x,z)-8)/(BlendWidth-24));if(weight<=0)return new SettlementSample{Settlement=p};var result=new SettlementSample{Weight=weight,Height=p.Plane(x,z),Settlement=p};CityStreet street;bool road;SettlementLot lot;if(!p.Layout.Find(x,z,out street,out road,out lot))return result;
   if(road){result.Road=result.Reserved=true;result.DirtRoad=street.Dirt;result.RoadWidth=street.Width;}
   if(lot!=null){result.Lot=lot;result.Reserved=true;double edge=Math.Min(lot.Width/2-Math.Abs(CoordinateConverter.Difference(x,lot.X)),lot.Depth/2-Math.Abs(CoordinateConverter.Difference(z,lot.Z)));result.Height+=Smooth(edge/8)*(lot.GroundY-result.Height);}
   return result;
  }
  public SettlementSample Sample(long x,long z)
  {
   var p=Plan(CoordinateConverter.FloorDivide(x,CellSize),CoordinateConverter.FloorDivide(z,CellSize));if(!p.Accepted)return default(SettlementSample);
   if(p.Layout!=null)return SampleLayout(p,x,z);
   double dx=CoordinateConverter.Difference(x,p.X),dz=CoordinateConverter.Difference(z,p.Z),distance=Math.Max(Math.Abs(dx),Math.Abs(dz));
   double radius=Math.Sqrt(dx*dx+dz*dz);double weight=Smooth((p.HalfSize*1.415+BlendWidth-radius)/BlendWidth);
   var result=new SettlementSample{Weight=weight,Height=p.Plane(x,z),Settlement=p};
   if(distance<=p.HalfSize){double rx=Math.Abs(dx-Math.Round(dx/p.Spacing)*p.Spacing),rz=Math.Abs(dz-Math.Round(dz/p.Spacing)*p.Spacing);bool main=p.Orientation==0?Math.Abs(dz)<=5:Math.Abs(dx)<=5;result.Road=main||(p.Kind>=SettlementKind.SmallTown?Math.Min(rx,rz)<=3:Math.Abs(dx)<=2);result.DirtRoad=p.Kind==SettlementKind.Hamlet&&!main;result.RoadWidth=main?(p.Kind>=SettlementKind.MediumTown?12:8):(p.Kind<=SettlementKind.Village?4:6);result.Reserved=result.Road;
    // Find one lot arithmetically; avoid scanning the whole settlement per sample.
    int n=p.HalfSize/p.Spacing,ix=(int)Math.Floor(dx/p.Spacing)+n,iz=(int)Math.Floor(dz/p.Spacing)+n;
    if(ix>=0&&iz>=0&&ix<n*2&&iz<n*2){var lot=p.Lots[iz*n*2+ix];if(lot.Contains(x,z)){result.Lot=lot;result.Reserved=true;double edge=Math.Min(lot.Width/2-Math.Abs(CoordinateConverter.Difference(x,lot.X)),lot.Depth/2-Math.Abs(CoordinateConverter.Difference(z,lot.Z)));double flat=Smooth(edge/8);result.Height+=flat*(lot.GroundY-result.Height);}}
   }
   // Regional backbone owns city entrances and their continuous deck.
   return result;
  }
 }
}
