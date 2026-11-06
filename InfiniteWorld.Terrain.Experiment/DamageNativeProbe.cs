#if IWE_TERRAIN_SERVER
using System;using System.IO;using System.Collections.Generic;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Explicit lower-level server DamageBlock fixture. Not a mouse hit, client
 // packet, authenticated player permission decision, or a harvesting test.
 internal static class DamageNativeProbe
 {
  public static void Run(World world,Chunk chunk,ChunkProviderGenerateWorldFromRaw provider)
  {
   if(Environment.GetEnvironmentVariable("IWE_DAMAGE_PROBE")!="1")return;string marker=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE/pp2-damage-"+chunk.X+"-"+chunk.Z);var names=new[]{"terrDirt","terrStone","terrAsphalt","terrGravel","woodShapes:cube"};bool restored=File.Exists(marker);
   for(int i=0;i<names.Length;i++){var pos=new Vector3i(chunk.X*16+6,20,chunk.Z*16+6+i);if(restored){if(!world.GetBlock(pos).isair)throw new InvalidOperationException("Destroyed damage fixture restored unexpectedly");continue;}var block=Block.GetBlockValue(names[i],false);if(block.isair||!block.Block.blockMaterial.CanDestroy||block.Block.MaxDamage<2)throw new InvalidOperationException("Invalid/destruction-protected native damage fixture "+names[i]);world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(pos),block,MarchingCubes.DensityAir)});block.Block.DamageBlock(world,new BlockValueRef(pos),world.GetBlock(pos),1,-1,null,false,false);var damaged=world.GetBlock(pos);if(damaged.type!=block.type||damaged.damage!=1)throw new InvalidOperationException("Native DamageBlock did not apply HP damage for "+names[i]);damaged.Block.DamageBlock(world,new BlockValueRef(pos),damaged,-1,-1,null,false,false);if(world.GetBlock(pos).damage!=0)throw new InvalidOperationException("Native negative-damage HP repair failed");block.Block.DamageBlock(world,new BlockValueRef(pos),world.GetBlock(pos),block.Block.MaxDamage+1,-1,null,false,false);if(!world.GetBlock(pos).isair)throw new InvalidOperationException("Native DamageBlock did not destroy "+names[i]);}
   provider.SaveAll();if(!restored)File.WriteAllText(marker,"native DamageBlock fixture; not normal player gameplay\n");GameLog.Info("PP2_DAMAGE_NATIVE chunk="+chunk.X+","+chunk.Z+" materials=5 damageRepairDestroy=true marker="+(restored?"restored":"created")+" normalPlayerInteraction=false authorityPacketTested=false");
  }
 }
}
#endif
