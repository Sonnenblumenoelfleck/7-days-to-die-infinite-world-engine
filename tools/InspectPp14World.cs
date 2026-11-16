using System;using System.Collections.Generic;using System.Globalization;using InfiniteWorld.Generation;
class InspectPp14World
{
 static void Main(){var profile=new CoherentProfile(414141,-512,-512,512,512,options:new WorldgenOptions("riverDensity:100"));var terrain=new CoherentTerrainProvider(profile);var source=new AdvancedWorldGenerator(terrain,true,65,profile.Options.Regional());int found=0;
  for(long cz=-2;cz<=2&&found<3;cz++)for(long cx=-2;cx<=2&&found<3;cx++){var water=source.Hydrology.Plan(cx,cz);if(water.Reaches.Count==0)continue;Console.WriteLine("LAKE x="+water.LakeX+" y="+water.LakeHeight.ToString("R",CultureInfo.InvariantCulture)+" z="+water.LakeZ+" reaches="+water.Reaches.Count);
   var seen=new HashSet<string>();foreach(var river in water.Reaches){long x=(river.X0+river.X1)/2,z=(river.Z0+river.Z1)/2;foreach(var road in source.RegionalRoads.Nearby(x,z)){if(!seen.Add(road.Id))continue;foreach(var crossing in BridgePlanner.Crossings(road,new[]{water})){Console.WriteLine("BRIDGE x="+crossing.X+" y="+crossing.DeckHeight+" z="+crossing.Z+" span="+crossing.Span+" road="+road.Id+" requiresReroute="+crossing.RequiresReroute);found++;}}}
  }
  Console.WriteLine("INSPECT_COMPLETE crossings="+found+" profile="+profile.Fingerprint);
 }
}
