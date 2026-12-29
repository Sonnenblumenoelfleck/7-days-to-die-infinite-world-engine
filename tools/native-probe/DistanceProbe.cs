using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 /// <summary>
 /// Another distance of loaded chunks for an observer that is already there. A real observer of the game, but without a player: nothing is sent, and
 /// the game lights no chunk. Measured is what the server needs to generate and decorate the ground, and that a change loads and removes only the difference.
 /// </summary>
 private IEnumerator Distance()
 {
  var manager=World.m_ChunkManager;var cache=World.ChunkCache;data["fixedSize"]=cache.IsFixedSize;Require(!cache.IsFixedSize,"the world counts as walled in");
  // Outside of the start area of 1024 blocks on purpose.
  const int X=9608,Z=-8808;var observer=manager.AddChunkObserver(new Vector3(X,80,Z),false,8,-1);
  Func<int,int> ready=d=>{int n=0,cx=World.toChunkXZ(X),cz=World.toChunkXZ(Z);for(int z=-d;z<=d;z++)for(int x=-d;x<=d;x++){var c=cache.GetChunkSync(WorldChunkCache.MakeChunkKey(cx+x,cz+z));if(c!=null&&!c.InProgressUnloading)n++;}return n;};
  try
  {
   foreach(int distance in new[]{12,20,32,8})
   {
    int before=ready(8),want=(distance*2+1)*(distance*2+1);var kept=cache.GetChunkSync(WorldChunkCache.MakeChunkKey(World.toChunkXZ(X),World.toChunkXZ(Z)));int had=ready(distance);NativeViewChange.Resize(observer,distance);var t=Stopwatch.StartNew();while(ready(distance)<want&&t.Elapsed.TotalSeconds<150)yield return .05;
    Require(ready(distance)==want,"distance "+distance+": "+ready(distance)+" of "+want+" chunks after "+(int)t.Elapsed.TotalSeconds+" s");if(want>had)data["to"+distance]=(want-had)+" chunks in "+t.Elapsed.TotalSeconds.ToString("F1")+" s = "+((want-had)/t.Elapsed.TotalSeconds).ToString("F0")+"/s";
    if(before==289){Require(ready(8)==289,"inner chunks were dropped at "+distance);Require(kept==null||object.ReferenceEquals(kept,cache.GetChunkSync(kept.Key)),"the chunk of the observer was loaded again");}
   }
   var end=Stopwatch.StartNew();while(ready(16)>19*19&&end.Elapsed.TotalSeconds<60)yield return .1;data["leftAfterReduction"]=ready(16);Require(ready(16)<=19*19,"chunks outside of the smaller distance stay: "+ready(16));Require(NativeViewChange.Changes>=4,"changes not counted");
  }
  finally{manager.RemoveChunkObserver(observer);}
 }
}
