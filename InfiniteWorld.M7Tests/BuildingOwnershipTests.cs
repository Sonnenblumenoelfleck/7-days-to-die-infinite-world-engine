using System;using System.Collections.Generic;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class BuildingOwnershipTests
{
 static void Require(bool value,string message){if(!value)throw new Exception(message);}
 public static int Run()
 {
  int count=0;foreach(long x in new[]{-12000L,-17,0,12000,1L<<54})foreach(long z in new[]{-12000L,0,12000}){
   var a=new BuildingFootprint("a",x,z,36,60);var b=new BuildingFootprint("b",x+38,z,72,60);var all=new[]{a,b};var native=new HashSet<ChunkCoordinate>();var ready=new HashSet<ChunkCoordinate>();var models=new HashSet<string>{"a","b"};var changed=new HashSet<ChunkCoordinate>();var expected=new HashSet<ChunkCoordinate>(a.Chunks);expected.UnionWith(b.Chunks);
   var fallback=BuildingLodCoverage.Resolve(all,native,ready,models,changed);Require(fallback.BlockOwners.Count==0&&fallback.NativeFallbackChunks.SetEquals(expected),"Keep whole native buildings until block replacement is complete");count++;
   ready.UnionWith(expected);var blocks=BuildingLodCoverage.Resolve(all,native,ready,models,changed);Require(blocks.BlockOwners.SetEquals(models)&&blocks.NativeFallbackChunks.Count==0,"Complete block ownership removes native overlap");count++;
   native.UnionWith(ready);ready.Clear();var near=BuildingLodCoverage.Resolve(all,native,ready,models,changed);Require(near.BlockOwners.Count==2,"Native render-ready footprint suppresses LOD");count++;
   native.Clear();changed.Add(a.Chunks[0]);var edited=BuildingLodCoverage.Resolve(all,native,ready,models,changed);Require(edited.BlockOwners.Contains("a"),"Modified POI must never use pristine native imposter");count++;
  }
  var shared=new[]{new BuildingFootprint("one",0,0,9,16),new BuildingFootprint("two",10,0,20,16)};var partial=new HashSet<ChunkCoordinate>{new ChunkCoordinate(0,0)};var modelSet=new HashSet<string>{"one","two"};var plan=BuildingLodCoverage.Resolve(shared,new HashSet<ChunkCoordinate>(),partial,modelSet,new HashSet<ChunkCoordinate>());Require(plan.BlockOwners.Count==0,"Shared-chunk POIs switch together, avoiding cut fragments");count++;
  var progress=new LodRebuildTracker<int>();progress.Begin(new[]{1,2,3});progress.Complete(1);progress.Complete(2);progress.Retain(new HashSet<int>{1,2,4});Require(progress.Pending==0&&progress.Completed==2&&progress.Retired==1&&progress.Total==3,"Movement must retire the last obsolete rebuild target rather than hang");count++;progress.Begin(new[]{4,4,5});Require(progress.Total==2&&progress.Completed==0&&progress.Retired==0,"Repeated rebuild requests replace bounded targets");count++;Require(progress.Complete(4)&&!progress.Complete(4),"Duplicate upload must not advance progress twice");return count+1;
 }
}
