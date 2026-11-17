using System;using System.Threading;
namespace InfiniteWorld.Generation
{
 // Coarse means fewer samples, not a separate terrain generator. Shared planners
 // run on the same bounded CPU workers; no native chunks or Unity objects here.
 // Rural parcel/access detail remains a refinement dependency; macro previews
 // share the exact hydrology/city/regional-road shaping implementation.
 public static class LodPreviewBuilder
 {
  public static ProceduralLodData Build(CoherentTerrainProvider terrain,AdvancedWorldGenerator world,ProceduralTile tile,CancellationToken token,Func<long,long,float?> summary=null)
  {
   if(world!=null&&world.Terrain.Profile.Fingerprint!=terrain.Profile.Fingerprint)throw new ArgumentException("Preview world/profile mismatch");
   var samples=world==null?null:new LodSurfaceSamples(world,true);
   var data=new ProceduralLodData(terrain,tile,token,summary,samples==null?null:(Func<long,long,byte>)samples.Biome,16,samples==null?null:(Func<long,long,byte>)samples.Material,samples==null?null:(Func<long,long,float>)samples.Height);
   for(int i=0;i<data.Heights.Length;i++)data.Heights[i]+=1;
   return data;
  }
 }
}
