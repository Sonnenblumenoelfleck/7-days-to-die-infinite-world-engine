using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using UnityEngine;using InfiniteWorld.Core;
public sealed partial class NativeServerProbe
{
 /// <summary>
 /// The game looks for the place of a treasure quest on its own thread (NetPackageQuestTreasurePoint on the server), also where nothing is planned.
 /// This calls the real function of the game and measures how long the server stands still. No player and no quest is behind it.
 /// </summary>
 private IEnumerator Treasure()
 {
  double worst=0;var times=new List<string>();int found=0;
  // The first place is the start after a restart: its chunks come from the disk, and nothing around it is planned yet.
  foreach(var place in new[]{new Vector3i(8,0,8),new Vector3i(31008,0,22992)}){int x=place.x,z=place.z;yield return Go(x,z,2);
  foreach(int distance in new[]{100,250,500,1000,2000})
  {
   var t=Stopwatch.StartNew();Vector3i at;Vector3 offset;bool ok=ObjectiveTreasureChest.CalculateTreasurePoint(new Vector3(x,80,z),distance,0,10,false,out at,out offset);double ms=t.Elapsed.TotalMilliseconds;worst=Math.Max(worst,ms);if(ok)found++;
   times.Add(x+"+"+distance+"m="+Math.Round(ms)+(ok?"":"-"));data["treasureMs"]=string.Join(" ",times.ToArray());yield return .5;
  }}
  data["found"]=found;data["worstMs"]=Math.Round(worst);// A place without a plan costs about a second once. More means that the game thread waits for other work.
  Require(worst<3000,"the search for a treasure stops the server for "+Math.Round(worst)+" ms: "+string.Join(" ",times.ToArray()));
 }
}
