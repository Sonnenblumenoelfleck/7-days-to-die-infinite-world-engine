using System;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Unpaved roads of the game are gravel, and gravel is what gives them their colour on the map. Roads of this generator have a surface of
 /// dirt, which the map of the game draws in the dark green of overgrown soil. The world keeps its blocks; only the exploration colour of
 /// such a road is the one the game has for its own unpaved road. Runs where the game computes the colours: in the client and in the server,
 /// which keeps the record of every player and sends it to the client.
 /// </summary>
 internal static class MapRoadColors
 {
  private static bool installed,failed;private static int dirt=-1,gravel=-1;private static long corrected;
  public static string Status{get{return "MapRoadColors installed="+installed+" failed="+failed+" columns="+corrected;}}
  public static void Install(){if(installed)return;installed=true;ModEvents.CalcChunkColorsDone.RegisterHandler(Correct);}
  private static void Correct(ref ModEvents.SCalcChunkColorsDoneData data)
  {
   if(failed||!AdvancedWorldAdapter.Enabled||data.Chunk==null)return;
   try
   {
    if(dirt<0||gravel<0){dirt=Block.GetBlockValue("terrDirt",false).type;gravel=Block.GetBlockValue("terrGravel",false).type;}if(dirt==0||gravel==0)return;
    var chunk=data.Chunk;ushort[] colours=null;for(int z=0;z<16;z++)for(int x=0;x<16;x++)
    {
     // The same search for the topmost visible block as in Chunk.updateFullMap.
     int y=chunk.GetHeight(x,z);BlockValue block=chunk.GetBlock(x,y,z);bool wet=chunk.GetWater(x,y,z).HasMass();while(y>0&&(block.isair||block.Block.IsTerrainDecoration)&&!wet){y--;block=chunk.GetBlock(x,y,z);wet=chunk.GetWater(x,y,z).HasMass();}
     // Bed of a road: two blocks of dirt on gravel. Dug up or placed soil has something else below and keeps its colour.
     if(wet||block.type!=dirt||y<3||chunk.GetBlock(x,y-1,z).type!=dirt&&chunk.GetBlock(x,y-1,z).type!=gravel||chunk.GetBlock(x,y-2,z).type!=gravel)continue;
     if(colours==null)colours=chunk.GetMapColors();var road=new BlockValue{type=gravel};colours[x+z*16]=Utils.ToColor5(road.Block.GetMapColor(road,chunk.GetTerrainNormal(x,z),y));corrected++;
    }
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){failed=true;new GameLog().Error("IWE_MAP_ROAD_COLOURS_DISABLED",e);}
  }
 }
}
