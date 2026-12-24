using System;
using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 // Shared generation-only representation. Never invoked when loading saved chunks.
 internal static class NativeHydrology
 {
  internal struct ColumnPlan
  {
   public bool Wet,Bridge,Support,Rail;public int DeckY;public double WaterHeight;
  }
  internal static ColumnPlan Plan(AdvancedWorldGenerator source,long x,long z)
  {
   if(source.Hydrology==null)return default(ColumnPlan);var water=source.Hydrology.Sample(x,z);var result=new ColumnPlan{Wet=water.Wet,WaterHeight=water.WaterHeight};
   if(source.RegionalRoads!=null){var road=source.RegionalRoads.Sample(x,z);if(road.Asphalt&&road.Bridge){result.Bridge=true;if(Math.Abs(road.Height-Math.Round(road.Height))>.0001)throw new InvalidOperationException("Bridge deck profile is not aligned to native cube height");result.DeckY=(int)Math.Round(road.Height);result.Rail=road.Distance>=5;result.Support=road.Distance>=4&&road.Along%16<2;}}
   return result;
  }
  internal static WaterValue WaterAt(ColumnPlan plan,int y)
  {
   if(!plan.Wet||y>=plan.WaterHeight)return WaterValue.Empty;double fraction=Math.Min(1,plan.WaterHeight-y);if(fraction>=1)return WaterValue.Full;
   // b10 MAX_MASS_VALUE is a saturation limit, not the mass of a full voxel.
   // Invert the native rendering fraction rather than assuming linear MAX mass.
   int low=0,high=WaterValue.Full.GetMass();while(low<high){int middle=low+(high-low)/2;if(new WaterValue(middle).GetMassPercent()<fraction)low=middle+1;else high=middle;}return new WaterValue(low);
  }
#if IWE_TERRAIN_SERVER
  // Everything that can fail is decided here, before a block is touched.
  internal static ColumnPlan[] PlanChunk(int chunkX,int chunkZ,AdvancedWorldGenerator source,TerrainSample[] ground)
  {
   if(source.Hydrology==null)return null;if(Block.GetBlockValue("bridgeConcreteBlock",false).isair)throw new InvalidOperationException("Verified b10 bridgeConcreteBlock missing");var plans=new ColumnPlan[256];
   for(int i=0;i<256;i++){var plan=Plan(source,checked(chunkX*16L+(i&15)),checked(chunkZ*16L+(i>>4)));if(plan.Bridge&&(plan.DeckY+1<ground[i].HeightByte||plan.DeckY>250))throw new InvalidOperationException("Invalid bridge clearance/height");plans[i]=plan;}
   return plans;
  }
  internal static void WriteFresh(Chunk chunk,ColumnPlan[] plans,byte[] heights)
  {
   if(plans==null)return;var concrete=Block.GetBlockValue("bridgeConcreteBlock",false);long waterVoxels=0,deckVoxels=0;
   for(int z=0;z<16;z++)for(int x=0;x<16;x++){
    var plan=plans[z*16+x];int ground=heights[z*16+x];
    if(plan.Bridge){if(chunk.GetBlock(x,plan.DeckY+1,z).isTerrain){chunk.SetBlockRaw(x,plan.DeckY+1,z,BlockValue.Air);chunk.SetDensity(x,plan.DeckY+1,z,MarchingCubes.DensityAir);}for(int y=plan.Support?Math.Max(3,Math.Min(ground,plan.DeckY)):plan.DeckY;y<=plan.DeckY+(plan.Rail?1:0);y++){chunk.SetBlockRaw(x,y,z,concrete);chunk.SetDensity(x,y,z,MarchingCubes.DensityAir);deckVoxels++;}}
    if(plan.Wet)for(int y=ground+1;y<Math.Min(255,Math.Ceiling(plan.WaterHeight));y++){if(!chunk.GetBlock(x,y,z).isair)continue;var water=WaterAt(plan,y);if(water.HasMass()){chunk.SetWaterRaw(x,y,z,water);waterVoxels++;}}
   }
   if(waterVoxels>0||deckVoxels>0)InfiniteWorld.Bridge.GameLog.Info("PP14_NATIVE_HYDROLOGY chunk="+chunk.X+","+chunk.Z+" waterVoxels="+waterVoxels+" bridgeVoxels="+deckVoxels+" freshOnly=true");
  }
#endif
 }
}
