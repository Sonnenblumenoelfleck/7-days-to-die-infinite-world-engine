using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum TraderRejection{None,NotWanted,OutOfReach,NoRoad,NoPrefab,Ground,Water,Occupied,Access,Neighbour}
 /// <summary>Outcome for one cell, also when there is no trader, so that maps and tests can show why.</summary>
 public sealed class TraderSite
 {
  public readonly RuralPoiPlan Place;public readonly TraderPrefab Prefab;public readonly TraderRejection Rejection;public readonly int Attempts,Stage;public readonly double TownDistance;public readonly string Town;
  internal TraderSite(RuralPoiPlan place,TraderPrefab prefab,TraderRejection rejection,int attempts,int stage,double townDistance,string town){Place=place;Prefab=prefab;Rejection=rejection;Attempts=attempts;Stage=stage;TownDistance=townDistance;Town=town;}
 }
 /// <summary>
 /// At most one trader per 4096 cell, completely inside it, beside a main road and preferably at the edge of a town. A cell depends on
 /// terrain, water, towns and roads only, never on the order of requests or on places outside towns, which give way to a trader.
 /// </summary>
 public sealed class TraderPlanner
 {
  /// <summary>Largest coordinate a trader may cover: the range in which IWE worlds are playable.</summary>
  public const int Reach=524000;
  public const int Cell=4096,Spacing=1200,StarterCells=2;private const int MaximumAttempts=96;
  private readonly RuralPoiPlanner places;private readonly CoherentTerrainProvider terrain;private readonly IweSettlementPlanner towns;private readonly RegionalRoadPlanner roads;private readonly HydrologyPlanner water;public readonly TraderSettings Settings;
  private readonly PlanCache<ChunkCoordinate,TraderSite> raw,sites;private readonly Lazy<TraderSite> starter;
  internal TraderPlanner(RuralPoiPlanner places,CoherentTerrainProvider terrain,IweSettlementPlanner towns,RegionalRoadPlanner roads,HydrologyPlanner water,TraderSettings settings)
  {
   if(terrain.Profile.Options==null)throw new ArgumentException("Traders need a world with stored generator options");this.places=places;this.terrain=terrain;this.towns=towns;this.roads=roads;this.water=water;Settings=settings;
   raw=new PlanCache<ChunkCoordinate,TraderSite>(1024,k=>Search(k.X,k.Z,Wanted(k.X,k.Z),1));sites=new PlanCache<ChunkCoordinate,TraderSite>(1024,Resolve);starter=new Lazy<TraderSite>(FindStarter);
  }
  public string QueryStatus{get{return "traderCells cached="+sites.Count+" hits="+sites.Hits+" misses="+sites.Misses;}}
  private bool Wanted(long cx,long cz){return AdvancedWorldGenerator.Hash(cx,cz,terrain.Profile.Seed,2701)%100<(ulong)Settings.Share;}
  private static bool Playable(long cx,long cz){return cx>=-Reach/Cell-1&&cx<=Reach/Cell&&cz>=-Reach/Cell-1&&cz<=Reach/Cell;}
  /// <summary>Trader nearest to the origin, where players start. Null only if no place around the origin fits even with the widest rules.</summary>
  public TraderSite Starter{get{return Settings.Starter?starter.Value:null;}}
  private TraderSite FindStarter()
  {
   // Ordinary rules first, then wider ones. The stage is kept, so a compromise stays visible.
   for(int stage=1;stage<=3;stage++)
   {
    TraderSite best=null;decimal nearest=decimal.MaxValue;
    for(int ring=0;ring<=StarterCells&&best==null;ring++)for(long cz=-ring-1;cz<=ring;cz++)for(long cx=-ring-1;cx<=ring;cx++)
    {
     if(ring>0&&cx>=-ring&&cx<ring&&cz>=-ring&&cz<ring)continue;var site=Search(cx,cz,true,stage);if(site.Place==null)continue;
     decimal distance=(decimal)site.Place.Lot.X*site.Place.Lot.X+(decimal)site.Place.Lot.Z*site.Place.Lot.Z;if(distance<nearest){nearest=distance;best=site;}
    }
    if(best!=null)return best;
   }
   return null;
  }
  private static ChunkCoordinate CellOf(RuralPoiPlan p){return new ChunkCoordinate(CoordinateConverter.FloorDivide(p.Lot.X,Cell),CoordinateConverter.FloorDivide(p.Lot.Z,Cell));}
  // The starter replaces whatever its cell would have had.
  private TraderSite Candidate(long cx,long cz){if(Settings.Starter&&Math.Abs(cx)<=StarterCells+2&&Math.Abs(cz)<=StarterCells+2){var s=Starter;if(s!=null&&CellOf(s.Place).Equals(new ChunkCoordinate(cx,cz)))return s;}return raw.Get(new ChunkCoordinate(cx,cz));}
  private bool IsStarter(TraderSite s){return Settings.Starter&&starter.IsValueCreated&&ReferenceEquals(starter.Value,s);}
  private bool StarterCell(long cx,long cz){if(!Settings.Starter||Math.Abs(cx)>StarterCells+2||Math.Abs(cz)>StarterCells+2)return false;var s=Starter;return s!=null&&CellOf(s.Place).Equals(new ChunkCoordinate(cx,cz));}
  private static ulong PriorityOf(long cx,long cz,long seed){return AdvancedWorldGenerator.Hash(cx,cz,seed,2704);}
  // Blocks between a position and the nearest block of a cell along one axis.
  private static long Gap(long cell,long position){long first=cell*Cell;return Math.Max(0,Math.Max(first-position,position-(first+Cell-1)));}
  // Searching a neighbour plans its towns and roads. It is left out if its trader could not matter wherever it stood: too far away or of lower rank.
  private TraderSite Resolve(ChunkCoordinate key)
  {
   var own=Candidate(key.X,key.Z);if(own.Place==null||IsStarter(own))return own;
   for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
   {
    if(dx==0&&dz==0||Gap(key.X+dx,own.Place.Lot.X)>=Spacing||Gap(key.Z+dz,own.Place.Lot.Z)>=Spacing)continue;if(PriorityOf(key.X+dx,key.Z+dz,terrain.Profile.Seed)>own.Place.Priority&&!StarterCell(key.X+dx,key.Z+dz))continue;var other=Candidate(key.X+dx,key.Z+dz);if(other.Place==null||Math.Abs(other.Place.Lot.X-own.Place.Lot.X)>=Spacing||Math.Abs(other.Place.Lot.Z-own.Place.Lot.Z)>=Spacing)continue;
    if(IsStarter(other)||other.Place.Priority<own.Place.Priority||other.Place.Priority==own.Place.Priority&&string.CompareOrdinal(other.Place.Id,own.Place.Id)<0)return new TraderSite(null,null,TraderRejection.Neighbour,own.Attempts,own.Stage,own.TownDistance,own.Town);
   }
   return own;
  }
  private readonly HashSet<string> known=new HashSet<string>();
  /// <summary>Number of different traders this process has planned so far.</summary>
  public int Known{get{lock(known)return known.Count;}}
  public TraderSite Site(long cx,long cz){var s=sites.Get(new ChunkCoordinate(cx,cz));if(s.Place!=null)lock(known)if(known.Count<65536)known.Add(s.Place.Id);return s;}
  public bool Planned(long cx,long cz){return sites.Ready(new ChunkCoordinate(cx,cz));}
  /// <summary>Traders whose cell touches the area.</summary>
  public IEnumerable<TraderSite> Within(long minX,long minZ,long maxX,long maxZ)
  {
   for(long cz=CoordinateConverter.FloorDivide(minZ,Cell);cz<=CoordinateConverter.FloorDivide(maxZ,Cell);cz++)for(long cx=CoordinateConverter.FloorDivide(minX,Cell);cx<=CoordinateConverter.FloorDivide(maxX,Cell);cx++){var s=Site(cx,cz);if(s.Place!=null)yield return s;}
  }
  /// <summary>Traders of these cells that meet a condition. Whether a neighbour displaces a trader is asked only for those that do.</summary>
  internal IEnumerable<TraderSite> Within(long minX,long minZ,long maxX,long maxZ,Func<RuralPoiPlan,bool> matters)
  {
   for(long cz=CoordinateConverter.FloorDivide(minZ,Cell);cz<=CoordinateConverter.FloorDivide(maxZ,Cell);cz++)for(long cx=CoordinateConverter.FloorDivide(minX,Cell);cx<=CoordinateConverter.FloorDivide(maxX,Cell);cx++){var c=Candidate(cx,cz);if(c.Place==null||!matters(c.Place))continue;var s=Site(cx,cz);if(s.Place!=null)yield return s;}
  }
  /// <summary>A place outside towns must leave the trader, its surroundings and its access track free.</summary>
  internal bool Displaces(RuralPoiPlan p)
  {
   const int margin=112;
   foreach(var s in Within(Math.Min(p.Lot.X,p.JunctionX)-margin-160,Math.Min(p.Lot.Z,p.JunctionZ)-margin-160,Math.Max(p.Lot.X,p.JunctionX)+margin+160,Math.Max(p.Lot.Z,p.JunctionZ)+margin+160,o=>InTheWay(p,o)))return true;return false;
  }
  private static bool InTheWay(RuralPoiPlan p,RuralPoiPlan o)
  {
    if(Math.Abs(p.Lot.X-o.Lot.X)<(p.Lot.Width+o.Lot.Width)/2+32&&Math.Abs(p.Lot.Z-o.Lot.Z)<(p.Lot.Depth+o.Lot.Depth)/2+32)return true;
    return Crosses(o,p.Lot)||p.HasAccess&&(Crosses(p,o.Lot)||TracksMeet(o,p));
  }
  private static bool Crosses(RuralPoiPlan track,SettlementLot lot){for(int i=0;i<=32;i++){double x=track.JunctionX+(track.EntranceX-track.JunctionX)*(i/32.0),z=track.JunctionZ+(track.EntranceZ-track.JunctionZ)*(i/32.0);if(Math.Abs(x-lot.X)<lot.Width/2+12&&Math.Abs(z-lot.Z)<lot.Depth/2+12)return true;}return false;}
  private static bool TracksMeet(RuralPoiPlan a,RuralPoiPlan b){return Side(a.JunctionX,a.JunctionZ,a.EntranceX,a.EntranceZ,b.JunctionX,b.JunctionZ)*Side(a.JunctionX,a.JunctionZ,a.EntranceX,a.EntranceZ,b.EntranceX,b.EntranceZ)<0&&Side(b.JunctionX,b.JunctionZ,b.EntranceX,b.EntranceZ,a.JunctionX,a.JunctionZ)*Side(b.JunctionX,b.JunctionZ,b.EntranceX,b.EntranceZ,a.EntranceX,a.EntranceZ)<0;}
  private static int Side(long ax,long az,long bx,long bz,long px,long pz){return Math.Sign((double)(bx-ax)*(pz-az)-(double)(bz-az)*(px-ax));}
  private struct Spot{public RegionalRoadPlan Road;public int At,Side;public double Score,Town;public string TownId;public ulong Tie;}
  private TraderSite Search(long cx,long cz,bool wanted,int stage)
  {
   if(!wanted)return new TraderSite(null,null,TraderRejection.NotWanted,0,stage,0,null);if(!Playable(cx,cz))return new TraderSite(null,null,TraderRejection.OutOfReach,0,stage,0,null);
   var near=new List<SettlementPlan>();for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){var town=towns.Plan(cx+dx,cz+dz);if(town.Accepted)near.Add(town);}
   var list=new List<RegionalRoadPlan>{roads.Edge(cx,cz,false),roads.Edge(cx-1,cz,false)};if(roads.HasNorthEdge(cx,cz))list.Add(roads.Edge(cx,cz,true));if(roads.HasNorthEdge(cx,cz-1))list.Add(roads.Edge(cx,cz-1,true));
   long minX=cx*Cell,minZ=cz*Cell;var spots=new List<Spot>();long seed=terrain.Profile.Seed;
   foreach(var road in list)
   {
    double walked=0,next=0;for(int i=1;i+1<road.X.Length;i++)
    {
     walked+=Math.Sqrt(Square(road.X[i]-road.X[i-1])+Square(road.Z[i]-road.Z[i-1]));if(walked<next)continue;long x=road.X[i],z=road.Z[i];if(x<minX||z<minZ||x>=minX+Cell||z>=minZ+Cell)continue;if(road.BridgeDeck!=null&&(road.BridgeDeck[i]||road.BridgeDeck[i-1]||road.BridgeDeck[i+1]))continue;next=walked+64;
     // Distance to the edge of the nearest town. Just outside it is best; the open road is the last choice.
     double town=1e6;string id=null;foreach(var t in near){double edge=Math.Max(Math.Abs(x-t.X),Math.Abs(z-t.Z))-t.HalfSize;if(edge<town){town=edge;id=t.Id;}}if(town<0)continue;
     ulong tie=AdvancedWorldGenerator.Hash(x,z,seed,2702);double score=town<60?60-town:town<=420?0:Math.Min(1500,town-420);score+=(tie%64);
     for(int side=-1;side<=1;side+=2)spots.Add(new Spot{Road=road,At=i,Side=side,Score=score,Town=town,TownId=id,Tie=tie*2+(ulong)(side+1)/2});
    }
   }
   if(spots.Count==0)return new TraderSite(null,null,TraderRejection.NoRoad,0,stage,0,null);var last=TraderRejection.Ground;int attempts=0;
   foreach(var spot in spots.OrderBy(s=>s.Score).ThenBy(s=>s.Tie).ThenBy(s=>s.Road.Id,StringComparer.Ordinal).ThenBy(s=>s.At).Take(stage>=3?spots.Count:MaximumAttempts))
   {
    attempts++;TraderPrefab prefab;var place=Try(cx,cz,spot,stage,out prefab,out last);if(place!=null)return new TraderSite(place,prefab,TraderRejection.None,attempts,stage,spot.Town,spot.TownId);
   }
   return new TraderSite(null,null,last,attempts,stage,0,null);
  }
  private static double Square(double v){return v*v;}
  // Neighbouring cells get different traders as long as there are several that suit the biome.
  private TraderPrefab Pick(long cx,long cz,AdvancedBiome biome)
  {
   var fit=Settings.Prefabs.Where(p=>p.Allows(biome)).ToArray();if(fit.Length==0)return null;var bound=fit.Where(p=>!string.IsNullOrWhiteSpace(p.Biomes)).ToArray();if(bound.Length>0)fit=bound;
   long shift=(long)(AdvancedWorldGenerator.Hash(0,0,terrain.Profile.Seed,2703)%1024);return fit[(int)CoordinateConverter.PositiveRemainder(cx+2*cz+shift,fit.Length)];
  }
  private RuralPoiPlan Try(long cx,long cz,Spot spot,int stage,out TraderPrefab prefab,out TraderRejection why)
  {
   var road=spot.Road;int i=spot.At;long jx=road.X[i],jz=road.Z[i];double dx=road.X[i+1]-road.X[i-1],dz=road.Z[i+1]-road.Z[i-1];bool alongX=Math.Abs(dx)>=Math.Abs(dz);prefab=Pick(cx,cz,AdvancedWorldGenerator.SampleBiome(terrain,jx,jz));why=TraderRejection.NoPrefab;if(prefab==null)return null;
   int facing=alongX?(spot.Side>0?0:2):(spot.Side>0?1:3);
   for(int turn=0;turn<4;turn++)
   {
    // Front to the road first. A road marker at another side of the building turns it.
    var d=prefab.Rotations[(facing-prefab.North-2+turn)&3];int half=(alongX?d.Depth:d.Width)/2;
    for(int gap=24;gap<=(stage==1?72:120);gap+=24)
    {
     long x=jx+(alongX?0:spot.Side*(half+gap)),z=jz+(alongX?spot.Side*(half+gap):0);int padX=d.Width/2+8,padZ=d.Depth/2+8;
     if(x-padX<cx*Cell||z-padZ<cz*Cell||x+padX>=(cx+1)*Cell||z+padZ>=(cz+1)*Cell||x-padX<-Reach||z-padZ<-Reach||x+padX>Reach||z+padZ>Reach){why=TraderRejection.OutOfReach;continue;}
     if(!prefab.Allows(AdvancedWorldGenerator.SampleBiome(terrain,x,z))){why=TraderRejection.NoPrefab;continue;}
     double mean=0,low=255,high=0;bool free=true;for(int gz=-2;gz<=2;gz++)for(int gx=-2;gx<=2;gx++){long px=x+gx*padX/2,pz=z+gz*padZ/2;double h=terrain.Height(px,pz);mean+=h;low=Math.Min(low,h);high=Math.Max(high,h);if(towns.Sample(px,pz).Reserved||roads.Sample(px,pz).Weight>0)free=false;}mean/=25;
     if(!free||places.CrossesRoad(x,z,padX,padZ)){why=TraderRejection.Occupied;continue;}int ground=(int)Math.Round(mean);
     if(high-low>(stage==1?7:stage==2?11:16)||mean<34||mean>190||ground+d.YOffset+1<3||ground+d.YOffset+1+d.Height>254){why=TraderRejection.Ground;continue;}
     if(water!=null&&water.Intersects(x-padX-8,z-padZ-8,x+padX+8,z+padZ+8)){why=TraderRejection.Water;continue;}
     var lot=new SettlementLot("trader-v1:"+cx+":"+cz,x,z,ground,d.Width+8,d.Depth+8,facing,SettlementZone.Outskirts){Rural=true,Kind=SettlementKind.Hamlet,Biome=AdvancedWorldGenerator.SampleBiome(terrain,x,z),PreferredCategory="Trader",Selection=d,SelectionReady=true,SelectionSeed=terrain.Profile.Seed};
     RuralPoiPlan place;for(int along=0;along<=6;along++)foreach(int sign in new[]{1,-1})
     {
      int k=i+sign*along;if(k<0||k>=road.X.Length||along==0&&sign<0||road.BridgeDeck!=null&&road.BridgeDeck[k])continue;
      if(places.TryConnect(lot,d,road,road.X[k],road.Z[k],road.Y[k],PriorityOf(cx,cz,terrain.Profile.Seed),out place)&&!Blocked(place,d))return place;
     }
     why=TraderRejection.Access;
    }
   }
   return null;
  }
  // The track ends at the entrance and never runs through the building.
  private static bool Blocked(RuralPoiPlan p,VanillaPrefabDescriptor d){long x0=p.Lot.X-d.Width/2,z0=p.Lot.Z-d.Depth/2;for(int i=0;i<=30;i++){double x=p.JunctionX+(p.EntranceX-p.JunctionX)*(i/32.0),z=p.JunctionZ+(p.EntranceZ-p.JunctionZ)*(i/32.0);if(x>=x0+1&&z>=z0+1&&x<x0+d.Width-1&&z<z0+d.Depth-1)return true;}return false;}
 }
}
