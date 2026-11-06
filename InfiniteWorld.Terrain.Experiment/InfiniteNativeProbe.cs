using System;
using System.Collections.Generic;
using InfiniteWorld.Core;
using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Explicit synthetic interest points, real native generation and restart evidence. Never fabricates client readiness.</summary>
 public sealed class InfiniteNativeProbe
 {
  private readonly ChunkCoordinate[] sites={new ChunkCoordinate(0,0),new ChunkCoordinate(128,0),new ChunkCoordinate(384,192),new ChunkCoordinate(-384,-192)};
  private int index;private bool announced,playerProbed;
  public void Before(IweInfiniteWorld model){if(index>=sites.Length)return;var c=sites[index];model.SetActor("offline-probe",new WorldPosition(c.X*16,c.Z*16));}
  public void After(IweInfiniteWorld model,World world,ChunkProviderGenerateWorldFromRaw provider)
  {
   if(!playerProbed){PlayerPositionDiagnostics.Probe(world);playerProbed=true;}
   if(index>=sites.Length)return;var c=sites[index];if(!model.NeighborhoodReady(c,2))return;int x=checked((int)c.X),z=checked((int)c.Z);var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(x,z));if(chunk==null||chunk.NeedsDecoration||chunk.X!=x||chunk.Z!=z)throw new InvalidOperationException("M6 native identity/readiness mismatch.");
   int bx=x*16+1,bz=z*16+1;var sample=AdvancedWorldAdapter.Enabled?AdvancedWorldAdapter.Source.Sample(bx,bz):CoherentTerrainMod.Source.Sample(bx,bz);if(chunk.GetTerrainHeight(1,1)!=sample.HeightByte||chunk.GetBiomeId(1,1)!=provider.m_BiomeProvider.GetBiomeAt(bx,bz).m_Id||chunk.GetBlock(2,20,1).isair)throw new InvalidOperationException("M6 native terrain/biome mismatch.");
   if(!world.IsPositionInBounds(new UnityEngine.Vector3(bx,20,bz)))throw new InvalidOperationException("Bootstrap still defines logical position validity.");
   float percent=world.InBoundsForPlayersPercent(new UnityEngine.Vector3(bx,20,bz));if(percent!=1)throw new InvalidOperationException("Native ready geometry still rejected by the bounds percentage.");
   bool restored=chunk.GetBlock(1,20,1).isair;var position=new Vector3i(bx,20,bz);if(!world.CanPlaceBlockAt(position,null,false))throw new InvalidOperationException("Native placement geometry rejected a ready chunk.");
   var material=Block.GetBlockValue(sample.SurfaceBlock,false);world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(position),material,(sbyte)-128)});if(chunk.GetBlock(1,20,1).type!=material.type)throw new InvalidOperationException("Native block RPC did not place the block.");
   world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(position),BlockValue.Air,MarchingCubes.DensityAir)});if(!chunk.GetBlock(1,20,1).isair)throw new InvalidOperationException("Native block RPC did not remove the block.");var chest=Block.GetBlockValue("cntWoodWritableCrateInsecure",false);if(chest.isair)throw new InvalidOperationException("Verified b10 container definition unavailable.");var chestPosition=new Vector3i(x*16+4,20,z*16+1);bool chestRestored=chunk.GetBlock(4,20,1).type==chest.type;if(chestRestored&&world.GetTileEntity(chestPosition)==null)throw new InvalidOperationException("Persisted container lost its tile entity.");
   if(!chestRestored){world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(chestPosition),BlockValue.Air,MarchingCubes.DensityAir)});if(!chest.Block.CanPlaceBlockAt(world,chestPosition,chest,false))throw new InvalidOperationException("Native container placement rule rejected a cleared cell.");world.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(chestPosition),chest,MarchingCubes.DensityAir)});}
   if(world.GetTileEntity(chestPosition)==null)throw new InvalidOperationException("Native container tile entity not created.");provider.SaveAll();
#if IWE_TERRAIN_SERVER
   DamageNativeProbe.Run(world,chunk,provider);
#endif
   GameLog.Info("M6_NATIVE_PROBE site="+index+" chunk="+x+","+z+" marker="+(restored?"restored":"created")+" identity=true heights=true biomes=true logicalValid=true geometryReady=true nativeBlockRpc=true tileEntity="+(chestRestored?"restored":"created")+" renderingTested=false playerPlacementTested=false");index++;
   if(index==sites.Length&&!announced){announced=true;model.RemoveActor("offline-probe");GameLog.Info("M6_NATIVE_COMPLETE sites=4 persistedByNative=true realClient=false");}
  }
 }
}
