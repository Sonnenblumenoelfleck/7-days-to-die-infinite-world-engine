using System;using InfiniteWorld.Core;
using System.Collections.Generic;
using System.Collections.ObjectModel;
namespace InfiniteWorld.Generation
{
 public sealed class BridgeCrossing
 {
  public readonly string Id,RoadId,RiverId;public readonly long X,Z;public readonly double DeckHeight,WaterHeight,Span,RampLength,DirectionX,DirectionZ;public readonly bool RequiresReroute;
  internal BridgeCrossing(string id,string road,string river,long x,long z,double deck,double water,double span,double ramp,double dx,double dz,bool reroute){Id=id;RoadId=road;RiverId=river;X=x;Z=z;DeckHeight=deck;WaterHeight=water;Span=span;RampLength=ramp;DirectionX=dx;DirectionZ=dz;RequiresReroute=reroute;}
 }
 // Pure crossing/reservation stage. No native blocks are emitted until a bridge
 // deck and its full approach profile can be committed together with the road.
 public static class BridgePlanner
 {
  public const string Version="river-crossing-reservations-v1";
  public static ReadOnlyCollection<BridgeCrossing> Crossings(RegionalRoadPlan road,IEnumerable<CatchmentPlan> catchments)
  {
   if(road==null||catchments==null)throw new ArgumentNullException();var result=new List<BridgeCrossing>();var seen=new HashSet<string>();
   foreach(var catchment in catchments){if(catchment.IsDry)continue;foreach(var river in catchment.Reaches)for(int i=1;i<road.X.Length;i++){
    double dx=CoordinateConverter.Difference(road.X[i],road.X[i-1]),dz=CoordinateConverter.Difference(road.Z[i],road.Z[i-1]),rx=river.X1-river.X0,rz=river.Z1-river.Z0;
    double denominator=dx*rz-dz*rx;if(Math.Abs(denominator)<1e-9)continue;
    double px=CoordinateConverter.Difference(river.X0,road.X[i-1]),pz=CoordinateConverter.Difference(river.Z0,road.Z[i-1]);double t=(px*rz-pz*rx)/denominator,u=(px*dz-pz*dx)/denominator;
    if(t<0||t>1||u<0||u>1)continue;
    long x=checked(road.X[i-1]+(long)Math.Round(dx*t)),z=checked(road.Z[i-1]+(long)Math.Round(dz*t));
    string id=Version+":"+road.Id+":"+river.Id+":"+x+":"+z;if(!seen.Add(id))continue;
    double length=Math.Sqrt(dx*dx+dz*dz),riverLength=Math.Sqrt(rx*rx+rz*rz),angle=Math.Abs(denominator)/(length*riverLength);
    double span=2*(river.Width+3)/Math.Max(.000001,angle),water=river.Water0+u*(river.Water1-river.Water0),original=road.Y[i-1]+t*(road.Y[i]-road.Y[i-1]);double deck=Math.Max(original,Math.Ceiling(water+4));double ramp=Math.Max(16,(deck-original)/.08);
    result.Add(new BridgeCrossing(id,road.Id,river.Id,x,z,deck,water,span,ramp,dx/length,dz/length,span>128||ramp>256));
   }
   }
   result.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));
   var merged=new List<BridgeCrossing>();foreach(var crossing in result){int owner=-1;for(int i=0;i<merged.Count;i++){var other=merged[i];double dx=CoordinateConverter.Difference(crossing.X,other.X),dz=CoordinateConverter.Difference(crossing.Z,other.Z);if(crossing.RoadId==other.RoadId&&dx*dx+dz*dz<=16&&Math.Abs(crossing.DirectionX*other.DirectionX+crossing.DirectionZ*other.DirectionZ)>.99){owner=i;break;}}
    if(owner<0){merged.Add(crossing);continue;}var a=merged[owner];double shift=Math.Abs(CoordinateConverter.Difference(crossing.X,a.X)*a.DirectionX+CoordinateConverter.Difference(crossing.Z,a.Z)*a.DirectionZ);double span=Math.Max(a.Span,crossing.Span+2*shift);
    merged[owner]=new BridgeCrossing(a.Id,a.RoadId,a.RiverId+"+"+crossing.RiverId,a.X,a.Z,Math.Max(a.DeckHeight,crossing.DeckHeight),Math.Max(a.WaterHeight,crossing.WaterHeight),span,Math.Max(a.RampLength,crossing.RampLength),a.DirectionX,a.DirectionZ,a.RequiresReroute||crossing.RequiresReroute||span>128);
   }return merged.AsReadOnly();
  }
 }
}
