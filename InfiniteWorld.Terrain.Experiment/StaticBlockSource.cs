using System;using System.Linq;using System.Collections.Generic;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 // Native-compatible block data with no chunk subscriptions or active objects.
 internal static class StaticBlockSource
 {
  private static readonly object prefabGate=new object();private static readonly Dictionary<string,Lazy<Prefab>> prefabs=new Dictionary<string,Lazy<Prefab>>();private static readonly Queue<string> order=new Queue<string>();private const int Prefabs=24;public static long Generated;
  /// <summary>Name of the present rules. Snapshots of older rules are generated again.</summary>
  internal const string Generation="procedural-static-blocks-pp9";
  /// <summary>Computed from the generator, not taken from a chunk of the world.</summary>
  public static bool Derived(StaticBlockSnapshot s){return s.Source.StartsWith("procedural-static-blocks-",StringComparison.Ordinal);}
  private static byte BiomeId(AdvancedBiome biome){string name=biome==AdvancedBiome.Snow?"snow":biome==AdvancedBiome.Desert?"desert":biome==AdvancedBiome.Wasteland?"wasteland":biome==AdvancedBiome.Burnt?"burnt_forest":"pine_forest";if(BiomeDefinition.nameToId==null)throw new StaticLodPendingException();return BiomeDefinition.nameToId[name];}
  // The lock covers the list only: loading one building does not stop workers that need others. A finished prefab is only read.
  private static Prefab Template(VanillaPrefabDescriptor descriptor)
  {
   string key=descriptor.Name+":"+descriptor.Rotation;Lazy<Prefab> p;lock(prefabGate){if(!prefabs.TryGetValue(key,out p)){if(prefabs.Count>=Prefabs)prefabs.Remove(order.Dequeue());prefabs.Add(key,p=new Lazy<Prefab>(()=>Load(descriptor),LazyThreadSafetyMode.ExecutionAndPublication));order.Enqueue(key);}}
   try{return p.Value;}catch{lock(prefabGate){Lazy<Prefab> now;if(prefabs.TryGetValue(key,out now)&&object.ReferenceEquals(now,p)){prefabs.Remove(key);var rest=order.Where(k=>k!=key).ToArray();order.Clear();foreach(var k in rest)order.Enqueue(k);}}throw;}
  }
  private static Prefab Load(VanillaPrefabDescriptor descriptor){var p=NativePrefabs.Load(descriptor.Name,descriptor.Rotation);if(p==null)throw new InvalidOperationException("Static source prefab missing "+descriptor.Name);if(p.size!=new Vector3i(descriptor.Width,descriptor.Height,descriptor.Depth))throw new InvalidOperationException("Static source/catalog dimensions differ");if(p.terrainFillerType==0)p.InitTerrainFillers();return p;}
  public static SettlementLot[] Lots(AdvancedWorldGenerator source,long x,long z){var result=new List<SettlementLot>();if(!source.Features)return result.ToArray();var city=source.Settlements.Plan(CoordinateConverter.FloorDivide(x,4096),CoordinateConverter.FloorDivide(z,4096));if(city.Accepted)result.AddRange(city.Lots.Where(l=>l.Occupied));result.AddRange(source.RuralPois.Nearby(x,z).Select(r=>r.Lot));return result.ToArray();}
  /// <summary>Lots that can cover one chunk, without planning the wider region.</summary>
  private static SettlementLot[] ChunkLots(AdvancedWorldGenerator source,ChunkCoordinate c){var result=new List<SettlementLot>();if(!source.Features)return result.ToArray();long x=c.X*16,z=c.Z*16;var city=source.Settlements.Plan(CoordinateConverter.FloorDivide(x,4096),CoordinateConverter.FloorDivide(z,4096));if(city.Accepted)result.AddRange(city.Lots.Where(l=>l.Occupied));result.AddRange(source.RuralPois.Touching(x+8,z+8,x,z,x+15,z+15).Select(r=>r.Lot));return result.ToArray();}
  public static bool Renderable(BlockValue block){return !block.isair&&!block.isTerrain&&!block.ischild&&!block.Block.IsSleeperBlock&&(block.Block.shape is BlockShapeNew||block.Block.shape is BlockShapeCube);}
  public static bool HasStructures(StaticBlockSnapshot snapshot){var solid=new bool[snapshot.Kinds];bool any=false;for(int k=0;k<solid.Length;k++)any|=solid[k]=Renderable(new BlockValue{rawData=snapshot.Voxel(k).Raw});if(!any)return false;if(solid[0])return true;var cells=snapshot.Cells;int top=snapshot.Top;for(int i=0;i<cells.Length;i++)if(solid[cells[i]]&&i%top!=0)return true;return false;}
  // Preserve pre-PP7 structures/excavations even when no revision journal existed yet.
  public static bool NeedsDetailedSource(StaticBlockSnapshot snapshot,AdvancedWorldGenerator source){var c=snapshot.Chunk;foreach(var lot in ChunkLots(source,c)){var p=VanillaPrefabCatalog.Choose(lot,source.Terrain.Profile.Seed);if(lot.X-p.Width/2<c.X*16+16&&lot.X+(p.Width+1)/2>c.X*16&&lot.Z-p.Depth/2<c.Z*16+16&&lot.Z+(p.Depth+1)/2>c.Z*16)return false;}var palette=AdvancedWorldAdapter.ResolveBlocks();for(int z=0;z<16;z++)for(int x=0;x<16;x++){var column=source.Column(c.X*16+x,c.Z*16+z);float height=source.Sample(c.X*16+x,c.Z*16+z).Height;for(int y=1;y<255;y++){var v=snapshot.At(x,y,z);var block=new BlockValue{rawData=v.Raw};if(Renderable(block))return true;if(y<=column.Height){if(block.type!=palette[(int)column.At(y)].type||v.Density!=CoherentTerrainProvider.Density(height,y,true))return true;}else if(block.isTerrain)return true;}}return false;}
#if IWE_TERRAIN_CLIENT
  private static readonly object[] sourceGates=Enumerable.Range(0,64).Select(i=>new object()).ToArray();
  /// <summary>The server keeps this chunk, so its blocks may differ from the generated ones.</summary>
  public static bool Saved(ChunkCoordinate chunk){long revision;return StaticBlockLodService.Saved(chunk,out revision);}
  // One lock per place in an area of 8 x 8 chunks: neighbours, which are made at the same time, never share one.
  private static object Gate(ChunkCoordinate c){return sourceGates[(int)(c.X&7)|(int)(c.Z&7)<<3];}
  /// <summary>False if another worker makes this chunk right now. Jobs share the chunks at their borders; whoever comes second does something else first.</summary>
  public static bool TryRead(ChunkCoordinate chunk,AdvancedWorldGenerator source,CancellationToken token,out StaticBlockSnapshot result){result=null;var gate=Gate(chunk);if(!Monitor.TryEnter(gate))return false;try{result=Read(chunk,source,token);return true;}finally{Monitor.Exit(gate);}}
  public static StaticBlockSnapshot Read(ChunkCoordinate chunk,AdvancedWorldGenerator source,CancellationToken token){token.ThrowIfCancellationRequested();if(!object.ReferenceEquals(source,AdvancedWorldAdapter.Source))throw new OperationCanceledException();long revision;if(StaticBlockLodService.Saved(chunk,out revision))return StaticBlockLodService.Snapshot(chunk,revision);
   var cached=StaticBlockLodService.Cached(chunk,0);if(cached!=null&&cached.Source==Generation)return cached;lock(Gate(chunk)){token.ThrowIfCancellationRequested();cached=StaticBlockLodService.Cached(chunk,0);if(cached!=null&&cached.Source==Generation)return cached;return Generate(chunk,source,token);}}
#endif
  /// <summary>NativeHydrology.Plan for a column that is surveyed already.</summary>
  internal static NativeHydrology.ColumnPlan Plan(ref SurfaceSurvey s)
  {
   var plan=new NativeHydrology.ColumnPlan{Wet=s.Water.Wet,WaterHeight=s.Water.WaterHeight};var road=s.Road;if(!road.Asphalt||!road.Bridge)return plan;if(Math.Abs(road.Height-Math.Round(road.Height))>.0001)throw new InvalidOperationException("Bridge deck profile is not aligned to native cube height");
   plan.Bridge=true;plan.DeckY=(int)Math.Round(road.Height);plan.Rail=road.Distance>=5;plan.Support=road.Distance>=4&&road.Along%16<2;return plan;
  }
  public static StaticBlockSnapshot Generate(ChunkCoordinate chunk,AdvancedWorldGenerator source,CancellationToken token)
  {
   // The work array belongs to this thread; the snapshot at the end copies what is in it.
   var blocks=StaticBlockSnapshot.Scratch();var biomes=new byte[256];var surveys=new SurfaceSurvey[256];var palette=AdvancedWorldAdapter.ResolveBlocks();
   for(int z=0;z<16;z++)
   {
    token.ThrowIfCancellationRequested();for(int x=0;x<16;x++)
    {
     int i=z*16+x,at=i*256;var column=SurfaceSurvey.Column(source,chunk.X*16+x,chunk.Z*16+z,out surveys[i]);biomes[i]=BiomeId(column.Biome);float height=surveys[i].Ground.Height;
     for(int y=0;y<256;y++){bool earth=y<=column.Height;blocks[at+y]=new StaticVoxel{Raw=earth?palette[(int)column.At(y)].rawData:0,Density=CoherentTerrainProvider.Density(height,y,earth)};}
    }
   }
   if(source.Hydrology!=null){var concrete=Block.GetBlockValue("bridgeConcreteBlock",false);if(concrete.isair)throw new InvalidOperationException("Missing verified bridge block");for(int z=0;z<16;z++)for(int x=0;x<16;x++){var plan=Plan(ref surveys[z*16+x]);int ground=surveys[z*16+x].Ground.HeightByte;if(plan.Bridge){int above=StaticBlockSnapshot.Index(x,plan.DeckY+1,z);if(new BlockValue{rawData=blocks[above].Raw}.isTerrain)blocks[above]=new StaticVoxel{Density=MarchingCubes.DensityAir};}if(plan.Bridge)for(int y=plan.Support?Math.Max(3,Math.Min(ground,plan.DeckY)):plan.DeckY;y<=Math.Min(255,plan.DeckY+(plan.Rail?1:0));y++)blocks[StaticBlockSnapshot.Index(x,y,z)]=new StaticVoxel{Raw=concrete.rawData,Density=MarchingCubes.DensityAir};if(plan.Wet)for(int y=ground+1;y<Math.Min(255,Math.Ceiling(plan.WaterHeight));y++){int i=StaticBlockSnapshot.Index(x,y,z);if(blocks[i].Raw==0){var v=blocks[i];v.WaterMass=(ushort)NativeHydrology.WaterAt(plan,y).GetMass();blocks[i]=v;}}}}
   // The rules of Prefab.CopyBlocksIntoChunkNoEntities, so that a planned chunk has the blocks the loaded one will have.
   Chunk place=null;foreach(var lot in ChunkLots(source,chunk))
   {
    var descriptor=VanillaPrefabCatalog.Choose(lot,source.Terrain.Profile.Seed);long ox=lot.X-descriptor.Width/2,oz=lot.Z-descriptor.Depth/2;if(ox>=chunk.X*16+16||ox+descriptor.Width<=chunk.X*16||oz>=chunk.Z*16+16||oz+descriptor.Depth<=chunk.Z*16)continue;var p=Template(descriptor);int oy=lot.GroundY+descriptor.YOffset+1;
    for(int z=0;z<16;z++)for(int x=0;x<16;x++)
    {
     long px=chunk.X*16+x-ox,pz=chunk.Z*16+z-oz;if(px<0||pz<0||px>=descriptor.Width||pz>=descriptor.Depth)continue;token.ThrowIfCancellationRequested();int column=StaticBlockSnapshot.Index(x,0,z),ground=254;while(ground>0&&!new BlockValue{rawData=blocks[column+ground].Raw}.isTerrain)ground--;var soil=blocks[column+ground].Raw;
     for(int y=0;y<descriptor.Height;y++)
     {
      int wy=oy+y;if(wy<0||wy>=255)continue;var value=p.GetBlock((int)px,y,(int)pz);bool sleeper=value.Block.IsSleeperBlock;if(sleeper)value=BlockValue.Air;if(value.type==p.terrainFillerType)value=new BlockValue{rawData=soil};
      var old=blocks[column+wy];var before=new BlockValue{rawData=old.Raw};sbyte density=p.GetDensity((int)px,y,(int)pz);
      if(value.type==p.terrainFiller2Type){if(before.isTerrain){value=before;density=old.Density;}else{value=BlockValue.Air;density=MarchingCubes.DensityAir;if(wy>0&&new BlockValue{rawData=blocks[column+wy-1].Raw}.isTerrain)density=(sbyte)(MarchingCubes.DensityAir+blocks[column+wy-1].Density);}}
      // The game draws one of the possible blocks by chance when it loads the chunk. Until then one of them stands here, always the same.
      if(BlockPlaceholderMap.Instance.IsReplaceableBlockType(value)){if(place==null){place=new Chunk{X=checked((int)chunk.X),Z=checked((int)chunk.Z)};for(int i=0;i<256;i++)place.SetBiomeId(i&15,i>>4,biomes[i]);}value=BlockPlaceholderMap.Instance.Replace(value,null,place,x,wy,z,FastTags<TagGroup.Global>.none,false,true);}
      bool earth=value.isTerrain;if(density==0)density=earth?MarchingCubes.DensityTerrain:value.Block.shape.IsSolidCube&&wy<=ground?(sbyte)1:MarchingCubes.DensityAir;
      if(p.yOffset==0&&(density>=0&&old.Density>=0&&(old.Density!=MarchingCubes.DensityAir/2||value.Block.IsTerrainDecoration&&!p.bCopyAirBlocks)||density<0&&old.Density<0&&old.Density!=MarchingCubes.DensityTerrain/2))density=old.Density;
      var water=p.GetWater((int)px,y,(int)pz);if(!p.bCopyAirBlocks&&value.isair&&y>=-p.yOffset&&!water.HasMass())continue;
      if(!before.isTerrain&&!before.isair&&(before.ischild||before.type==value.type)){old.Density=density;blocks[column+wy]=old;continue;}
      blocks[column+wy]=new StaticVoxel{Raw=value.rawData,Damage=value.damage,Textures=sleeper?old.Textures:p.GetTexture((int)px,y,(int)pz)[0],Density=density,WaterMass=(ushort)water.GetMass()};
     }
    }
   }
   if(source.Features){var planner=new IweDecorationPlanner(source);foreach(var layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground})foreach(var item in planner.Plan(chunk.X*16,chunk.Z*16,16,16,layer)){var value=Block.GetBlockValue(layer==DecorationLayer.Canopy?"IWE_"+item.BlockName:item.BlockName,false);if(value.isair)throw new InvalidOperationException("Missing native static vegetation block");int x=(int)(item.X-chunk.X*16),z=(int)(item.Z-chunk.Z*16);var offsets=value.Block.isMultiBlock?value.Block.multiBlockPos.pos:new[]{Vector3i.zero};bool fits=true;foreach(var o in offsets){if(o.x!=0||o.z!=0||item.Y+o.y<1||item.Y+o.y>254||!new BlockValue{rawData=blocks[StaticBlockSnapshot.Index(x,item.Y+o.y,z)].Raw}.isair){fits=false;break;}}if(!fits)continue;foreach(var o in offsets){var b=value;if(o.y!=0){b.ischild=true;b.parentx=0;b.parenty=-o.y;b.parentz=0;}int at=StaticBlockSnapshot.Index(x,item.Y+o.y,z);var existing=blocks[at];existing.Raw=b.rawData;blocks[at]=existing;}}}
   System.Threading.Interlocked.Increment(ref Generated);var result=new StaticBlockSnapshot(chunk,blocks,biomes,0,Generation);token.ThrowIfCancellationRequested();StaticBlockLodService.CacheGenerated(result,source);return result;
  }
