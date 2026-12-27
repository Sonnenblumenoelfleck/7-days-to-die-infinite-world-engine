#if IWE_TERRAIN_SERVER
using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class CityPoiRegistry
 {
  // Lock rule: pendingGate and templateGate are held for table access only. Every changing call into the engine goes through the lane, which has a
  // waiting limit, and no other IWE lock is held during it. The game may therefore call IWE, or hold its own locks, while a place is registered.
  private static readonly object pendingGate=new object(),templateGate=new object(),bindGate=new object();
  private const int NativeWaitMs=5000,MaximumActive=2048;private static readonly NativeLane lane=new NativeLane(NativeWaitMs);
  // Places of cities where players are now must not displace each other. Vanilla maps register numbers of this size.
  private static readonly PlaceRegistry<PrefabInstance,PoiMetadataFrame> places=new PlaceRegistry<PrefabInstance,PoiMetadataFrame>(lane,MaximumActive,(e,id)=>ServerHealth.Current.Report(new FaultContext("poi-removal","place:"+id,"native-entry-left"),e));
  /// <summary>Everything that belongs to one world. A new world gets a new object; work for the old one finds itself refused.</summary>
  private sealed class Binding
  {
   public DynamicPrefabDecorator Owner;public PoiSpatialIndex Index;public string CounterPath,Profile;public int NextId,World;
   // Inside the lane only.
   public int Allocate(){int id=Math.Max(NextId,Owner.id);NextId=checked(id+1);AtomicFile.WriteText(CounterPath,"IWE-POI-IDS-1\n"+Profile+"\n"+NextId.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n");Owner.id=Math.Max(Owner.id,NextId);return id;}
  }
  private static volatile Binding binding;private static readonly Dictionary<string,Prefab> templates=new Dictionary<string,Prefab>();
  // One place that cannot be registered is asked for again after a delay and does not keep the others from being registered.
  private static readonly WorkLedger<string> placeFaults=new WorkLedger<string>(new RetryPolicy(4,5000,60000,300000,3),1024,0);
  private static readonly Dictionary<ChunkCoordinate,ChunkCoordinate> pending=new Dictionary<ChunkCoordinate,ChunkCoordinate>();private static bool worker;private static Task running;private static int epoch;private static readonly Dictionary<ChunkCoordinate,long> requested=new Dictionary<ChunkCoordinate,long>();private static readonly Queue<ChunkCoordinate> requestOrder=new Queue<ChunkCoordinate>();
  public static long Version{get{return places.Version;}}
  public static int ActiveCount{get{return places.Count;}}
  public static PrefabInstance Find(string id){return places.Find(id);}
  private static ChunkCoordinate Region(long x,long z){return new ChunkCoordinate(CoordinateConverter.FloorDivide(x,1024),CoordinateConverter.FloorDivide(z,1024));}
  /// <summary>Called when a world starts. Damaged identities are found here, before anybody can enter the affected region.</summary>
  public static void Open(ChunkProviderGenerateWorld provider)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;ServerHealth.Current.Track("poiRegions",ledger);ServerHealth.Current.Track("poiPlaces",placeFaults);ServerHealth.Current.Gauge("poiQueue",()=>{lock(pendingGate)return pending.Count;});ServerHealth.Current.Gauge("poiActive",()=>places.Count);ServerHealth.Current.Gauge("poiNativeTimeouts",()=>lane.Timeouts);
   GameLog.Info("POI_INDEX_VERIFIED partitions="+Bind(provider).Index.Verify());
  }
  private static readonly WorkLedger<ChunkCoordinate> ledger=new WorkLedger<ChunkCoordinate>(new RetryPolicy(4,5000,60000,300000,3),256,0);private const int StopLimitMs=15000;
  // Reads files only; the engine is not called here.
  private static Binding Bind(ChunkProviderGenerateWorld provider)
  {
   var current=binding;if(current!=null&&object.ReferenceEquals(current.Owner,provider.prefabDecorator))return current;
   lock(bindGate)
   {
    current=binding;if(current!=null&&object.ReferenceEquals(current.Owner,provider.prefabDecorator))return current;var owner=provider.prefabDecorator;if(owner==null)throw new InvalidOperationException("Native prefab decorator unavailable");
    var source=AdvancedWorldAdapter.Source;string profile=AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,true,source.CityDensity,source.Settings),root=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE/poi-index-v2"),counter=Path.Combine(root,"native-id-counter");
    var next=new Binding{Owner=owner,Index=new PoiSpatialIndex(root,profile),CounterPath=counter,Profile=profile,NextId=owner.id};
    if(File.Exists(counter)){var lines=File.ReadAllLines(counter);if(lines.Length!=3||lines[0]!="IWE-POI-IDS-1"||lines[1]!=profile)throw new InvalidDataException("Native POI allocator profile mismatch");int stored;if(!int.TryParse(lines[2],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out stored))throw new InvalidDataException("Native POI allocator is damaged. It was left unchanged.");next.NextId=Math.Max(next.NextId,stored);}
    owner.id=Math.Max(owner.id,next.NextId);lock(templateGate)templates.Clear();placeFaults.Clear();next.World=places.Open();binding=next;return next;
   }
  }
  private static Prefab Template(VanillaPrefabDescriptor descriptor)
  {
   // Loaded without a lock. Two threads may load the same file; the first result is used by both.
   string key=descriptor.Name+":"+descriptor.Rotation;Prefab p,first;lock(templateGate)if(templates.TryGetValue(key,out p))return p;p=new Prefab();if(!p.Load(descriptor.Name,true,true,false,false))throw new InvalidOperationException("Missing original city prefab "+descriptor.Name);if(descriptor.Rotation!=0)p.RotateY(false,descriptor.Rotation);
   if(p.size!=new Vector3i(descriptor.Width,descriptor.Height,descriptor.Depth)||p.DifficultyTier!=descriptor.Tier||p.yOffset!=descriptor.YOffset||!p.Tags.Equals(NativePoiSync.PoiTagsForMetadata(descriptor.Tags))||!p.questTags.Equals(NativePoiSync.QuestTagsForMetadata(descriptor.QuestTags))||p.bTraderArea)throw new InvalidDataException("Original city prefab metadata differs: "+descriptor.Name+" size="+p.size+" tier="+p.DifficultyTier+" offset="+p.yOffset+" tags="+p.tags+" quests="+p.questTags+" expected="+descriptor.Tags+"/"+descriptor.QuestTags+" trader="+p.bTraderArea);
   for(int z=0;z<p.size.z;z++)for(int x=0;x<p.size.x;x++){int top=-1;string material="terrainFiller";for(int y=0;y<p.size.y;y++){var block=p.GetBlock(x,y,z);if(block.isTerrain){top=y;material=block.Block.GetBlockName();}}var expected=descriptor.Surface(x,z);if(top!=descriptor.TerrainOffset(x,z)||material!=(expected.HasValue?AdvancedWorldGenerator.BlockNames[(int)expected.Value]:"terrainFiller"))throw new InvalidDataException("Original city prefab terrain summary changed");}
   lock(templateGate){if(templates.TryGetValue(key,out first))return first;if(templates.Count>=24)templates.Remove(templates.Keys.OrderBy(k=>k,StringComparer.Ordinal).First());templates.Add(key,p);}GameLog.Info("PP4_PREFAB_TEMPLATE name="+descriptor.Name+" rotation="+descriptor.Rotation+" tier="+descriptor.Tier+" savedTileEntities="+p.tileEntities.Count+" sleepers="+descriptor.SleeperVolumes+" originalTags="+p.tags);return p;
  }
  private static bool Addressable(long x,long z,int width,int depth){return x>=NativeCoordinateWindow.MinimumNativeBlock&&z>=NativeCoordinateWindow.MinimumNativeBlock&&(decimal)x+width<=NativeCoordinateWindow.NativeBlockLimit&&(decimal)z+depth<=NativeCoordinateWindow.NativeBlockLimit;}
  // Runs inside the lane, at most once per place. Its record is durable before the engine knows the place: a failed write leaves no place without an identity.
  private static PlaceEntry<PrefabInstance,PoiMetadataFrame> Create(Binding world,string id,long x,int y,long z,Prefab prefab,byte rotation)
  {
   var owner=world.Owner;var position=new Vector3i(checked((int)x),y,checked((int)z));var record=world.Index.Find(id,x,z);int nativeId=record==null?world.Allocate():record.NativeId;var existing=owner.GetPrefab(nativeId);
   if(existing!=null&&(existing.location.Name!=prefab.location.Name||existing.boundingBoxPosition!=position||existing.rotation!=rotation))throw new InvalidOperationException("Native POI ID collision while loading "+id);owner.id=Math.Max(owner.id,checked(nativeId+1));
   var instance=existing??new PrefabInstance(nativeId,prefab.location,position,rotation,prefab,0);
   // General gameplay/finder registration. Quest/trader candidate publication is
   // intentionally withheld until reset semantics are verified for this world.
   record=new GlobalPoiRecord{Id=id,Prefab=prefab.location.Name,Tags=prefab.tags.ToString(),QuestTags=prefab.questTags.ToString(),X=x,Z=z,Y=y,Width=prefab.size.x,Height=prefab.size.y,Depth=prefab.size.z,NativeId=nativeId,Tier=prefab.DifficultyTier,Rotation=rotation};world.Index.Put(record);if(existing==null)owner.AddWorldPrefab(instance,false);
   GameLog.Info("PP4_POI_REGISTERED id="+id+" nativeId="+nativeId+" prefab="+prefab.location.Name+" tier="+prefab.DifficultyTier+" rotation="+rotation+" position="+instance.boundingBoxPosition+" questCandidates=false metadataPersisted=true");
   return new PlaceEntry<PrefabInstance,PoiMetadataFrame>(instance,new PoiMetadataFrame{Id=id,Prefab=record.Prefab,Tags=record.Tags,QuestTags=record.QuestTags,X=x,Z=z,Y=y,Width=record.Width,Height=record.Height,Depth=record.Depth,Tier=record.Tier,Rotation=rotation});
  }
  // A place beyond the native range is left out.
  private static void Register(Binding world,SettlementLot lot,VanillaPrefabDescriptor descriptor)
  {
   if(places.Known(lot.Id))return;long x=lot.X-descriptor.Width/2,z=lot.Z-descriptor.Depth/2;if(!Addressable(x,z,descriptor.Width,descriptor.Depth))return;var prefab=Template(descriptor);
   places.Register(world.World,lot.Id,()=>Create(world,lot.Id,x,lot.GroundY+descriptor.YOffset+1,z,prefab,(byte)descriptor.Rotation),old=>world.Owner.RemoveWorldPrefab(old));
  }
  // The chunk itself needs only the places that touch it. The rest of the region,
  // used by quests and maps, is planned in the background and registered by the
  // next chunk, so entering a new region does not stall native generation.
  private static readonly HashSet<ChunkCoordinate> planning=new HashSet<ChunkCoordinate>();
  private static RuralPoiPlan[] KnownRural(AdvancedWorldGenerator source,long x,long z)
  {
   long cx=CoordinateConverter.FloorDivide(x,4096),cz=CoordinateConverter.FloorDivide(z,4096);if(source.RuralPois.Planned(cx,cz))return source.RuralPois.Nearby(x,z);
   var key=new ChunkCoordinate(cx,cz);bool start;lock(planning)start=planning.Count<4&&planning.Add(key);if(start)System.Threading.ThreadPool.QueueUserWorkItem(_=>{try{source.RuralPois.Nearby(x,z);}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.Report(new FaultContext("poi-region-planning","cell:"+cx+","+cz,"next-chunk"),e);}finally{lock(planning)planning.Remove(key);}});
   return source.RuralPois.Touching(x,z,x-64,z-64,x+79,z+79);
  }
  /// <summary>The places that cover this chunk are registered when it returns; otherwise it throws and the chunk is asked for again.
  /// All others of the city and region are registered on the way. One that fails is reported and delayed.</summary>
  public static void Prepare(ChunkProviderGenerateWorld provider,long blockX,long blockZ)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;var world=Bind(provider);var lots=KnownRural(source,blockX,blockZ).Select(r=>r.Lot).ToList();
   var city=source.Settlements.Plan(CoordinateConverter.FloorDivide(blockX,IweSettlementPlanner.CellSize),CoordinateConverter.FloorDivide(blockZ,IweSettlementPlanner.CellSize));
   // The whole city's public identity is registered once it is discovered, without
   // generating any remote blocks/chunks. Native copying remains chunk-clipped.
   if(city.Accepted)lots.AddRange(city.Lots.Where(l=>l.Occupied));
   var rows=lots.Select(l=>{var d=VanillaPrefabCatalog.Choose(l,source.Terrain.Profile.Seed);long x=l.X-d.Width/2,z=l.Z-d.Depth/2;return new{Lot=l,Descriptor=d,Needed=x<blockX+16&&x+d.Width>blockX&&z<blockZ+16&&z+d.Depth>blockZ};}).ToArray();
   foreach(var row in rows.Where(r=>r.Needed))Register(world,row.Lot,row.Descriptor);
   long now=ServerHealth.ProcessClock();
   foreach(var row in rows.Where(r=>!r.Needed))
   {
    if(!places.Current(world.World))return;string id=row.Lot.Id;if(places.Known(id)||!placeFaults.TryQueue(id,now))continue;
    try{Register(world,row.Lot,row.Descriptor);placeFaults.Release(id);}
    // The lane is busy with a call that does not end: the chunk goes on, the rest follows with the next one.
    catch(TimeoutException e){placeFaults.Fail(id,now,"TimeoutException");ServerHealth.Current.Report(new FaultContext("poi-native-wait","place:"+id,"next-chunk"),e);return;}
    catch(Exception e)when(FaultPolicy.Handleable(e)&&FaultPolicy.Classify(e)!=FaultScope.Critical){var state=placeFaults.Fail(id,now,FaultPolicy.Root(e).GetType().Name);ServerHealth.Current.Report(new FaultContext("poi-registration","place:"+id+" prefab:"+row.Descriptor.Name,state.ToString(),placeFaults.FailureCount(id)),e);}
   }
  }
  public static void Stop(){Task task;lock(pendingGate){epoch++;pending.Clear();requested.Clear();requestOrder.Clear();task=running;}
   // From here a registration that is still running has no effect any more.
   places.Close();binding=null;
   // The worker ends after its current region. If a disk hangs, shutdown goes on without it; the next world binds to its own provider anyway.
   if(task!=null&&!task.Wait(StopLimitMs)){ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("poi-registry-stop",recovery:"worker-left-behind"),new TimeoutException("POI registry worker still busy"));return;}
   ledger.Clear();lock(pendingGate){worker=false;running=null;}lock(templateGate)templates.Clear();placeFaults.Clear();}
  // Newest wish first. Wanted regions renew their request every five seconds, so an
  // older one belongs to a place everybody has left, for example by teleport.
  private static bool Next(out ChunkCoordinate center)
  {
   long now=System.Diagnostics.Stopwatch.GetTimestamp();foreach(var row in pending.OrderByDescending(r=>Stamp(r.Key)).ToArray()){pending.Remove(row.Key);if(now-Stamp(row.Key)>System.Diagnostics.Stopwatch.Frequency*15)continue;center=row.Value;return true;}center=default(ChunkCoordinate);return false;
  }
  private static long Stamp(ChunkCoordinate region){long stamp;return requested.TryGetValue(region,out stamp)?stamp:0;}
  public static void Request(ChunkProviderGenerateWorld provider,ChunkCoordinate center)
  {
   int generation;lock(pendingGate){var key=Region(checked(center.X*16),checked(center.Z*16));long stamp=System.Diagnostics.Stopwatch.GetTimestamp(),previous;if(requested.TryGetValue(key,out previous)&&(stamp-previous)<System.Diagnostics.Stopwatch.Frequency*5)return;if(pending.Count>=16&&!pending.ContainsKey(key))return;if(!requested.ContainsKey(key)){if(requested.Count==64)requested.Remove(requestOrder.Dequeue());requestOrder.Enqueue(key);}requested[key]=stamp;pending[key]=center;if(worker)return;worker=true;generation=epoch;
    running=Task.Run(()=>{while(true){ChunkCoordinate item;lock(pendingGate){if(generation!=epoch||pending.Count==0){worker=false;return;}if(!Next(out item)){worker=false;return;}}
      // One region can fail while the others are served; it is asked again only after its delay and not without end.
      var at=Region(checked(item.X*16),checked(item.Z*16));if(!ledger.TryQueue(at,ServerHealth.ProcessClock()))continue;
      try{Prepare(provider,checked(item.X*16),checked(item.Z*16));ledger.Activate(at);ledger.Release(at);}
      catch(Exception e)when(FaultPolicy.Handleable(e)){var state=ledger.Fail(at,ServerHealth.ProcessClock(),e.GetType().Name);ServerHealth.Current.Report(new FaultContext("PP4_POI_REGISTRY_FAILED","region:"+at.X+","+at.Z,state.ToString(),ledger.FailureCount(at)),e);}
    }});
   }
  }
  public static PoiMetadataFrame[] Nearby(long x,long z,int radius=2048)
  {
   // Immutable bounded active snapshot: no disk access and no waiting for the
   // engine on the main networking thread. The disk index supplies global partitioned queries.
   return places.View().Where(p=>Math.Abs((decimal)p.X-x)<=radius&&Math.Abs((decimal)p.Z-z)<=radius).OrderBy(p=>{decimal dx=(decimal)p.X-x,dz=(decimal)p.Z-z;return dx*dx+dz*dz;}).ToArray();
  }
 }
}
#endif
