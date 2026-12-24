#if IWE_TERRAIN_SERVER
using System;using System.Collections.Generic;using System.Runtime.CompilerServices;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Uses the verified public IWorldDecorator contract, before native OnDecorated,
 // sunlight/stability finalization and network publication. No Unity calls.
 internal sealed class NativeFeatureDecorator:IWorldDecorator
 {
  // What the decoration of one new chunk will write. Kept until the chunk is decorated, so an interrupted decoration can be repeated:
  // native code saves no chunk that still needs decoration. Chunk objects are reused, hence the coordinates.
  private sealed class FreshChunk{public int X,Z;public byte[] Heights;public NativeHydrology.ColumnPlan[] Water;public PlannedDecoration[][] Plants;public long Candidates,Rejected;public IweRoadSegment Segment;}
  private static readonly ConditionalWeakTable<Chunk,FreshChunk> fresh=new ConditionalWeakTable<Chunk,FreshChunk>();
  private readonly IweDecorationPlanner planner;private readonly AdvancedWorldGenerator source;
  private readonly Dictionary<string,BlockValue> blocks=new Dictionary<string,BlockValue>();
  private NativeFeatureDecorator(AdvancedWorldGenerator source){this.source=source;planner=new IweDecorationPlanner(source);}
  public static void Prepare(ChunkProviderGenerateWorld provider,Chunk chunk,TerrainSample[] ground)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;
   bool installed=false;for(int i=0;i<provider.m_Decorators.Count;i++)if(provider.m_Decorators[i] is NativeFeatureDecorator)installed=true;
   if(!installed){provider.m_Decorators.RemoveAll(d=>d is WorldDecoratorBlocksFromBiome);provider.m_Decorators.Add(new NativeFeatureDecorator(source));GameLog.Info("IWE_FEATURE_DECORATOR_READY version="+IweInfrastructurePlanner.Version+" finiteDecoMapRequired=false savedChunksUntouched=true");}
   NativeVanillaPoi.Prepare(provider,chunk);NativeFeatureDecorator decorator=null;foreach(var d in provider.m_Decorators)if((decorator=d as NativeFeatureDecorator)!=null)break;
   var plan=decorator.Plan(chunk.X,chunk.Z,ground);fresh.Remove(chunk);fresh.Add(chunk,plan);
  }
  private FreshChunk Plan(int chunkX,int chunkZ,TerrainSample[] ground)
  {
   long minX=chunkX*16L,minZ=chunkZ*16L;var p=new FreshChunk{X=chunkX,Z=chunkZ,Heights=new byte[256],Plants=new PlannedDecoration[2][]};for(int i=0;i<256;i++)p.Heights[i]=ground[i].HeightByte;
   p.Water=NativeHydrology.PlanChunk(chunkX,chunkZ,source,ground);int n=0;
   foreach(DecorationLayer layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground}){var items=planner.Plan(minX,minZ,16,16,layer);var counts=planner.LastCounts;p.Candidates+=counts.Candidates;p.Rejected+=counts.Candidates-counts.Placed;foreach(var item in items)Resolve(NativeName(item));p.Plants[n++]=items;}
   p.Segment=source.Infrastructure.Segment(CoordinateConverter.FloorDivide(minX,1024),CoordinateConverter.FloorDivide(minZ+1024,2048));return p;
  }
  private static string NativeName(PlannedDecoration item){return item.Layer==DecorationLayer.Canopy?"IWE_"+item.BlockName:item.BlockName;}
  private BlockValue Resolve(string name){lock(blocks){BlockValue block;if(blocks.TryGetValue(name,out block))return block;block=Block.GetBlockValue(name,false);if(block.isair)throw new InvalidOperationException("Missing native feature block "+name);blocks.Add(name,block);return block;}}
  private static void Put(Chunk c,int x,int y,int z,BlockValue block){// Natural decoration must preserve the fractional air density above the soil.
   // b10 SetBlockRaw preserves it; forcing DensityAir dents the MC surface.
   c.SetBlockRaw(x,y,z,block);}
  private int Place(Chunk chunk,PlannedDecoration item)
  {
   var block=Resolve(NativeName(item));int x=(int)(item.X-chunk.X*16L),z=(int)(item.Z-chunk.Z*16L);var offsets=block.Block.isMultiBlock?block.Block.multiBlockPos.pos:new[]{Vector3i.zero};
   foreach(var p in offsets){if(p.x!=0||p.z!=0)return 0;int y=item.Y+p.y;if(y<1||y>254||!chunk.GetBlock(x,y,z).isair)return 0;}
   foreach(var p in offsets){var value=block;if(p.y!=0){value.ischild=true;value.parenty=-p.y;value.parentx=0;value.parentz=0;}Put(chunk,x,item.Y+p.y,z,value);}return 1;
  }
  public void DecorateChunkOverlapping(World world,Chunk chunk,Chunk east,Chunk north,Chunk diagonal,int seed)
  {
   FreshChunk plan;if(!fresh.TryGetValue(chunk,out plan))return;if(plan.X!=chunk.X||plan.Z!=chunk.Z){fresh.Remove(chunk);return;}int vegetation=0,structures=0;
   try
   {
   NativeHydrology.WriteFresh(chunk,plan.Water,plan.Heights);
   foreach(var layer in plan.Plants)foreach(var item in layer)vegetation+=Place(chunk,item);
   }
   catch(Exception error)when(FaultPolicy.Handleable(error)){var control=InfiniteNativeWorldAdapter.Generation;if(control!=null)control.Failed(new ChunkCoordinate(chunk.X,chunk.Z),error);ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("chunk-decoration","chunk:"+chunk.X+","+chunk.Z,"undecorated-chunk-is-not-saved"),error);throw;}
   fresh.Remove(chunk);var segment=plan.Segment;
   // Original native DynamicPrefabDecorator performs chunk-clipped prefab,
   // tile-entity and entity-stub copying. Do not overwrite it with block huts.
   if(segment.HasHut){var poi=NativeVanillaPoi.Find(segment);if(poi!=null)structures=poi.bPrefabCopiedIntoWorld?1:0;}

   chunk.isModified=true;GameLog.Info("IWE_FEATURE_CHUNK chunk="+chunk.X+","+chunk.Z+" vegetationCandidates="+plan.Candidates+" vegetationPlannerRejected="+plan.Rejected+" vegetationRoots="+vegetation+" hutBlocks="+structures+" generatedOnly=true");
  }
 }
}
#endif
