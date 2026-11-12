using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public static class PrefabLodTransform
 {
  public static int NativeVisualRotation(int rotation){if(rotation<0||rotation>3)throw new ArgumentOutOfRangeException("rotation");return (4-rotation)&3;}
  public static int YawDegrees(int rotation){NativeVisualRotation(rotation);return rotation*90;}
 }
 public sealed class BuildingFootprint
 {
  public readonly string Id;public readonly ChunkCoordinate[] Chunks;
  public BuildingFootprint(string id,long x,long z,int width,int depth){if(string.IsNullOrEmpty(id)||width<1||depth<1||width>512||depth>512)throw new ArgumentException("Bounded building footprint required");Id=id;var cells=new List<ChunkCoordinate>();long maxX=checked(x+width-1),maxZ=checked(z+depth-1);for(long cz=CoordinateConverter.FloorDivide(z,16);cz<=CoordinateConverter.FloorDivide(maxZ,16);cz++)for(long cx=CoordinateConverter.FloorDivide(x,16);cx<=CoordinateConverter.FloorDivide(maxX,16);cx++)cells.Add(new ChunkCoordinate(cx,cz));Chunks=cells.ToArray();}
 }
 public sealed class BuildingLodCoverage
 {
  public readonly HashSet<string> BlockOwners=new HashSet<string>(StringComparer.Ordinal);public readonly HashSet<ChunkCoordinate> NativeFallbackChunks=new HashSet<ChunkCoordinate>();public int CompleteGroups,NativeGroups,PendingGroups;
  private static int Root(int[] parents,int i){while(parents[i]!=i){parents[i]=parents[parents[i]];i=parents[i];}return i;}
  // A chunk mesh can contain fragments of adjacent POIs. Such POIs must switch together.
  public static BuildingLodCoverage Resolve(BuildingFootprint[] buildings,ISet<ChunkCoordinate> native,ISet<ChunkCoordinate> proxies,ISet<string> nativeModels,ISet<ChunkCoordinate> modified)
  {
   if(buildings.Length>1024)throw new ArgumentException("Active building registry budget");var plan=new BuildingLodCoverage();var parents=new int[buildings.Length];var cells=new Dictionary<ChunkCoordinate,int>();for(int i=0;i<parents.Length;i++){parents[i]=i;foreach(var c in buildings[i].Chunks){int previous;if(cells.TryGetValue(c,out previous)){int a=Root(parents,i),b=Root(parents,previous);if(a!=b)parents[Math.Max(a,b)]=Math.Min(a,b);}else cells.Add(c,i);}}
   var groups=new Dictionary<int,List<int>>();for(int i=0;i<parents.Length;i++){int root=Root(parents,i);List<int> group;if(!groups.TryGetValue(root,out group)){group=new List<int>();groups.Add(root,group);}group.Add(i);}
   foreach(var group in groups.Values){var footprint=new HashSet<ChunkCoordinate>();bool nativeReady=true;foreach(int i in group){footprint.UnionWith(buildings[i].Chunks);nativeReady&=nativeModels.Contains(buildings[i].Id);}bool complete=true,changed=false;foreach(var c in footprint){complete&=native.Contains(c)||proxies.Contains(c);changed|=modified.Contains(c);}if(complete||changed||!nativeReady){foreach(int i in group)plan.BlockOwners.Add(buildings[i].Id);if(complete)plan.CompleteGroups++;else plan.PendingGroups++;}else{plan.NativeFallbackChunks.UnionWith(footprint);plan.NativeGroups++;}}
   return plan;
  }
 }
}
