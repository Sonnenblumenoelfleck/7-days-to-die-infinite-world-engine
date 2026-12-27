#if IWE_TERRAIN_SERVER
using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class CityPoiRegistry
 {
  private static readonly object gate=new object(),pendingGate=new object();private static DynamicPrefabDecorator owner;private static PoiSpatialIndex index;private static string counterPath,profile;private static int nextId;
  private static readonly Dictionary<string,PrefabInstance> active=new Dictionary<string,PrefabInstance>();
  private static readonly Dictionary<string,Prefab> templates=new Dictionary<string,Prefab>();
  private static readonly Dictionary<ChunkCoordinate,Dictionary<string,PoiMetadataFrame>> regions=new Dictionary<ChunkCoordinate,Dictionary<string,PoiMetadataFrame>>();
  private static readonly RecencyOrder<string> order=new RecencyOrder<string>();
  // Places of cities where players are now must not displace each other. Vanilla maps register numbers of this size.
  private const int MaximumActive=2048;private static readonly Dictionary<ChunkCoordinate,ChunkCoordinate> pending=new Dictionary<ChunkCoordinate,ChunkCoordinate>();private static bool worker;private static Task running;private static int epoch;private static readonly Dictionary<ChunkCoordinate,long> requested=new Dictionary<ChunkCoordinate,long>();private static readonly Queue<ChunkCoordinate> requestOrder=new Queue<ChunkCoordinate>();private static volatile PoiMetadataFrame[] publicSnapshot=new PoiMetadataFrame[0];
  public static long Version{get;private set;}
  public static int ActiveCount{get{lock(gate)return active.Count;}}
  public static PrefabInstance Find(string id){lock(gate){PrefabInstance p;return active.TryGetValue(id,out p)?p:null;}}
  private static ChunkCoordinate Region(long x,long z){return new ChunkCoordinate(CoordinateConverter.FloorDivide(x,1024),CoordinateConverter.FloorDivide(z,1024));}
  /// <summary>Called when a world starts. Damaged identities are found here, before anybody can enter the affected region.</summary>
  public static void Open(ChunkProviderGenerateWorld provider)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;ServerHealth.Current.Track("poiRegions",ledger);ServerHealth.Current.Gauge("poiQueue",()=>{lock(pendingGate)return pending.Count;});
   lock(gate){Bind(provider);GameLog.Info("POI_INDEX_VERIFIED partitions="+index.Verify());}
  }
  private static readonly WorkLedger<ChunkCoordinate> ledger=new WorkLedger<ChunkCoordinate>(new RetryPolicy(4,5000,60000,300000,3),256,0);private const int StopLimitMs=15000;
  private static void Bind(ChunkProviderGenerateWorld provider)
  {
   if(object.ReferenceEquals(owner,provider.prefabDecorator))return;owner=provider.prefabDecorator;if(owner==null)throw new InvalidOperationException("Native prefab decorator unavailable");active.Clear();templates.Clear();regions.Clear();order.Clear();var source=AdvancedWorldAdapter.Source;profile=AdvancedWorldProfile.Fingerprint(source.Terrain.Profile,true,source.CityDensity,source.Settings);string root=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE/poi-index-v2");index=new PoiSpatialIndex(root,profile);counterPath=Path.Combine(root,"native-id-counter");nextId=owner.id;if(File.Exists(counterPath)){var lines=File.ReadAllLines(counterPath);if(lines.Length!=3||lines[0]!="IWE-POI-IDS-1"||lines[1]!=profile)throw new InvalidDataException("Native POI allocator profile mismatch");int stored;if(!int.TryParse(lines[2],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out stored))throw new InvalidDataException("Native POI allocator is damaged. It was left unchanged.");nextId=Math.Max(nextId,stored);}owner.id=Math.Max(owner.id,nextId);
  }
  private static int Allocate(){int id=Math.Max(nextId,owner.id);nextId=checked(id+1);AtomicFile.WriteText(counterPath,"IWE-POI-IDS-1\n"+profile+"\n"+nextId.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n");owner.id=Math.Max(owner.id,nextId);return id;}
  private static Prefab Template(VanillaPrefabDescriptor descriptor)
  {
   string key=descriptor.Name+":"+descriptor.Rotation;Prefab p;if(templates.TryGetValue(key,out p))return p;p=new Prefab();if(!p.Load(descriptor.Name,true,true,false,false))throw new InvalidOperationException("Missing original city prefab "+descriptor.Name);if(descriptor.Rotation!=0)p.RotateY(false,descriptor.Rotation);
   if(p.size!=new Vector3i(descriptor.Width,descriptor.Height,descriptor.Depth)||p.DifficultyTier!=descriptor.Tier||p.yOffset!=descriptor.YOffset||!p.Tags.Equals(NativePoiSync.PoiTagsForMetadata(descriptor.Tags))||!p.questTags.Equals(NativePoiSync.QuestTagsForMetadata(descriptor.QuestTags))||p.bTraderArea)throw new InvalidDataException("Original city prefab metadata differs: "+descriptor.Name+" size="+p.size+" tier="+p.DifficultyTier+" offset="+p.yOffset+" tags="+p.tags+" quests="+p.questTags+" expected="+descriptor.Tags+"/"+descriptor.QuestTags+" trader="+p.bTraderArea);
   for(int z=0;z<p.size.z;z++)for(int x=0;x<p.size.x;x++){int top=-1;string material="terrainFiller";for(int y=0;y<p.size.y;y++){var block=p.GetBlock(x,y,z);if(block.isTerrain){top=y;material=block.Block.GetBlockName();}}var expected=descriptor.Surface(x,z);if(top!=descriptor.TerrainOffset(x,z)||material!=(expected.HasValue?AdvancedWorldGenerator.BlockNames[(int)expected.Value]:"terrainFiller"))throw new InvalidDataException("Original city prefab terrain summary changed");}
   if(templates.Count>=24)templates.Remove(templates.Keys.OrderBy(k=>k,StringComparer.Ordinal).First());templates.Add(key,p);GameLog.Info("PP4_PREFAB_TEMPLATE name="+descriptor.Name+" rotation="+descriptor.Rotation+" tier="+descriptor.Tier+" savedTileEntities="+p.tileEntities.Count+" sleepers="+descriptor.SleeperVolumes+" originalTags="+p.tags);return p;
  }
  // Caller holds the lock. Being asked for keeps a place registered.
  private static bool Known(string id){if(!active.ContainsKey(id))return false;order.Touch(id);return true;}
  private static PrefabInstance Register(string id,long x,int y,long z,Prefab prefab,byte rotation)
  {
   PrefabInstance instance;if(Known(id))return active[id];
   if(x<NativeCoordinateWindow.MinimumNativeBlock||z<NativeCoordinateWindow.MinimumNativeBlock||(decimal)x+prefab.size.x>NativeCoordinateWindow.NativeBlockLimit||(decimal)z+prefab.size.z>NativeCoordinateWindow.NativeBlockLimit)return null;
   var record=index.Find(id,x,z);int nativeId=record==null?Allocate():record.NativeId;var existing=owner.GetPrefab(nativeId);if(existing!=null&&(existing.location.Name!=prefab.location.Name||existing.boundingBoxPosition!=new Vector3i(checked((int)x),y,checked((int)z))||existing.rotation!=rotation))throw new InvalidOperationException("Native POI ID collision while loading "+id);owner.id=Math.Max(owner.id,checked(nativeId+1));
   instance=existing??new PrefabInstance(nativeId,prefab.location,new Vector3i(checked((int)x),y,checked((int)z)),rotation,prefab,0);
   // General gameplay/finder registration. Quest/trader candidate publication is
   // intentionally withheld until reset semantics are verified for this world.
   // Its record is durable before the engine knows the place: a failed write leaves no place without an identity.
   record=new GlobalPoiRecord{Id=id,Prefab=prefab.location.Name,Tags=prefab.tags.ToString(),QuestTags=prefab.questTags.ToString(),X=x,Z=z,Y=y,Width=prefab.size.x,Height=prefab.size.y,Depth=prefab.size.z,NativeId=nativeId,Tier=prefab.DifficultyTier,Rotation=rotation};index.Put(record);if(existing==null)owner.AddWorldPrefab(instance,false);
   if(active.Count>=MaximumActive){string evict;order.TryOldest(out evict);order.Remove(evict);var old=active[evict];owner.RemoveWorldPrefab(old);active.Remove(evict);var key=Region(old.boundingBoxPosition.x,old.boundingBoxPosition.z);Dictionary<string,PoiMetadataFrame> rows;if(regions.TryGetValue(key,out rows)){rows.Remove(evict);if(rows.Count==0)regions.Remove(key);}}
   active.Add(id,instance);order.Touch(id);var region=Region(x,z);Dictionary<string,PoiMetadataFrame> entries;if(!regions.TryGetValue(region,out entries)){entries=new Dictionary<string,PoiMetadataFrame>();regions.Add(region,entries);}entries[id]=new PoiMetadataFrame{Id=id,Prefab=record.Prefab,Tags=record.Tags,QuestTags=record.QuestTags,X=x,Z=z,Y=y,Width=record.Width,Height=record.Height,Depth=record.Depth,Tier=record.Tier,Rotation=rotation};
   Version++;publicSnapshot=regions.Values.SelectMany(r=>r.Values).ToArray();
   GameLog.Info("PP4_POI_REGISTERED id="+id+" nativeId="+nativeId+" prefab="+prefab.location.Name+" tier="+prefab.DifficultyTier+" rotation="+rotation+" position="+instance.boundingBoxPosition+" questCandidates=false metadataPersisted=true");return instance;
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
  public static void Prepare(ChunkProviderGenerateWorld provider,long blockX,long blockZ)
  {
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;lock(gate){Bind(provider);foreach(var rural in KnownRural(source,blockX,blockZ)){var lot=rural.Lot;var descriptor=VanillaPrefabCatalog.Choose(lot,source.Terrain.Profile.Seed);if(!Known(lot.Id))Register(lot.Id,lot.X-descriptor.Width/2,lot.GroundY+descriptor.YOffset+1,lot.Z-descriptor.Depth/2,Template(descriptor),(byte)descriptor.Rotation);}
    var city=source.Settlements.Plan(CoordinateConverter.FloorDivide(blockX,IweSettlementPlanner.CellSize),CoordinateConverter.FloorDivide(blockZ,IweSettlementPlanner.CellSize));if(!city.Accepted)return;
    foreach(var lot in city.Lots.Where(l=>l.Occupied)){var descriptor=VanillaPrefabCatalog.Choose(lot,source.Terrain.Profile.Seed);long x=lot.X-descriptor.Width/2,z=lot.Z-descriptor.Depth/2;
     // Register the whole city's public identity once it is discovered, without
     // generating any remote blocks/chunks. Native copying remains chunk-clipped.
     if(!Known(lot.Id))Register(lot.Id,x,lot.GroundY+descriptor.YOffset+1,z,Template(descriptor),(byte)descriptor.Rotation);
    }
   }
  }
  public static void Stop(){Task task;lock(pendingGate){epoch++;pending.Clear();requested.Clear();requestOrder.Clear();task=running;}
   // The worker ends after its current region. If a disk hangs, shutdown goes on without it; the next world binds to its own provider anyway.
   if(task!=null&&!task.Wait(StopLimitMs)){ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("poi-registry-stop",recovery:"worker-left-behind"),new TimeoutException("POI registry worker still busy"));return;}
   ledger.Clear();lock(pendingGate){worker=false;running=null;}lock(gate){owner=null;index=null;active.Clear();templates.Clear();regions.Clear();order.Clear();publicSnapshot=new PoiMetadataFrame[0];}}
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
   // Immutable bounded active snapshot: no disk or registry writer lock on the
   // main networking thread. The disk index supplies global partitioned queries.
   return publicSnapshot.Where(p=>Math.Abs((decimal)p.X-x)<=radius&&Math.Abs((decimal)p.Z-z)<=radius).OrderBy(p=>{decimal dx=(decimal)p.X-x,dz=(decimal)p.Z-z;return dx*dx+dz*dz;}).ToArray();
  }
 }
}
#endif