#if IWE_TERRAIN_CLIENT
  private static readonly Dictionary<int,LodMass> masses=new Dictionary<int,LodMass>();
  /// <summary>Outline of an installed prefab for the distant view, read once from its blocks. Null if it cannot be loaded.</summary>
  public static LodMass Mass(int entry)
  {
   LodMass mass;lock(masses)if(masses.TryGetValue(entry,out mass))return mass;var source=AdvancedWorldAdapter.Source;var descriptor=TraderSettings.Resolve(entry,source==null?null:source.Settings);if(descriptor==null)return null;
   try{var p=Template(descriptor);mass=BuildingTones.Read(p);}catch(InvalidOperationException error){mass=null;InfiniteWorld.Bridge.GameLog.Info("IWE_LOD_MASS_UNAVAILABLE "+descriptor.Name+" "+error.Message);}
   lock(masses)masses[entry]=mass;return mass;
  }
  /// <summary>Saved chunk as the distant view needs it: ground, textures, water, trees and structures.</summary>
  public static LodChunkEdit Edit(StaticBlockSnapshot snapshot)
  {
   var edit=new LodChunkEdit{Heights=new float[256],Layers=new byte[256]};bool wet=false;var water=new float[256];
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)
   {
    int i=z*16+x;water[i]=float.NaN;for(int y=254;y>0;y--){var v=snapshot.At(x,y,z);var block=new BlockValue{rawData=v.Raw};if(block.isair||!block.isTerrain)continue;var above=snapshot.At(x,y+1,z);edit.Heights[i]=v.Density<0&&above.Density>0?y+(-v.Density)/(float)(above.Density-v.Density)-.5f:y;int layer=Block.list[block.type].TerrainTAIndex;if(layer<0||layer>255)throw new InvalidOperationException("Native terrain layer is not byte-addressable");edit.Layers[i]=(byte)layer;break;}
    for(int y=254;y>=0;y--){var mass=snapshot.At(x,y,z).WaterMass;if(mass<=195)continue;water[i]=y+new WaterValue(mass).GetMassPercent();wet=true;break;}
   }
   if(wet)edit.Water=water;var trees=StaticObjectLod.Extract(snapshot).Where(r=>r.Kind==1).Select(r=>new{r.X,r.Z,Species=LodSpecies.Find(new BlockValue{rawData=r.Raw}.Block.GetBlockName())}).Where(r=>r.Species>=0).ToArray();
   edit.TreeX=trees.Select(r=>(byte)r.X).ToArray();edit.TreeZ=trees.Select(r=>(byte)r.Z).ToArray();edit.TreeSpecies=trees.Select(r=>(byte)r.Species).ToArray();var structure=LodMass.Read(16,255,16,(x,y,z,side)=>{var v=snapshot.At(x,y,z);return BuildingTones.Tone(new BlockValue{rawData=v.Raw},v.Textures,side);},(x,y,z)=>BuildingTones.Form(new BlockValue{rawData=snapshot.At(x,y,z).Raw}));if(structure.Top.Any(v=>v>0))edit.Mass=structure;return edit;
  }
#endif
 }
}

