using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public sealed class RuralPoiPlan
 {
  public readonly SettlementLot Lot;public readonly long JunctionX,JunctionZ,EntranceX,EntranceZ;public readonly double EntranceY,JunctionY,Grade,Earthwork;public readonly ulong Priority;public readonly string RoadId;
  public bool HasAccess{get{return RoadId!=null;}}public string Id{get{return Lot.Id;}}
  public RuralPoiPlan(SettlementLot lot,long jx,long jz,double jy,long ex,long ez,double grade,double earth,ulong priority,string road,double? entranceY=null){EntranceY=entranceY??lot.GroundY;Lot=lot;JunctionX=jx;JunctionZ=jz;JunctionY=jy;EntranceX=ex;EntranceZ=ez;Grade=grade;Earthwork=earth;Priority=priority;RoadId=road;}
 }
 public sealed class RuralPoiPlanner
 {
  public const string Version="rural-access-v3-native-road-exits";private readonly HydrologyPlanner hydrology;private readonly CoherentTerrainProvider terrain;private readonly IweSettlementPlanner cities;private readonly RegionalRoadPlanner roads;private readonly RegionalWorldSettings settings;private readonly PlanCache<ChunkCoordinate,RuralPoiPlan[]> cache,accepted,tiles;
  public RuralPoiPlanner(CoherentTerrainProvider terrain,IweSettlementPlanner cities,RegionalRoadPlanner roads,RegionalWorldSettings settings,HydrologyPlanner hydrology=null){this.hydrology=hydrology;this.terrain=terrain;this.cities=cities;this.roads=roads;this.settings=settings;cache=new PlanCache<ChunkCoordinate,RuralPoiPlan[]>(256,k=>Build(k.X,k.Z));accepted=new PlanCache<ChunkCoordinate,RuralPoiPlan[]>(128,k=>ResolveNearby(k.X,k.Z));tiles=new PlanCache<ChunkCoordinate,RuralPoiPlan[]>(4096,FindRelevant);if(settings.Traders!=null)Traders=new TraderPlanner(this,terrain,cities,roads,hydrology,settings.Traders);}
  /// <summary>Null without planned traders. Their places are part of Nearby, Touching and Sample.</summary>
  public readonly TraderPlanner Traders;
  public RuralPoiPlan[] Plan(long cx,long cz){return cache.Get(new ChunkCoordinate(cx,cz));}
  private RuralPoiPlan[] Build(long cx,long cz){var result=new List<RuralPoiPlan>();bool regions=RegionalCharacter.Enabled(terrain);int share=regions&&RegionalCharacter.Wild(terrain.Profile.Seed,cx,cz)?35:100;for(int candidate=0;candidate<16;candidate++){
   if(candidate%2==1&&!roads.HasNorthEdge(cx,cz))continue;ulong hash=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,460+candidate);if(hash%100>=(ulong)(settings.WildernessPoiDensity*share/100))continue;var road=roads.Edge(cx,cz,candidate%2==1);if(road.X.Length<2)continue;int at=Math.Max(1,Math.Min(road.X.Length-2,road.X.Length*(candidate/2+1)/9));long jx=road.X[at],jz=road.Z[at];double jy=road.Y[at];double dx=road.X[at+1]-road.X[at-1],dz=road.Z[at+1]-road.Z[at-1];bool acrossX=Math.Abs(dz)>Math.Abs(dx);int side=((hash>>16)&1)==0?-1:1;
   for(int attempt=0;attempt<6;attempt++){int distance=128+attempt*32;long x=checked(jx+(acrossX?side*distance:0)),z=checked(jz+(acrossX?0:side*distance));double mean=0,low=255,high=0;bool valid=true;
    for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){long px=x+ix*48,pz=z+iz*48;double h=terrain.Height(px,pz);mean+=h;low=Math.Min(low,h);high=Math.Max(high,h);if(cities.Sample(px,pz).Weight>0||roads.Sample(px,pz).Weight>0)valid=false;}mean/=9;if(!valid||high-low>10||mean<32||mean>170)continue;
    if(hydrology!=null&&hydrology.Intersects(Math.Min(jx,x-64),Math.Min(jz,z-64),Math.Max(jx,x+64),Math.Max(jz,z+64)))continue;
    var lot=new SettlementLot("rural-v1:"+cx+":"+cz+":"+candidate,x,z,(int)Math.Round(mean),96,96,acrossX?(side>0?1:3):(side>0?0:2),SettlementZone.Outskirts);lot.FarmFrequency=terrain.Profile.Options==null?100:terrain.Profile.Options["farmFrequency"];lot.Rural=true;lot.Kind=SettlementKind.Hamlet;lot.Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z);lot.PreferredCategory=new[]{"Farmhouse","Barn","Cabin","Industrial","Commercial"}[candidate%5];var farmOptions=terrain.Profile.Options;if(farmOptions!=null){int frequency=farmOptions["farmFrequency"];if(candidate%5<2&&(hash>>32)%100>=(ulong)Math.Min(100,frequency))continue;if(candidate%5>=2&&frequency>100&&(hash>>32)%100<(ulong)(frequency-100))lot.PreferredCategory=((hash>>44)&1)==0?"Farmhouse":"Barn";}var prefab=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);if(prefab==null)continue;
    RuralPoiPlan connected;if(TryConnect(lot,prefab,road,jx,jz,jy,hash,out connected)){result.Add(connected);break;}

   }
  }
   if(terrain.Natural!=null){if(regions)LandmarkPlaces(cx,cz,result);NaturalWilderness(cx,cz,result,share);return result.ToArray();}
   var options=terrain.Profile.Options;if(options!=null)for(int candidate=0;candidate<64;candidate++){
    ulong hash=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1800+candidate);if(hash%100>=(ulong)options["wildernessDensity"])continue;long x=checked(cx*4096+128+(long)((hash>>8)%3840)),z=checked(cz*4096+128+(long)((hash>>24)%3840));double center=terrain.Height(x,z);
    var candidateLot=new SettlementLot("wilderness-v2:"+cx+":"+cz+":"+candidate,x,z,(int)Math.Round(center),96,96,(int)((hash>>48)&3),SettlementZone.Outskirts);candidateLot.FarmFrequency=options["farmFrequency"];candidateLot.Rural=true;candidateLot.Kind=SettlementKind.Hamlet;candidateLot.Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z);candidateLot.PreferredCategory=(hash>>52)%3==0?"Cabin":"Wilderness";var prefab=VanillaPrefabCatalog.Choose(candidateLot,terrain.Profile.Seed);if(prefab==null)continue;
    int halfX=Math.Max(8,prefab.Width/2+4),halfZ=Math.Max(8,prefab.Depth/2+4);if(hydrology!=null&&hydrology.Intersects(x-halfX,z-halfZ,x+halfX,z+halfZ))continue;if(CrossesRoad(x,z,halfX,halfZ))continue;double mean=0,low=255,high=0;bool valid=true;
    for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){long px=x+ix*halfX,pz=z+iz*halfZ;double h=terrain.Height(px,pz);mean+=h;low=Math.Min(low,h);high=Math.Max(high,h);if(cities.Sample(px,pz).Reserved||roads.Sample(px,pz).Weight>0)valid=false;}mean/=9;if(!valid||high-low>8||mean<34||mean>190)continue;
    var lot=new SettlementLot(candidateLot.Id,x,z,(int)Math.Round(mean),prefab.Width+8,prefab.Depth+8,candidateLot.Rotation,SettlementZone.Outskirts);lot.FarmFrequency=candidateLot.FarmFrequency;lot.Rural=true;lot.Kind=SettlementKind.Hamlet;lot.Biome=candidateLot.Biome;lot.PreferredCategory=candidateLot.PreferredCategory;lot.Selection=prefab;lot.SelectionReady=true;lot.SelectionSeed=terrain.Profile.Seed;
    if(PrefabAccess.AllowsIsolated(prefab))result.Add(new RuralPoiPlan(lot,x,z,mean,x,z,0,high-low,hash,null));
    else {RuralPoiPlan connected=null;double best=double.MaxValue;foreach(var road in new[]{roads.Edge(cx,cz,false),roads.HasNorthEdge(cx,cz)?roads.Edge(cx,cz,true):null}){if(road==null)continue;var approaches=Enumerable.Range(0,road.X.Length).Select(i=>new{Index=i,Distance=Math.Pow(CoordinateConverter.Difference(road.X[i],x),2)+Math.Pow(CoordinateConverter.Difference(road.Z[i],z),2)}).Where(v=>v.Distance<=1024*1024).OrderBy(v=>v.Distance).Take(8);foreach(var approach in approaches){int i=approach.Index;if(approach.Distance>=best)continue;RuralPoiPlan proposal;if(TryConnect(lot,prefab,road,road.X[i],road.Z[i],road.Y[i],hash,out proposal)){connected=proposal;best=approach.Distance;}}}if(connected!=null)result.Add(connected);}

   }
   return result.ToArray();}
  // A place worth the way at a landmark: the best view that has level ground for a building. The rules for ground, water and access are the usual ones.
  private void LandmarkPlaces(long cx,long cz,List<RuralPoiPlan> result)
  {
   var near=new List<RegionalRoadPlan>();foreach(var road in new[]{roads.Edge(cx,cz,false),roads.HasNorthEdge(cx,cz)?roads.Edge(cx,cz,true):null,roads.Edge(cx-1,cz,false),roads.HasNorthEdge(cx,cz-1)?roads.Edge(cx,cz-1,true):null})if(road!=null&&road.X.Length>1)near.Add(road);
   foreach(var mark in RegionalCharacter.Landmarks(terrain,cx*4096,cz*4096,cx*4096+4095,cz*4096+4095))
   {
    ulong hash=AdvancedWorldGenerator.Hash(mark.X,mark.Z,terrain.Profile.Seed,2102);var spots=new List<KeyValuePair<double,RoutePlace>>();
    for(int ring=0;ring<4;ring++)for(int i=0;i<12;i++){double angle=(i+ring*.5)*Math.PI/6,distance=260+ring*250;long x=mark.X+(long)Math.Round(Math.Cos(angle)*distance),z=mark.Z+(long)Math.Round(Math.Sin(angle)*distance);if(CoordinateConverter.FloorDivide(x-64,4096)!=cx||CoordinateConverter.FloorDivide(x+64,4096)!=cx||CoordinateConverter.FloorDivide(z-64,4096)!=cz||CoordinateConverter.FloorDivide(z+64,4096)!=cz)continue;spots.Add(new KeyValuePair<double,RoutePlace>(-terrain.Height(x,z)+(double)i/1000+ring/100.0,new RoutePlace{X=x,Z=z}));}
    spots.Sort((a,b)=>a.Key.CompareTo(b.Key));bool done=false;foreach(var spot in spots){for(int turn=0;turn<4&&!done;turn++){long x=spot.Value.X,z=spot.Value.Z;
     var draft=new SettlementLot(mark.Id,x,z,(int)Math.Round(terrain.Height(x,z)),96,96,(int)((hash+(ulong)turn)&3),SettlementZone.Outskirts){FarmFrequency=0,Rural=true,Kind=SettlementKind.Hamlet,Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z),PreferredCategory=turn<2?"Wilderness":"Cabin"};var prefab=VanillaPrefabCatalog.Choose(draft,terrain.Profile.Seed);if(prefab==null)continue;
     int halfX=Math.Max(8,prefab.Width/2+4),halfZ=Math.Max(8,prefab.Depth/2+4);if(hydrology!=null&&hydrology.Intersects(x-halfX,z-halfZ,x+halfX,z+halfZ)||CrossesRoad(x,z,halfX,halfZ))break;double mean=0,low=255,high=0;bool valid=true;
     for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){long px=x+ix*halfX,pz=z+iz*halfZ;double h=terrain.Height(px,pz);mean+=h/9;low=Math.Min(low,h);high=Math.Max(high,h);if(cities.Sample(px,pz).Weight>0||roads.Sample(px,pz).Weight>0)valid=false;}if(!valid||high-low>8||mean<34||mean>200)continue;
     var lot=new SettlementLot(mark.Id,x,z,(int)Math.Round(mean),prefab.Width+8,prefab.Depth+8,draft.Rotation,SettlementZone.Outskirts){FarmFrequency=0,Rural=true,Kind=SettlementKind.Hamlet,Biome=draft.Biome,PreferredCategory=draft.PreferredCategory,Selection=prefab,SelectionReady=true,SelectionSeed=terrain.Profile.Seed};
     RuralPoiPlan connected=null;foreach(var road in near){int best=-1;double shortest=1024.0*1024;for(int i=0;i<road.X.Length;i+=4){double dx=road.X[i]-x,dz=road.Z[i]-z,d=dx*dx+dz*dz;if(d<shortest){shortest=d;best=i;}}for(int offset=0;best>=0&&offset<=48&&connected==null;offset+=8)foreach(int sign in new[]{1,-1}){int i=best+sign*offset;if(i>=0&&i<road.X.Length&&TryConnect(lot,prefab,road,road.X[i],road.Z[i],road.Y[i],hash>>24,out connected))break;}if(connected!=null)break;}
     // Without a possible track only buildings that the game itself places far from roads are left.
     if(connected==null&&PrefabAccess.AllowsIsolated(prefab))connected=new RuralPoiPlan(lot,x,z,mean,x,z,0,high-low,hash>>24,null);if(connected==null)continue;result.Add(connected);done=true;}if(done)break;}
   }
  }
  private struct RoutePlace{public long X,Z;}
  // natural-v1: the same prefab, ground and access rules as above, but buildings
  // face the nearest road and remote candidates move within reach of it.
  private void NaturalWilderness(long cx,long cz,List<RuralPoiPlan> result,int share)
  {
   var options=terrain.Profile.Options;var near=new List<RegionalRoadPlan>();foreach(var road in new[]{roads.Edge(cx,cz,false),roads.HasNorthEdge(cx,cz)?roads.Edge(cx,cz,true):null,roads.Edge(cx-1,cz,false),roads.HasNorthEdge(cx,cz-1)?roads.Edge(cx,cz-1,true):null})if(road!=null&&road.X.Length>1)near.Add(road);
   for(int candidate=0;candidate<64;candidate++)
   {
    ulong hash=AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,1800+candidate);if(hash%100>=(ulong)(options["wildernessDensity"]*share/100))continue;long x=checked(cx*4096+128+(long)((hash>>8)%3840)),z=checked(cz*4096+128+(long)((hash>>24)%3840));
    RegionalRoadPlan owner=null;int at=0;double nearest=double.PositiveInfinity;foreach(var road in near)for(int i=0;i<road.X.Length;i+=4){double dx=road.X[i]-x,dz=road.Z[i]-z,d=dx*dx+dz*dz;if(d<nearest){nearest=d;owner=road;at=i;}}nearest=Math.Sqrt(nearest);
    // Most places belong to the road network, every fourth stays truly remote.
    if(owner!=null&&nearest>640&&(hash>>58)%4!=0){double target=130+(hash>>40)%420;x=checked(owner.X[at]+(long)Math.Round((x-owner.X[at])*target/nearest));z=checked(owner.Z[at]+(long)Math.Round((z-owner.Z[at])*target/nearest));if(CoordinateConverter.FloorDivide(x,4096)!=cx||CoordinateConverter.FloorDivide(z,4096)!=cz)continue;}
    for(int turn=0;turn<4;turn++)
    {
     var draft=new SettlementLot("wilderness-v3:"+cx+":"+cz+":"+candidate,x,z,(int)Math.Round(terrain.Height(x,z)),96,96,(int)(((hash>>48)+(ulong)turn)&3),SettlementZone.Outskirts);draft.FarmFrequency=options["farmFrequency"];draft.Rural=true;draft.Kind=SettlementKind.Hamlet;draft.Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z);draft.PreferredCategory=(hash>>52)%3==0?"Cabin":"Wilderness";var prefab=VanillaPrefabCatalog.Choose(draft,terrain.Profile.Seed);if(prefab==null)continue;
     int halfX=Math.Max(8,prefab.Width/2+4),halfZ=Math.Max(8,prefab.Depth/2+4);if(hydrology!=null&&hydrology.Intersects(x-halfX,z-halfZ,x+halfX,z+halfZ))break;if(CrossesRoad(x,z,halfX,halfZ))break;double mean=0,low=255,high=0;bool valid=true;
     for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){long px=x+ix*halfX,pz=z+iz*halfZ;double h=terrain.Height(px,pz);mean+=h;low=Math.Min(low,h);high=Math.Max(high,h);if(cities.Sample(px,pz).Reserved||roads.Sample(px,pz).Weight>0)valid=false;}mean/=9;if(!valid||high-low>8||mean<34||mean>190)continue;
     var lot=new SettlementLot(draft.Id,x,z,(int)Math.Round(mean),prefab.Width+8,prefab.Depth+8,draft.Rotation,SettlementZone.Outskirts);lot.FarmFrequency=draft.FarmFrequency;lot.Rural=true;lot.Kind=SettlementKind.Hamlet;lot.Biome=draft.Biome;lot.PreferredCategory=draft.PreferredCategory;lot.Selection=prefab;lot.SelectionReady=true;lot.SelectionSeed=terrain.Profile.Seed;
     if(PrefabAccess.AllowsIsolated(prefab)){result.Add(new RuralPoiPlan(lot,x,z,mean,x,z,0,high-low,hash,null));break;}
     RuralPoiPlan connected=null;if(owner!=null)for(int offset=0;offset<=48&&connected==null;offset+=8)foreach(int sign in new[]{1,-1}){int i=at+sign*offset;if(i<0||i>=owner.X.Length)continue;if(TryConnect(lot,prefab,owner,owner.X[i],owner.Z[i],owner.Y[i],hash,out connected))break;}
     if(connected!=null){result.Add(connected);break;}
    }
   }
  }
  // Access classification is independent of wilderness land use. A missing or
  // unsuitable RoadExit never silently becomes permission for isolated placement.
  internal bool TryConnect(SettlementLot lot,VanillaPrefabDescriptor prefab,RegionalRoadPlan road,long jx,long jz,double jy,ulong priority,out RuralPoiPlan result)
  {
   result=null;foreach(var entrance in PrefabAccess.Entrances(prefab)){
    long ex=checked(lot.X-prefab.Width/2+entrance.X),ez=checked(lot.Z-prefab.Depth/2+entrance.Z);double dx=CoordinateConverter.Difference(jx,ex),dz=CoordinateConverter.Difference(jz,ez),length=Math.Sqrt(dx*dx+dz*dz);if(length<8||length>1024||(dx*entrance.NormalX+dz*entrance.NormalZ)/length<.5)continue;
    double ey=lot.GroundY+entrance.HeightOffset,grade=Math.Abs(ey-jy)/length,earth=0;if(grade>.10)continue;bool valid=true;int steps=(int)Math.Ceiling(length/4);
    for(int step=0;step<=steps;step++){double t=step/(double)steps;long px=checked(jx+(long)Math.Round(-dx*t)),pz=checked(jz+(long)Math.Round(-dz*t));var h=terrain.Height(px,pz);var water=hydrology==null?new HydrologySample():hydrology.Sample(px,pz);if(water.Wet||cities.Sample(px,pz).Reserved){valid=false;break;}double ground=h+water.Weight*(water.BedHeight-h),deck=jy+(ey-jy)*t;earth=Math.Max(earth,Math.Abs(ground-deck));if(deck-ground>4||ground-deck>12){valid=false;break;}}
    if(valid){result=new RuralPoiPlan(lot,jx,jz,jy,ex,ez,grade,earth,priority,road.Id,ey);return true;}
   }return false;
  }
  private bool Conflicts(RuralPoiPlan a,RuralPoiPlan b){int spacing=terrain.Profile.Options==null?256:terrain.Profile.Options["minimumPoiSpacing"];if(Math.Abs((decimal)a.Lot.X-b.Lot.X)<spacing&&Math.Abs((decimal)a.Lot.Z-b.Lot.Z)<spacing)return true;return NearBranch(a,b.Lot.X,b.Lot.Z)||NearBranch(b,a.Lot.X,a.Lot.Z);}
  private static bool NearBranch(RuralPoiPlan p,long x,long z){if(!p.HasAccess)return false;double dx=p.EntranceX-p.JunctionX,dz=p.EntranceZ-p.JunctionZ,px=CoordinateConverter.Difference(x,p.JunctionX),pz=CoordinateConverter.Difference(z,p.JunctionZ),t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz)));return Math.Abs(px-t*dx)<80&&Math.Abs(pz-t*dz)<80;}
  public string QueryStatus{get{return "regionalPoiQueries cached="+accepted.Count+" hits="+accepted.Hits+" misses="+accepted.Misses;}}
  // Nearby depends on the regional cell, not on individual block coordinates.
  // Cache the resolved immutable plan; never repeat cross-region thinning per surface tile.
  public RuralPoiPlan[] Nearby(long x,long z){return accepted.Counted(new ChunkCoordinate(CoordinateConverter.FloorDivide(x,4096),CoordinateConverter.FloorDivide(z,4096)));}
  /// <summary>True if sampling in this 4096 cell needs no further planning.</summary>
  public bool Planned(long cx,long cz){return accepted.Ready(new ChunkCoordinate(cx,cz));}
  private static bool Precedes(RuralPoiPlan b,RuralPoiPlan a){return b.Priority<a.Priority||b.Priority==a.Priority&&string.CompareOrdinal(b.Id,a.Id)<0;}
  private RuralPoiPlan[] ResolveNearby(long cx,long cz)
  {
   int workers=PlanWork.Threads;if(terrain.Profile.Options!=null&&workers>1){roads.Prepare(cx-3,cz-3,cx+2,cz+2);System.Threading.Tasks.Parallel.For(0,25,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=workers},i=>Plan(cx-2+i%5,cz-2+i/5));}
   var all=new List<RuralPoiPlan>();var selected=new HashSet<string>();for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++){var plans=Plan(cx+dx,cz+dz);all.AddRange(plans);if(Math.Abs(dx)<=1&&Math.Abs(dz)<=1)foreach(var p in plans)selected.Add(p.Id);}
   var result=all.Where(a=>selected.Contains(a.Id)&&!all.Any(b=>Precedes(b,a)&&Conflicts(a,b)));if(Traders!=null)result=result.Where(a=>!Traders.Displaces(a)).Concat(Traders.Within((cx-1)*4096,(cz-1)*4096,(cx+2)*4096-1,(cz+2)*4096-1).Select(s=>s.Place));return result.ToArray();
  }
  // Places of a cell lie within 288 blocks of its own roads or, with an access
  // track of at most 1024 blocks, in the cell itself. Both include the lot margin.
  private static bool Reaches(long cx,long cz,long minX,long minZ,long maxX,long maxZ)
  {
   decimal x=(decimal)cx*4096,z=(decimal)cz*4096;const int back=1200;if(maxX<x-back||maxZ<z-back)return false;return minX<=x+8192+back&&minZ<=z+4096+back||minX<=x+4096+back&&minZ<=z+8192+back;
  }
  /// <summary>
  /// Nearby(center), limited to places whose lot or track touches the area. The same
  /// thinning rule is applied, but only cells that can influence the result are planned.
  /// </summary>
  public RuralPoiPlan[] Touching(long centerX,long centerZ,long minX,long minZ,long maxX,long maxZ)
  {
   long cx=CoordinateConverter.FloorDivide(centerX,4096),cz=CoordinateConverter.FloorDivide(centerZ,4096);if(terrain.Profile.Options==null||accepted.Ready(new ChunkCoordinate(cx,cz)))return Nearby(centerX,centerZ).Where(p=>Touches(p,minX,minZ,maxX,maxZ)).ToArray();
   // The cells do not depend on each other; a cold place plans them side by side.
   int workers=PlanWork.Threads;if(workers>1){var cold=new List<ChunkCoordinate>();for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){var key=new ChunkCoordinate(cx+dx,cz+dz);if(Reaches(key.X,key.Z,minX,minZ,maxX,maxZ)&&!cache.Ready(key))cold.Add(key);}if(cold.Count>1)System.Threading.Tasks.Parallel.ForEach(cold,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=workers},key=>Plan(key.X,key.Z));}
   int spacing=Math.Max(80,terrain.Profile.Options["minimumPoiSpacing"]);var result=new List<RuralPoiPlan>();
   for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){if(!Reaches(cx+dx,cz+dz,minX,minZ,maxX,maxZ))continue;foreach(var p in Plan(cx+dx,cz+dz)){if(!Touches(p,minX,minZ,maxX,maxZ))continue;
    long x0=Math.Min(p.Lot.X-64,p.JunctionX-16)-spacing,x1=Math.Max(p.Lot.X+64,p.JunctionX+16)+spacing,z0=Math.Min(p.Lot.Z-64,p.JunctionZ-16)-spacing,z1=Math.Max(p.Lot.Z+64,p.JunctionZ+16)+spacing;bool free=true;
    for(int ez=-2;ez<=2&&free;ez++)for(int ex=-2;ex<=2&&free;ex++)if(Reaches(cx+ex,cz+ez,x0,z0,x1,z1))foreach(var other in Plan(cx+ex,cz+ez))if(Precedes(other,p)&&Conflicts(p,other)){free=false;break;}
    if(free&&(Traders==null||!Traders.Displaces(p)))result.Add(p);}}
   if(Traders!=null)foreach(var s in Traders.Within(Math.Max(minX-1200,(cx-1)*4096),Math.Max(minZ-1200,(cz-1)*4096),Math.Min(maxX+1200,(cx+2)*4096-1),Math.Min(maxZ+1200,(cz+2)*4096-1),p=>Touches(p,minX,minZ,maxX,maxZ)))result.Add(s.Place);
   return result.ToArray();
  }
  private static bool Touches(RuralPoiPlan p,long minX,long minZ,long maxX,long maxZ){int m=p.Lot.Selection!=null&&p.Lot.Selection.Index>=0?Math.Max(64,Math.Max(p.Lot.Width,p.Lot.Depth)/2+8):64;return Math.Max(p.Lot.X+m,p.JunctionX+16)>=minX&&Math.Min(p.Lot.X-m,p.JunctionX-16)<=maxX&&Math.Max(p.Lot.Z+m,p.JunctionZ+16)>=minZ&&Math.Min(p.Lot.Z-m,p.JunctionZ-16)<=maxZ;}
  private static bool Slab(double position,double delta,double half,ref double low,ref double high){if(Math.Abs(delta)<.000001)return Math.Abs(position)<=half;double a=(-half-position)/delta,b=(half-position)/delta;if(a>b){double swap=a;a=b;b=swap;}low=Math.Max(low,a);high=Math.Min(high,b);return low<=high;}
  internal bool CrossesRoad(long x,long z,int halfX,int halfZ){foreach(var road in roads.Touching(x-halfX-9,z-halfZ-9,x+halfX+9,z+halfZ+9))for(int i=1;i<road.X.Length;i++){double ax=CoordinateConverter.Difference(road.X[i-1],x),az=CoordinateConverter.Difference(road.Z[i-1],z),dx=road.X[i]-road.X[i-1],dz=road.Z[i]-road.Z[i-1],low=0,high=1;if(Slab(ax,dx,halfX+8,ref low,ref high)&&Slab(az,dz,halfZ+8,ref low,ref high))return true;}return false;}
  private static double Smooth(double v){v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v);}
  private RuralPoiPlan[] Relevant(long x,long z){return tiles.Get(new ChunkCoordinate(CoordinateConverter.FloorDivide(x,256),CoordinateConverter.FloorDivide(z,256)));}
  private RuralPoiPlan[] FindRelevant(ChunkCoordinate key){long minX=key.X*256,minZ=key.Z*256;return Touching(minX+128,minZ+128,minX,minZ,minX+255,minZ+255);}
  public SettlementSample Sample(long x,long z){var sample=new SettlementSample();foreach(var p in Relevant(x,z)){var lot=p.Lot;double distance=Math.Max(Math.Abs(CoordinateConverter.Difference(x,lot.X)),Math.Abs(CoordinateConverter.Difference(z,lot.Z)));double radius=terrain.Profile.Options==null?64:Math.Max(lot.Width,lot.Depth)/2.0+8;double weight=Smooth((radius-distance)/16);if(weight>sample.Weight)sample=new SettlementSample{Weight=weight,Height=lot.GroundY,Reserved=true,Lot=lot.Contains(x,z)?lot:null};
   if(!p.HasAccess)continue;double dx=p.EntranceX-p.JunctionX,dz=p.EntranceZ-p.JunctionZ,px=CoordinateConverter.Difference(x,p.JunctionX),pz=CoordinateConverter.Difference(z,p.JunctionZ),t=(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz);if(t<0||t>1)continue;double d=Math.Sqrt((px-t*dx)*(px-t*dx)+(pz-t*dz)*(pz-t*dz));double w=Smooth((14-d)/11);if(w>0&&w>=sample.Weight)sample=new SettlementSample{Lot=sample.Lot,Weight=w,Height=p.JunctionY+(p.EntranceY-p.JunctionY)*t,Reserved=true,Road=d<=3,DirtRoad=true,RoadWidth=6};
  }return sample;}
 }
}
