#if IWE_TERRAIN_SERVER
using System;using System.Collections.Generic;using System.Runtime.CompilerServices;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Uses the verified public IWorldDecorator contract, before native OnDecorated,
 // sunlight/stability finalization and network publication. No Unity calls.
 internal sealed class NativeFeatureDecorator:IWorldDecorator
 {
  private static readonly ConditionalWeakTable<Chunk,object> fresh=new ConditionalWeakTable<Chunk,object>();
  private readonly IweDecorationPlanner planner;private readonly AdvancedWorldGenerator source;
  private readonly Dictionary<string,BlockValue> blocks=new Dictionary<string,BlockValue>();
  private NativeFeatureDecorator(AdvancedWorldGenerator source){this.source=source;planner=new IweDecorationPlanner(source);}
  public static void Prepare(ChunkProviderGenerateWorld provider,Chunk chunk)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;
   bool installed=false;for(int i=0;i<provider.m_Decorators.Count;i++)if(provider.m_Decorators[i] is NativeFeatureDecorator)installed=true;
   if(!installed){provider.m_Decorators.RemoveAll(d=>d is WorldDecoratorBlocksFromBiome);provider.m_Decorators.Add(new NativeFeatureDecorator(source));GameLog.Info("IWE_FEATURE_DECORATOR_READY version="+IweInfrastructurePlanner.Version+" finiteDecoMapRequired=false savedChunksUntouched=true");}
   fresh.GetValue(chunk,c=>new object());
  }
  private BlockValue Resolve(string name){BlockValue block;if(blocks.TryGetValue(name,out block))return block;block=Block.GetBlockValue(name,false);if(block.isair)throw new InvalidOperationException("Missing native feature block "+name);blocks.Add(name,block);return block;}
  private static void Put(Chunk c,int x,int y,int z,BlockValue block){c.SetBlockRaw(x,y,z,block);c.SetDensity(x,y,z,MarchingCubes.DensityAir);}
  private int Place(Chunk chunk,PlannedDecoration item)
  {
   string name=item.Layer==DecorationLayer.Canopy?"IWE_"+item.BlockName:item.BlockName;var block=Resolve(name);int x=(int)(item.X-chunk.X*16L),z=(int)(item.Z-chunk.Z*16L);var offsets=block.Block.isMultiBlock?block.Block.multiBlockPos.pos:new[]{Vector3i.zero};
   foreach(var p in offsets){if(p.x!=0||p.z!=0)throw new InvalidOperationException("Preview vegetation requires a vertical native multiblock footprint");int y=item.Y+p.y;if(y<1||y>254||!chunk.GetBlock(x,y,z).isair)return 0;}
   foreach(var p in offsets){var value=block;if(p.y!=0){value.ischild=true;value.parenty=-p.y;value.parentx=0;value.parentz=0;}Put(chunk,x,item.Y+p.y,z,value);}return 1;
  }
  public void DecorateChunkOverlapping(World world,Chunk chunk,Chunk east,Chunk north,Chunk diagonal,int seed)
  {
   object marker;if(!fresh.TryGetValue(chunk,out marker))return;fresh.Remove(chunk);long minX=chunk.X*16L,minZ=chunk.Z*16L;int vegetation=0,structures=0;
   foreach(DecorationLayer layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground})foreach(var item in planner.Plan(minX,minZ,16,16,layer))vegetation+=Place(chunk,item);
   var segment=source.Infrastructure.Segment(CoordinateConverter.FloorDivide(minX,1024),CoordinateConverter.FloorDivide(minZ+1024,2048));
   if(segment.HasHut){int floor=(int)Math.Round(segment.HutHeight,MidpointRounding.AwayFromZero)+1;var wood=Resolve("woodMaster");for(int z=0;z<16;z++)for(int x=0;x<16;x++){long dx=minX+x-segment.HutX,dz=minZ+z-segment.HutZ;if(dx< -3||dx>3||dz< -3||dz>3)continue;for(int y=0;y<=4;y++){bool boundary=Math.Abs(dx)==3||Math.Abs(dz)==3;bool doorway=dz==-3&&Math.Abs(dx)<=0&&y>=1&&y<=2;bool window=boundary&&(dx==0||dz==0)&&y==2;bool occupied=y==0||y==4||boundary&&!doorway&&!window;if(occupied&&chunk.GetBlock(x,floor+y,z).isair){Put(chunk,x,floor+y,z,wood);structures++;}}}}
   chunk.isModified=true;GameLog.Info("IWE_FEATURE_CHUNK chunk="+chunk.X+","+chunk.Z+" vegetationRoots="+vegetation+" hutBlocks="+structures+" generatedOnly=true");
  }
 }
}
#endif
