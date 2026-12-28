#if IWE_TERRAIN_SERVER
using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class CityPoiRegistry
 {
  // Lock rule: pendingGate and templateGate are held for table access only. Every changing call into the engine goes through the lane, which has a
  // waiting limit, and no other IWE lock is held during it. The game may therefore call IWE, or hold its own locks, while a place is registered.
  private static readonly object pendingGate=new object(),templateGate=new object(),bindGate=new object();
  private const int NativeWaitMs=5000,MaximumActive=2048,MaximumHeld=6144;private static readonly NativeLane lane=new NativeLane(NativeWaitMs);
  // Places of cities where players are now must not displace each other. Vanilla maps register numbers of this size.
  private static readonly PlaceRegistry<PrefabInstance,PoiMetadataFrame> places=new PlaceRegistry<PrefabInstance,PoiMetadataFrame>(lane,MaximumActive,(e,id)=>ServerHealth.Current.Report(new FaultContext("poi-removal","place:"+id,"native-entry-left"),e),MaximumHeld);
  /// <summary>Everything that belongs to one world. A new world gets a new object; work for the old one finds itself refused.</summary>
  private sealed class Binding
  {
   public DynamicPrefabDecorator Owner;public PoiSpatialIndex Index;public string CounterPath,Profile,TradersPath;public RecentTraders Recent;public int NextId,World;
   // Under stateGate: what is offered to the quest engine, what was refused, and what is done around a trader.
   public readonly Dictionary<PrefabInstance,string> Ids=new Dictionary<PrefabInstance,string>();public readonly HashSet<string> Quests=new HashSet<string>(),Refused=new HashSet<string>(),Traders=new HashSet<string>();public readonly Dictionary<string,QuestTarget[]> Around=new Dictionary<string,QuestTarget[]>();
   // Inside the lane only.
   public int Allocate(){int id=Math.Max(NextId,Owner.id);NextId=checked(id+1);AtomicFile.WriteText(CounterPath,"IWE-POI-IDS-1\n"+Profile+"\n"+NextId.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n");Owner.id=Math.Max(Owner.id,NextId);return id;}
  }
  private static readonly object stateGate=new object();
  /// <summary>True for a building that the quest engine of the game may choose.</summary>
  public static bool IsQuestPlace(string id){var b=binding;if(b==null)return false;lock(stateGate)return b.Quests.Contains(id);}
  private static int Amount(Func<Binding,int> read){var b=binding;if(b==null)return 0;lock(stateGate)return read(b);}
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
   var traders=source.RuralPois.Traders;if(traders==null)return;NativeTraders.Open();ServerHealth.Current.Gauge("tradersPlanned",()=>traders.Known);ServerHealth.Current.Gauge("tradersRegistered",()=>Amount(b=>b.Traders.Count));ServerHealth.Current.Gauge("questPlaces",()=>Amount(b=>b.Quests.Count));ServerHealth.Current.Gauge("questPlacesFaulty",()=>Amount(b=>b.Refused.Count));ServerHealth.Current.Gauge("placesHeld",()=>places.Held);ServerHealth.Current.Gauge("placesHoldReleased",()=>places.Released);
   var bound=Bind(provider);Task.Run(()=>{foreach(var at in bound.Recent.Rows)try{if(!places.Current(bound.World))return;Catchment(bound,source,at.Key,at.Value,false);}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.Report(new FaultContext("quest-traders","trader:"+at.Key+","+at.Value,"registered-on-approach"),e);}});
   // The first trader and its surroundings are registered before anybody can ask for quests. Planning them may take seconds and must not hold up the start.
   int started;lock(pendingGate)started=epoch;Task.Run(()=>{try{var first=traders.Starter;lock(pendingGate)if(started!=epoch)return;if(first==null){GameLog.Info("IWE_TRADER_STARTER none");return;}var lot=first.Place.Lot;GameLog.Info("IWE_TRADER_STARTER id="+lot.Id+" x="+lot.X+" z="+lot.Z+" prefab="+lot.Building.Name+" stage="+first.Stage);Request(provider,IweInfiniteWorld.ChunkAt(new WorldPosition(lot.X,lot.Z)));}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.Report(new FaultContext("trader-start",recovery:"registered-with-its-region"),e);}});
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
    var next=new Binding{Owner=owner,Index=new PoiSpatialIndex(root,profile),CounterPath=counter,Profile=profile,NextId=owner.id,TradersPath=Path.Combine(root,"quest-traders"),Recent=new RecentTraders(profile)};
    if(File.Exists(next.TradersPath)&&!next.Recent.Read(File.ReadAllText(next.TradersPath)))ServerHealth.Current.Report(new FaultContext("quest-traders",null,"registered-on-approach"),new InvalidDataException("List of recent traders is damaged and is made again."));
    if(File.Exists(counter)){var lines=File.ReadAllLines(counter);if(lines.Length!=3||lines[0]!="IWE-POI-IDS-1"||lines[1]!=profile)throw new InvalidDataException("Native POI allocator profile mismatch");int stored;if(!int.TryParse(lines[2],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out stored))throw new InvalidDataException("Native POI allocator is damaged. It was left unchanged.");next.NextId=Math.Max(next.NextId,stored);}
    owner.id=Math.Max(owner.id,next.NextId);lock(templateGate)templates.Clear();placeFaults.Clear();next.World=places.Open();binding=next;return next;
   }
  }
  // Rally markers are blocks: without one the game cannot start a quest here. Unknown until the original prefab has been read.
  private static readonly Dictionary<string,bool> rally=new Dictionary<string,bool>();
  private static bool HasRallyMarker(string name,Prefab p)
  {
   bool found;lock(templateGate)if(rally.TryGetValue(name,out found))return found;found=false;for(int y=0;y<p.size.y&&!found;y++)for(int z=0;z<p.size.z&&!found;z++)for(int x=0;x<p.size.x&&!found;x++){var block=p.GetBlock(x,y,z);if(!block.isair&&block.Block!=null)for(var t=block.Block.GetType();t!=null&&!found;t=t.BaseType)found=t.Name=="BlockRallyMarker";}
   lock(templateGate)rally[name]=found;return found;
  }
  private static QuestRejection QuestCheck(Binding world,SettlementLot lot,VanillaPrefabDescriptor descriptor,Prefab prefab,bool reachable)
  {
   var traders=AdvancedWorldAdapter.Source.Settings.Traders;if(traders==null||!traders.Quests)return QuestRejection.Disabled;var why=QuestTargets.Check(lot,descriptor,reachable);if(why==QuestRejection.None&&!HasRallyMarker(descriptor.Name,prefab))why=QuestRejection.NoRallyMarker;return why;
  }
  // The planner knows only the outline of a trader place. Everything that decides about its position must match the installed prefab.
  private static void CheckTrader(VanillaPrefabDescriptor d,Prefab p)
  {
   if(!p.bTraderArea||p.size!=new Vector3i(d.Width,d.Height,d.Depth)||p.yOffset!=d.YOffset||p.DifficultyTier!=d.Tier||!p.Tags.Equals(NativePoiSync.PoiTagsForMetadata(d.Tags))||!p.questTags.Equals(NativePoiSync.QuestTagsForMetadata(d.QuestTags)))throw new InvalidDataException("Trader prefab differs from the one this world was created with: "+d.Name+" size="+p.size+" offset="+p.yOffset+" trader="+p.bTraderArea);
   int uneven=0;for(int z=0;z<p.size.z;z++)for(int x=0;x<p.size.x;x++){int top=-1;for(int y=0;y<p.size.y;y++)if(p.GetBlock(x,y,z).isTerrain)top=y;if(top>=0&&top!=d.TerrainOffset(x,z))uneven++;}
   GameLog.Info("IWE_TRADER_PREFAB name="+d.Name+" rotation="+d.Rotation+" columnsOffLevel="+uneven+" of="+p.size.x*p.size.z);
  }
  private static Prefab Template(VanillaPrefabDescriptor descriptor)
  {
   // Loaded outside templateGate. Two threads may load the same file one after the other; the first result is used by both.
   string key=descriptor.Name+":"+descriptor.Rotation;Prefab p,first;lock(templateGate)if(templates.TryGetValue(key,out p))return p;p=NativePrefabs.Load(descriptor.Name,descriptor.Rotation);if(p==null)throw new InvalidOperationException("Missing original city prefab "+descriptor.Name);
   if(descriptor.Index>=0)CheckTrader(descriptor,p);else{
   if(p.size!=new Vector3i(descriptor.Width,descriptor.Height,descriptor.Depth)||p.DifficultyTier!=descriptor.Tier||p.yOffset!=descriptor.YOffset||!p.Tags.Equals(NativePoiSync.PoiTagsForMetadata(descriptor.Tags))||!p.questTags.Equals(NativePoiSync.QuestTagsForMetadata(descriptor.QuestTags))||p.bTraderArea)throw new InvalidDataException("Original city prefab metadata differs: "+descriptor.Name+" size="+p.size+" tier="+p.DifficultyTier+" offset="+p.yOffset+" tags="+p.tags+" quests="+p.questTags+" expected="+descriptor.Tags+"/"+descriptor.QuestTags+" trader="+p.bTraderArea);
   for(int z=0;z<p.size.z;z++)for(int x=0;x<p.size.x;x++){int top=-1;string material="terrainFiller";for(int y=0;y<p.size.y;y++){var block=p.GetBlock(x,y,z);if(block.isTerrain){top=y;material=block.Block.GetBlockName();}}var expected=descriptor.Surface(x,z);if(top!=descriptor.TerrainOffset(x,z)||material!=(expected.HasValue?AdvancedWorldGenerator.BlockNames[(int)expected.Value]:"terrainFiller"))throw new InvalidDataException("Original city prefab terrain summary changed");}}
   lock(templateGate){if(templates.TryGetValue(key,out first))return first;if(templates.Count>=24)templates.Remove(templates.Keys.OrderBy(k=>k,StringComparer.Ordinal).First());templates.Add(key,p);}GameLog.Info("PP4_PREFAB_TEMPLATE name="+descriptor.Name+" rotation="+descriptor.Rotation+" tier="+descriptor.Tier+" savedTileEntities="+p.tileEntities.Count+" sleepers="+descriptor.SleeperVolumes+" originalTags="+p.tags);return p;
  }
  private static bool Addressable(long x,long z,int width,int depth){return x>=NativeCoordinateWindow.MinimumNativeBlock&&z>=NativeCoordinateWindow.MinimumNativeBlock&&(decimal)x+width<=NativeCoordinateWindow.NativeBlockLimit&&(decimal)z+depth<=NativeCoordinateWindow.NativeBlockLimit;}
  /// <summary>
  /// Sleepers, triggers and walls of a building that was built in an earlier run. The game reads them with the save and looks for their building at once
  /// (World.SetupSleeperVolumes), long before IWE registers it. Without this step quests, triggers and the reset would not find them after a restart.
  /// The building gets its complete lists before anybody knows it; the returned steps then let each volume look for its building again.
  /// </summary>
  private static List<Func<bool>> Stored(PrefabInstance place)
  {
   var links=new List<Func<bool>>();var world=GameManager.Instance.World;if(world==null)return links;var p=place.prefab;
   foreach(var list in new PrefabVolumes.PrefabVolumeListAbs[]{p.SleeperVolumeList,p.TriggerVolumeList,p.WallVolumeList})for(int i=0;i<list.Count;i++)
   {
    var v=list.Get(i);var min=v.startPos+place.boundingBoxPosition;var max=min+v.size;int at;
    if(ReferenceEquals(list,p.SleeperVolumeList)){if((at=world.FindSleeperVolume(min,max))>=0){var known=world.GetSleeperVolume(at);if(known!=null){place.AddSleeperVolume(known);links.Add(known.AddToPrefabInstance);}}}
    else if(ReferenceEquals(list,p.TriggerVolumeList)){if((at=world.FindTriggerVolume(min,max))>=0){var known=world.GetTriggerVolume(at);if(known!=null){place.AddTriggerVolume(known);links.Add(known.AddToPrefabInstance);}}}
    else if((at=world.FindWallVolume(min,max))>=0){var known=world.GetWallVolume(at);if(known!=null){place.AddWallVolume(known);links.Add(known.AddToPrefabInstance);}}
   }
   return links;
  }
  // Runs inside the lane, at most once per place. Its record is durable before the engine knows the place: a failed write leaves no place without an identity.
  private static PlaceEntry<PrefabInstance,PoiMetadataFrame> Create(Binding world,string id,long x,int y,long z,Prefab prefab,byte rotation,bool trader,QuestRejection quest)
  {
   var owner=world.Owner;var position=new Vector3i(checked((int)x),y,checked((int)z));var record=world.Index.Find(id,x,z);int nativeId=record==null?world.Allocate():record.NativeId;var existing=owner.GetPrefab(nativeId);
   if(existing!=null&&(existing.location.Name!=prefab.location.Name||existing.boundingBoxPosition!=position||existing.rotation!=rotation))throw new InvalidOperationException("Native POI ID collision while loading "+id);owner.id=Math.Max(owner.id,checked(nativeId+1));
   var instance=existing??new PrefabInstance(nativeId,prefab.location,position,rotation,prefab,0);
   // The second argument offers the place to the trader and quest search of the game. Worlds without planned traders never do that.
   bool candidate=trader||quest==QuestRejection.None;
   record=new GlobalPoiRecord{Id=id,Prefab=prefab.location.Name,Tags=prefab.tags.ToString(),QuestTags=prefab.questTags.ToString(),X=x,Z=z,Y=y,Width=prefab.size.x,Height=prefab.size.y,Depth=prefab.size.z,NativeId=nativeId,Tier=prefab.DifficultyTier,Rotation=rotation};world.Index.Put(record);
   if(existing==null){var stored=Stored(instance);owner.AddWorldPrefab(instance,candidate);foreach(var link in stored)link();}
   lock(stateGate){world.Ids[instance]=id;if(quest==QuestRejection.None)world.Quests.Add(id);else if(quest==QuestRejection.NoRallyMarker&&world.Refused.Count<1024)world.Refused.Add(id);if(trader)world.Traders.Add(id);}if(trader)NativeTraders.Registered(id,instance);
   GameLog.Info("PP4_POI_REGISTERED id="+id+" nativeId="+nativeId+" prefab="+prefab.location.Name+" tier="+prefab.DifficultyTier+" rotation="+rotation+" position="+instance.boundingBoxPosition+" questCandidates="+(candidate?"true":"false")+" quest="+quest+" trader="+trader+" metadataPersisted=true");
   return new PlaceEntry<PrefabInstance,PoiMetadataFrame>(instance,new PoiMetadataFrame{Id=id,Prefab=record.Prefab,Tags=record.Tags,QuestTags=record.QuestTags,X=x,Z=z,Y=y,Width=record.Width,Height=record.Height,Depth=record.Depth,Tier=record.Tier,Rotation=rotation});
  }
  // A place beyond the native range is left out.
  private static void Register(Binding world,SettlementLot lot,VanillaPrefabDescriptor descriptor,bool reachable)
  {
   if(places.Known(lot.Id))return;long x=lot.X-descriptor.Width/2,z=lot.Z-descriptor.Depth/2;if(!Addressable(x,z,descriptor.Width,descriptor.Depth))return;var prefab=Template(descriptor);bool trader=descriptor.Index>=0;var quest=trader?QuestRejection.Disabled:QuestCheck(world,lot,descriptor,prefab,reachable);
   places.Register(world.World,lot.Id,()=>Create(world,lot.Id,x,lot.GroundY+descriptor.YOffset+1,z,prefab,(byte)descriptor.Rotation,trader,quest),old=>Forget(world,old));
  }
  private static void Forget(Binding world,PrefabInstance old)
  {
   world.Owner.RemoveWorldPrefab(old);string id;bool trader;lock(stateGate){if(!world.Ids.TryGetValue(old,out id))return;world.Ids.Remove(old);world.Quests.Remove(id);world.Refused.Remove(id);trader=world.Traders.Remove(id);}if(trader)NativeTraders.Removed(id);
  }
  // Around a trader near the position, the game needs the buildings it may offer and the next traders, also those nobody has come close to yet.
  // Runs in the background worker only. The lists are planned once; registered places cost one look into a table.
  private static void Catchment(Binding world,AdvancedWorldGenerator source,long blockX,long blockZ,bool visited=true)
  {
   var traders=source.RuralPois.Traders;if(traders==null)return;const int near=2048,next=TraderPlanner.Cell*2;
   foreach(var site in traders.Within(blockX-near,blockZ-near,blockX+near,blockZ+near).Where(s=>Math.Abs(s.Place.Lot.X-blockX)<=near&&Math.Abs(s.Place.Lot.Z-blockZ)<=near).ToArray())
   {
    if(!places.Current(world.World))return;var lot=site.Place.Lot;var rows=traders.Within(lot.X-next,lot.Z-next,lot.X+next,lot.Z+next).Select(s=>s.Place.Lot).ToList();
    if(source.Settings.Traders.Quests){QuestTarget[] targets;lock(stateGate)world.Around.TryGetValue(lot.Id,out targets);if(targets==null){targets=QuestTargets.Around(source,lot);lock(stateGate){if(world.Around.Count>=64)world.Around.Clear();world.Around[lot.Id]=targets;}}rows.AddRange(targets.Select(t=>t.Lot));}
    // IWE cannot see which quests of the game are open. Everything this trader may have offered is therefore held, not only what somebody accepted.
    foreach(var row in rows){if(!Offer(world,row,VanillaPrefabCatalog.Choose(row,source.Terrain.Profile.Seed),true))break;places.Hold(row.Id);}places.Hold(lot.Id);
    if(visited&&world.Recent.Near(lot.X,lot.Z))AtomicFile.WriteText(world.TradersPath,world.Recent.Text());
   }
  }
  // False if the lane is busy with a call that does not end; the rest follows later.
  private static bool Offer(Binding world,SettlementLot lot,VanillaPrefabDescriptor descriptor,bool reachable)
  {
   if(!places.Current(world.World))return false;long now=ServerHealth.ProcessClock();string id=lot.Id;if(places.Known(id)||!placeFaults.TryQueue(id,now))return true;
   try{Register(world,lot,descriptor,reachable);placeFaults.Release(id);}
   catch(TimeoutException e){placeFaults.Fail(id,now,"TimeoutException");ServerHealth.Current.Report(new FaultContext("poi-native-wait","place:"+id,"next-chunk"),e);return false;}
   catch(Exception e)when(FaultPolicy.Handleable(e)&&FaultPolicy.Classify(e)!=FaultScope.Critical){var state=placeFaults.Fail(id,now,FaultPolicy.Root(e).GetType().Name);ServerHealth.Current.Report(new FaultContext("poi-registration","place:"+id+" prefab:"+descriptor.Name,state.ToString(),placeFaults.FailureCount(id)),e);}
   return true;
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
   var source=AdvancedWorldAdapter.Source;if(source==null||!source.Features)return;var world=Bind(provider);var rural=KnownRural(source,blockX,blockZ);var lots=rural.Select(r=>r.Lot).ToList();var cutOff=new HashSet<string>(rural.Where(r=>!r.HasAccess).Select(r=>r.Lot.Id));
   var city=source.Settlements.Plan(CoordinateConverter.FloorDivide(blockX,IweSettlementPlanner.CellSize),CoordinateConverter.FloorDivide(blockZ,IweSettlementPlanner.CellSize));
   // The whole city's public identity is registered once it is discovered, without
   // generating any remote blocks/chunks. Native copying remains chunk-clipped.
   if(city.Accepted)lots.AddRange(city.Lots.Where(l=>l.Occupied));
   var rows=lots.Select(l=>{var d=VanillaPrefabCatalog.Choose(l,source.Terrain.Profile.Seed);long x=l.X-d.Width/2,z=l.Z-d.Depth/2;return new{Lot=l,Descriptor=d,Needed=x<blockX+16&&x+d.Width>blockX&&z<blockZ+16&&z+d.Depth>blockZ};}).ToArray();
   foreach(var row in rows.Where(r=>r.Needed))Register(world,row.Lot,row.Descriptor,!cutOff.Contains(row.Lot.Id));
   foreach(var row in rows.Where(r=>!r.Needed))if(!Offer(world,row.Lot,row.Descriptor,!cutOff.Contains(row.Lot.Id)))return;
  }
  public static void Stop(){Task task;lock(pendingGate){epoch++;pending.Clear();requested.Clear();requestOrder.Clear();task=running;}
   // From here a registration that is still running has no effect any more.
   places.Close();binding=null;NativeTraders.Close();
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
      try{Prepare(provider,checked(item.X*16),checked(item.Z*16));Catchment(Bind(provider),AdvancedWorldAdapter.Source,item.X*16,item.Z*16);ledger.Activate(at);ledger.Release(at);}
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
