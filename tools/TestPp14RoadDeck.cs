using System;using System.Collections.Generic;using System.Diagnostics;using InfiniteWorld.Generation;
class TestPp14RoadDeck
{
 static void Main(){var p=new CoherentProfile(414141,-512,-512,512,512,options:new WorldgenOptions("riverDensity:100"));var s=new AdvancedWorldGenerator(new CoherentTerrainProvider(p),true,65,p.Options.Regional());int checks=0;var timer=Stopwatch.StartNew();
  var city=s.Settlements.Plan(-2,1);Console.WriteLine("START_NODE accepted="+city.Accepted+" x="+city.X+" z="+city.Z+" half="+city.HalfSize+" h="+s.Terrain.Sample(city.X,city.Z).Height);var road=s.RegionalRoads.Edge(-2,1,false);Console.WriteLine("ROUTE vertices="+road.X.Length+" expanded="+road.ExpandedNodes+" ms="+road.PlanningMilliseconds+" reason="+road.Rejection);double deck=-1;int wet=0;
  for(int i=0;i<road.X.Length;i++){var water=s.Hydrology.Sample(road.X[i],road.Z[i]);if(water.Weight>0){wet++;Console.WriteLine("DECK_VERTEX x="+road.X[i]+" z="+road.Z[i]+" y="+road.Y[i]);if(road.Y[i]<water.WaterHeight+3.4)throw new Exception("clearance");if(deck<0)deck=road.Y[i];else if(Math.Abs(deck-road.Y[i])>.001)throw new Exception("deck not flat");checks++;}}
  if(road.X.Length<2)throw new Exception("terrain route missing: "+road.Rejection);if(road.MaximumFill>4.001||road.MaximumCut>12.001)throw new Exception("earthwork budget");checks++;var north=s.RegionalRoads.Edge(-2,1,true);if(Math.Abs(north.Y[0]-road.Y[0])>.001)throw new Exception("node height disagreement");checks++;
  // Independently verify the road against natural terrain, not only its reported summary.
  double measuredFill=0,measuredCut=0;for(int i=0;i<road.X.Length;i++){if(road.BridgeDeck!=null&&road.BridgeDeck[i])continue;var terrain=s.Terrain.Sample(road.X[i],road.Z[i]);var settlement=s.Settlements.Sample(road.X[i],road.Z[i]);double ground=terrain.Height+settlement.Weight*(settlement.Height-terrain.Height);double delta=road.Y[i]-ground;measuredFill=Math.Max(measuredFill,delta);measuredCut=Math.Max(measuredCut,-delta);if(delta>4.001||delta< -12.001)throw new Exception("independent earthwork check at "+road.X[i]+","+road.Z[i]+" delta="+delta);checks++;}
  if(Math.Abs(measuredFill-road.MaximumFill)>.001||Math.Abs(measuredCut-road.MaximumCut)>.001)throw new Exception("earthwork diagnostics disagree");checks++;
  if(road.MaximumGrade>.11)throw new Exception("road grade "+road.MaximumGrade);checks++;
  Console.WriteLine("PASS native deck source checks="+checks+" wetVertices="+wet+" deckHeight="+deck+" maxGrade="+road.MaximumGrade+" planningMs="+timer.Elapsed.TotalMilliseconds+" maxFill="+road.MaximumFill+" maxCut="+road.MaximumCut+" actualVehicle=false");
 }
}
