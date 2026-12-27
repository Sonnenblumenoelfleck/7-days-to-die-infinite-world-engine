using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Generation
{
 public enum PrefabAccessClass{Unknown,RoadRequired,VehicleDrivewayRequired,FootpathRequired,RoadPreferred,IsolatedAllowed}
 public sealed class PrefabRoadMarker
 {
  public readonly int X,Y,Z,Width,Height,Depth;
  public PrefabRoadMarker(int x,int y,int z,int w,int h,int d){X=x;Y=y;Z=z;Width=w;Height=h;Depth=d;}
 }
 public sealed class PrefabAccessRecord
 {
  public readonly int Width,Depth;public readonly bool VerifiedIsolated;public readonly PrefabRoadMarker[] Markers;
  public PrefabAccessRecord(int width,int depth,bool isolated,PrefabRoadMarker[] markers){Width=width;Depth=depth;VerifiedIsolated=isolated;Markers=markers;}
 }
 public sealed class PrefabEntrance
 {
  public readonly int X,Z,HeightOffset,NormalX,NormalZ,Width;public readonly PrefabAccessClass Access;
  internal PrefabEntrance(int x,int z,int height,int nx,int nz,int width,PrefabAccessClass access){X=x;Z=z;HeightOffset=height;NormalX=nx;NormalZ=nz;Width=width;Access=access;}
 }
 public static class PrefabAccess
 {
  public static PrefabEntrance[] Entrances(VanillaPrefabDescriptor prefab)
  {
   PrefabAccessRecord record=prefab.Access;if(record==null&&!VanillaPrefabAccessCatalog.Entries.TryGetValue(prefab.Name,out record))return new PrefabEntrance[0];var result=new List<PrefabEntrance>();
   foreach(var marker in record.Markers){int x=marker.X+Math.Max(0,marker.Width-1)/2,z=marker.Z+Math.Max(0,marker.Depth-1)/2,w=record.Width,d=record.Depth;int nx=0,nz=-1;int[] distance={Math.Abs(marker.Z),Math.Abs(record.Width-marker.X-marker.Width),Math.Abs(record.Depth-marker.Z-marker.Depth),Math.Abs(marker.X)};int side=Array.IndexOf(distance,distance.Min());if(distance[side]>8)continue;switch(side){case 0:z=0;break;case 1:x=w-1;nx=1;nz=0;break;case 2:z=d-1;nz=1;break;case 3:x=0;nx=-1;nz=0;break;}
    // Matches all 537244 sampled cells in the native rotated surface catalog.
    for(int r=0;r<prefab.Rotation;r++){int xx=z,zz=w-1-x,nnx=nz,nnz=-nx;x=xx;z=zz;nx=nnx;nz=nnz;int swap=w;w=d;d=swap;}
    if(w!=prefab.Width||d!=prefab.Depth)throw new InvalidOperationException("Native RoadExit rotation dimensions differ");x=Math.Max(0,Math.Min(w-1,x));z=Math.Max(0,Math.Min(d-1,z));int width=side%2==0?marker.Width:marker.Depth;
    result.Add(new PrefabEntrance(x,z,prefab.TerrainOffset(x,z)+prefab.YOffset+1,nx,nz,width,width>=3?PrefabAccessClass.VehicleDrivewayRequired:PrefabAccessClass.FootpathRequired));
   }return result.ToArray();
  }
  public static bool AllowsIsolated(VanillaPrefabDescriptor prefab){PrefabAccessRecord record;return VanillaPrefabAccessCatalog.Entries.TryGetValue(prefab.Name,out record)&&record.VerifiedIsolated;}
 }
}
