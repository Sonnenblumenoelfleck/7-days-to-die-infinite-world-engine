using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading.Tasks;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 public sealed class StaticLodPendingException:Exception{}
 public sealed class StaticBlockLodService:IModApi
 {
  private static World owner;private static StaticSnapshotStore store;private static StaticRevisionIndex revisions;private static readonly object gate=new object();private static readonly Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>> manifests=new Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>>();private static readonly Dictionary<ProceduralTile,HashSet<ChunkCoordinate>> detailTiles=new Dictionary<ProceduralTile,HashSet<ChunkCoordinate>>();private static readonly Dictionary<string,DateTime> requested=new Dictionary<string,DateTime>();private static readonly Queue<IweStaticBlocksPackage> outgoing=new Queue<IweStaticBlocksPackage>();private static readonly Queue<IweStaticBlocksPackage> backgroundOutgoing=new Queue<IweStaticBlocksPackage>();[ThreadStatic]public static bool BackgroundReads=false;private static long identityRetries=0;private static readonly HashSet<ChunkCoordinate> structuralChunks=new HashSet<ChunkCoordinate>();private static readonly HashSet<ChunkCoordinate> dirty=new HashSet<ChunkCoordinate>();private static readonly HashSet<ChunkCoordinate> observedReady=new HashSet<ChunkCoordinate>();private static readonly Queue<ChunkCoordinate> observedOrder=new Queue<ChunkCoordinate>();private static readonly Queue<ChunkCoordinate> observed=new Queue<ChunkCoordinate>();private static readonly Dictionary<ChunkCoordinate,StaticBlockSnapshot> memory=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();private static readonly Queue<ChunkCoordinate> memoryOrder=new Queue<ChunkCoordinate>();private static readonly List<Task> readers=new List<Task>();
  private const int MaxDirty=65536,StopLimitMs=15000;private static long droppedChanges;private static int updateFaults;
#if IWE_TERRAIN_SERVER
  // Answers belong to one world and, unless they are for everybody, to one validated connection. Late ones are dropped.
  private sealed class Response{public IweStaticBlocksPackage Packet;public ClientInfo Peer;public Guid Session;public World World;}
  private const int MaxResponses=256;private static readonly Queue<Response> responses=new Queue<Response>();private static long droppedResponses,replies;
  private sealed class Request{public IweStaticBlocksPackage Packet;public ClientInfo Peer;public Guid Session;}
  // Sixteen waiting requests per client; the readers serve the clients in turn.
  private static readonly PeerInbox<ClientInfo,Request> serverRequests=new PeerInbox<ClientInfo,Request>(1024,16,1);
  // Changes whose revision could not be stored. They stay marked and are repeated with a delay; after the last attempt they are only counted.
  private static readonly WorkLedger<ChunkCoordinate> changes=new WorkLedger<ChunkCoordinate>(new RetryPolicy(4,2000,60000,300000,3),4096,0);
#endif
  private static readonly Dictionary<ChunkCoordinate,StaticBlockSnapshot> diskWrites=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();private static Task io;private static DateTime next;
#if IWE_TERRAIN_SERVER
  private static DateTime reportAt;
#endif
private static readonly HashSet<ProceduralTile> nativeMetadata=new HashSet<ProceduralTile>();private static readonly Dictionary<ProceduralTile,DateTime> manifestReceived=new Dictionary<ProceduralTile,DateTime>();private static string lastRead="none";public static long Captured,Received,Invalidations,Requests,Errors,AvailabilityReplies;public static event Action<ChunkCoordinate> ChangedChunk;private static void Notify(ChunkCoordinate c){var callback=ChangedChunk;if(callback!=null)callback(c);}
  public void InitMod(Mod mod){
   if(!RuntimeGuard.FirstStart(typeof(StaticBlockLodService),mod))return;
#if IWE_TERRAIN_SERVER
   RuntimeGuard.Verify(mod,true,typeof(StaticBlockLodService).Assembly);
#else
   RuntimeGuard.Verify(mod,false,typeof(StaticBlockLodService).Assembly);
#endif
   if(RuntimeGuard.Enabled(GameCapability.DistantView))Attach();else GameLog.Info("STATIC_BLOCK_LOD_DISABLED reason=game-interface-changed");
  }
  // Update belongs to this object. The event keeps it alive until the process ends; FirstStart lets only one object of the process get here.
  private void Attach(){
#if IWE_TERRAIN_SERVER
   var regionLoad=typeof(ChunkSnapshotUtil).GetMethod("LoadChunk",new[]{typeof(string),typeof(long)});RuntimeGuard.RequirePatchTarget(regionLoad);
   new Harmony("iwe.static-region-reader").Patch(regionLoad,prefix:new HarmonyMethod(typeof(StaticBlockLodService).GetMethod("BeginRegionRead")),finalizer:new HarmonyMethod(typeof(StaticBlockLodService).GetMethod("EndRegionRead")));
   var waterChanges=typeof(WaterSimulationApplyChanges).GetMethod("ApplyChanges",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance,null,new[]{typeof(Chunk),typeof(Dictionary<int,WaterValue>)},null);RuntimeGuard.RequirePatchTarget(waterChanges);new Harmony("iwe.static-water-lod").Patch(waterChanges,postfix:new HarmonyMethod(typeof(StaticBlockLodService).GetMethod("WaterChanged")));
   var method=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});RuntimeGuard.RequirePatchTarget(method);new Harmony("iwe.static-block-lod").Patch(method,postfix:new HarmonyMethod(typeof(StaticBlockLodService).GetMethod("BlocksChanged")));
#endif
   IweStaticBlocksPackage.Received=Packet;ModEvents.UnityUpdate.RegisterHandler(Update);ModEvents.WorldShuttingDown.RegisterHandler(Shutdown);
  }
  // The native util owns one decompressor and its access object owns one read
  // stream. Serialize the complete native load and our read-only deserialization.
  // Chunk IWE is copying from a region file at this moment, for the report above.
  private static string regionReader;private const int RegionReadLimitMs=5000;
  public static void BeginRegionRead(ChunkSnapshotUtil __instance,out object __state)
  {
   // Going on without the lock would mix two chunks in one decompressor, and an exception makes the game remove the stored chunk. So the game's own
   // load must wait. IWE itself holds the lock only to copy bytes. A wait that does not end is reported with its duration, so that a test finds it.
   __state=null;var sync=__instance.regionFileAccess;var clock=System.Diagnostics.Stopwatch.StartNew();
   while(!System.Threading.Monitor.TryEnter(sync,RegionReadLimitMs))ServerHealth.Current.Report(new FaultContext("region-read-wait","waited:"+clock.ElapsedMilliseconds+"ms ioReader:"+(System.Threading.Volatile.Read(ref regionReader)??"none"),"keeps-waiting"),new TimeoutException("Loading a stored chunk waits for the region reader"));
   __state=sync;
  }
  public static Exception EndRegionRead(Exception __exception,object __state){if(__state!=null)System.Threading.Monitor.Exit(__state);return __exception;}
  private static void Shutdown(ref ModEvents.SWorldShuttingDownData data)
  {
   var pending=readers.ToList();if(io!=null)pending.Add(io);
   // Errors of finished work were or are reported below; they must not keep the remaining changes from being written or the state from being reset.
   bool finished=true;foreach(var task in pending)if(!Finish(task))finished=false;
   if(!finished)ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("static-lod-stop",recovery:"worker-left-behind"),new TimeoutException("Static block worker still busy"));
#if IWE_TERRAIN_SERVER
   ChunkCoordinate[] open;lock(gate){Collect();open=dirty.ToArray();}int lost=0;Exception cause=null;
   if(revisions!=null&&finished)foreach(var c in open)try{revisions.Changed(c,true);}catch(Exception e)when(FaultPolicy.Handleable(e)){lost++;cause=e;}
   if(lost>0)ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("static-revision-save","chunks:"+lost,"distant-view-may-be-stale"),cause);
#endif
   if(store!=null&&finished)foreach(var snapshot in diskWrites.Values.ToArray())try{store.Write(snapshot);}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.CacheFailed();break;}
   readers.Clear();io=null;updateFaults=0;
   lock(markGate){marked.Clear();waterChangesAt.Clear();observed.Clear();observedReady.Clear();observedOrder.Clear();}lock(gate){owner=null;store=null;revisions=null;manifests.Clear();nativeMetadata.Clear();manifestReceived.Clear();revisionViewDirty=true;revisionView=new KeyValuePair<ChunkCoordinate,long>[0];detailTiles.Clear();requested.Clear();outgoing.Clear();backgroundOutgoing.Clear();structuralChunks.Clear();dirty.Clear();memory.Clear();memoryOrder.Clear();diskWrites.Clear();
#if IWE_TERRAIN_SERVER
    lock(responses)responses.Clear();serverRequests.Clear();changes.Clear();
#endif
   }
   IweStaticBlocksPackage.Clear();
  }
  // Waits with a limit and observes the result. False: still running.
  private static bool Finish(Task task)
  {
   try{return task.Wait(StopLimitMs);}
   catch(AggregateException e)when(FaultPolicy.Handleable(e)){Errors++;ServerHealth.Current.Report(new FaultContext("static-lod-worker",recovery:"shutdown"),e);return true;}
  }
  private static void Bind(World world){if(object.ReferenceEquals(owner,world))return;string identity=InfiniteNativeWorldAdapter.BoundWorldId+"/"+AdvancedWorldProfile.Fingerprint(AdvancedWorldAdapter.Source.Terrain.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings);string path=Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLod-v1",InfiniteNativeWorldAdapter.BoundWorldId);var snapshots=new StaticSnapshotStore(Path.Combine(path,"snapshots"),InfiniteNativeWorldAdapter.BoundWorldId,identity);var index=new StaticRevisionIndex(Path.Combine(path,"revisions"),identity);store=snapshots;revisions=index;owner=world;
#if IWE_TERRAIN_SERVER
   ServerHealth.Current.Track("staticChanges",changes);ServerHealth.Current.Gauge("staticRequests",()=>{return serverRequests.Count;});ServerHealth.Current.Gauge("staticDirty",()=>{lock(gate)return dirty.Count;});ServerHealth.Current.Gauge("staticResponses",()=>{lock(responses)return responses.Count;});ServerHealth.Current.Gauge("staticDroppedResponses",()=>System.Threading.Interlocked.Read(ref droppedResponses));ServerHealth.Current.Gauge("staticDroppedChanges",()=>System.Threading.Interlocked.Read(ref droppedChanges));
#endif
  }
  // Native code calls the three methods below, possibly while it holds locks of its own. They therefore take only this lock, and nothing else is
  // locked while it is held. The game thread takes the marks over; waiting for it here could end in a deadlock.
  private static readonly object markGate=new object();private static readonly HashSet<ChunkCoordinate> marked=new HashSet<ChunkCoordinate>();
  // Caller holds the main lock.
  private static void Collect(){ChunkCoordinate[] all;lock(markGate){if(marked.Count==0)return;all=marked.ToArray();marked.Clear();}foreach(var c in all)Mark(c);}
  private static bool Note(ChunkCoordinate c){lock(markGate){if(marked.Count<MaxDirty||marked.Contains(c)){marked.Add(c);return true;}}System.Threading.Interlocked.Increment(ref droppedChanges);return false;}
  /// <summary>The blocks of this chunk may have been replaced without a block change event.</summary>
  public static void Renew(ChunkCoordinate c){Note(c);}
  public static void Observe(ChunkCoordinate c){
#if IWE_TERRAIN_SERVER
   lock(markGate){if(observed.Count>=4096||!observedReady.Add(c))return;observedOrder.Enqueue(c);while(observedOrder.Count>16384)observedReady.Remove(observedOrder.Dequeue());observed.Enqueue(c);}
#endif
  }
  private static readonly Dictionary<ChunkCoordinate,long> waterChangesAt=new Dictionary<ChunkCoordinate,long>();private static long waterInvalidations;
  public static void WaterChanged(Chunk __0){if(__0==null||owner==null||AdvancedWorldAdapter.Source==null||AdvancedWorldAdapter.Source.Hydrology==null||__0.NeedsDecoration||__0.InProgressDecorating)return;var c=new ChunkCoordinate(__0.X,__0.Z);long now=System.Diagnostics.Stopwatch.GetTimestamp();lock(markGate){long previous;if(waterChangesAt.TryGetValue(c,out previous)&&now-previous<System.Diagnostics.Stopwatch.Frequency*20)return;if(waterChangesAt.Count>=512&&!waterChangesAt.ContainsKey(c))waterChangesAt.Remove(waterChangesAt.Keys.First());waterChangesAt[c]=now;}if(Note(c))System.Threading.Interlocked.Increment(ref waterInvalidations);}
  // Caller holds the lock.
  private static bool Mark(ChunkCoordinate c){if(dirty.Count<MaxDirty||dirty.Contains(c)){dirty.Add(c);return true;}System.Threading.Interlocked.Increment(ref droppedChanges);return false;}
  // Runs inside the native block change. An error here concerns the distant view only and must not interrupt the player's change.
  public static void BlocksChanged(List<BlockChangeInfo> __1){try{MarkChanged(__1);}catch(Exception e)when(FaultPolicy.Handleable(e)){System.Threading.Interlocked.Increment(ref droppedChanges);ServerHealth.Current.Report(new FaultContext("static-block-change",recovery:"distant-view-may-be-stale"),e);}}
  private static void MarkChanged(List<BlockChangeInfo> __1){var world=owner;if(__1==null||world==null||world.ChunkCache==null||!InfiniteNativeWorldAdapter.DiagnosticScope)return;foreach(var change in __1){var p=change.blockValueRef.BlockPosition;var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16));var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z));if(chunk==null||chunk.NeedsDecoration||chunk.InProgressDecorating)continue;Note(c);}}
  public static StaticBlockSnapshot Capture(Chunk chunk,long revision,string source){var values=new StaticVoxel[65536];var biomes=new byte[256];ChunkCoordinate identity;chunk.EnterReadLock();try{identity=new ChunkCoordinate(chunk.X,chunk.Z);for(int z=0;z<16;z++)for(int x=0;x<16;x++){biomes[z*16+x]=chunk.GetBiomeId(x,z);for(int y=0;y<256;y++){var block=chunk.GetBlock(x,y,z);values[StaticBlockSnapshot.Index(x,y,z)]=new StaticVoxel{WaterMass=(ushort)chunk.GetWater(x,y,z).GetMass(),Raw=block.rawData,Damage=block.damage,Density=chunk.GetDensity(x,y,z),Textures=chunk.GetTextureFull(x,y,z,0)};}}}finally{chunk.ExitReadLock();}System.Threading.Interlocked.Increment(ref Captured);return new StaticBlockSnapshot(identity,values,biomes,revision,source);}
  private static void Remember(StaticBlockSnapshot snapshot){if(!memory.ContainsKey(snapshot.Chunk)){while(memory.Count>=32&&memoryOrder.Count>0)memory.Remove(memoryOrder.Dequeue());memoryOrder.Enqueue(snapshot.Chunk);}memory[snapshot.Chunk]=snapshot;if(memoryOrder.Count>64){memoryOrder.Clear();foreach(var key in memory.Keys)memoryOrder.Enqueue(key);}}
  public static void SelectionChanged(){lock(gate){outgoing.Clear();backgroundOutgoing.Clear();requested.Clear();}}
  public static Dictionary<ChunkCoordinate,long> Manifest(ProceduralTile tile){return Manifest(tile,false);}
  public static Dictionary<ChunkCoordinate,long> Manifest(ProceduralTile tile,bool includeNative){if(includeNative&&tile.Level>2)throw new ArgumentOutOfRangeException("tile","Native metadata query budget is at most 1024 chunks");lock(gate){Dictionary<ChunkCoordinate,long> rows;bool complete=tile.Level==0||nativeMetadata.Contains(tile);bool cached=manifests.TryGetValue(tile,out rows);long flag=includeNative&&tile.Level>0||nativeMetadata.Contains(tile)?1:0;string key="tile:"+tile.X+":"+tile.Z+":"+tile.Level+":"+flag;if(cached&&(!includeNative||complete)){DateTime received;if(rows.Values.Any(v=>v==0)&&(!manifestReceived.TryGetValue(tile,out received)||DateTime.UtcNow-received>TimeSpan.FromSeconds(10)))Queue(new IweStaticBlocksPackage().Setup(0,tile.X,tile.Z,(byte)tile.Level,flag),key);return new Dictionary<ChunkCoordinate,long>(rows);}Queue(new IweStaticBlocksPackage().Setup(0,tile.X,tile.Z,(byte)tile.Level,flag),key);throw new StaticLodPendingException();}}

  public static StaticBlockSnapshot Snapshot(ChunkCoordinate c,long revision){StaticSnapshotStore target;
   lock(gate){StaticBlockSnapshot cached;if(memory.TryGetValue(c,out cached)&&cached.Revision==revision&&cached.Source!="procedural-static-blocks-pp8")return cached;
    if(diskWrites.TryGetValue(c,out cached)&&cached.Revision==revision&&cached.Source!="procedural-static-blocks-pp8"){Remember(cached);return cached;}target=store;}
   // Disk reads must not hold the transport/manifests lock and stall packet delivery.
   var snapshot=target==null?null:target.Read(c,revision);
   lock(gate){if(!object.ReferenceEquals(target,store))throw new StaticLodPendingException();if(snapshot!=null&&snapshot.Source!="procedural-static-blocks-pp8"){Remember(snapshot);return snapshot;}Queue(new IweStaticBlocksPackage().Setup(2,c.X,c.Z,0,revision),"chunk:"+c.X+":"+c.Z);throw new StaticLodPendingException();}}
  public static StaticBlockSnapshot Cached(ChunkCoordinate c,long revision){StaticSnapshotStore target;lock(gate){StaticBlockSnapshot result;if(memory.TryGetValue(c,out result)&&result.Revision==revision)return result;target=store;}return target==null?null:target.Read(c,revision);}
  public static void CacheGenerated(StaticBlockSnapshot snapshot,AdvancedWorldGenerator source){StaticSnapshotStore target;lock(gate){if(owner==null||!object.ReferenceEquals(source,AdvancedWorldAdapter.Source))return;StaticBlockSnapshot existing;
   if(manifests.Values.Any(m=>m.ContainsKey(snapshot.Chunk))||memory.TryGetValue(snapshot.Chunk,out existing)&&existing.Source!="procedural-static-blocks-pp8")return;
   Remember(snapshot);target=store;}if(target!=null)target.Write(snapshot);}
  private static void Queue(IweStaticBlocksPackage packet,string key){var queue=BackgroundReads?backgroundOutgoing:outgoing;key=(BackgroundReads?"background:":"foreground:")+key;DateTime now=DateTime.UtcNow,previous;if(requested.TryGetValue(key,out previous)&&now-previous<TimeSpan.FromSeconds(3))return;if(queue.Count>=(BackgroundReads?32:64))return;if(requested.Count>=4096){foreach(var old in requested.OrderBy(v=>v.Value).Take(1024).Select(v=>v.Key).ToArray())requested.Remove(old);}requested[key]=now;queue.Enqueue(packet);}
  private static bool revisionViewDirty=true;private static KeyValuePair<ChunkCoordinate,long>[] revisionView=new KeyValuePair<ChunkCoordinate,long>[0];
  // Immutable collapsed view of the bounded client manifests; rebuilt only after network changes.
  public static KeyValuePair<ChunkCoordinate,long>[] KnownRevisions(){lock(gate){if(revisionViewDirty){var rows=new Dictionary<ChunkCoordinate,long>();foreach(var map in manifests.Values)foreach(var row in map){long old;if(!rows.TryGetValue(row.Key,out old)||row.Value>old)rows[row.Key]=row.Value;}revisionView=rows.ToArray();revisionViewDirty=false;}return revisionView;}}

  public static bool IsStructural(ChunkCoordinate chunk){lock(gate)return structuralChunks.Contains(chunk);}
  public static KeyValuePair<ChunkCoordinate,long>[] KnownModified(){lock(gate){var needed=new HashSet<ChunkCoordinate>(detailTiles.Values.SelectMany(d=>d));return manifests.Values.SelectMany(m=>m).Where(r=>needed.Contains(r.Key)).GroupBy(r=>r.Key).Select(g=>g.OrderByDescending(r=>r.Value).First()).ToArray();}}

  public static string Diagnostics{get{lock(gate)return "Static LOD waterInvalidations="+waterInvalidations+" requests="+Requests+ServerDiagnostics+" lastAuthorityRead="+lastRead+" transportDrops="+IweStaticBlocksPackage.Dropped+" revisionIndex="+(revisions!=null)+" snapshots="+memory.Count+" snapshotPayloadBytes="+((long)memory.Count*65536*System.Runtime.InteropServices.Marshal.SizeOf(typeof(StaticVoxel)))+" pendingDiskSnapshots="+diskWrites.Count+" captured="+Captured+" received="+Received+" availabilityReplies="+AvailabilityReplies+" manifestTiles="+manifests.Count+" queued="+outgoing.Count+" backgroundQueued="+backgroundOutgoing.Count+" sourceIdentityRetries="+identityRetries+" invalidations="+Invalidations+" errors="+Errors+" cacheHits="+(store==null?0:store.Hits)+" cacheMisses="+(store==null?0:store.Misses)+" revisionMismatches="+(store==null?0:store.RevisionMismatches);}}
#if IWE_TERRAIN_SERVER
  private static string ServerDiagnostics{get{return " replies="+System.Threading.Interlocked.Read(ref replies);}}
#else
  private const string ServerDiagnostics="";
#endif
  private const int UpdateFaultLimit=40;
  private void Update(ref ModEvents.SUnityUpdateData data)
  {
   if(updateFaults>=UpdateFaultLimit)return;
   try{Work();updateFaults=0;}
   catch(Exception e)when(FaultPolicy.Handleable(e))
   {
    // Distant buildings only. After many failures in a row this service rests until the next world; players and chunks are unaffected.
    Errors++;updateFaults++;ServerHealth.Current.Report(new FaultContext("static-lod-update",recovery:updateFaults>=UpdateFaultLimit?"service-off-until-next-world":"next-frame",attempt:updateFaults),e);
   }
  }
  private static void Work(){var world=GameManager.Instance==null?null:GameManager.Instance.World;if(world==null||!AdvancedWorldAdapter.Enabled||!InfiniteNativeWorldAdapter.DiagnosticScope)return;lock(gate){Bind(world);Collect();if(io!=null&&io.IsCompleted){if(io.IsFaulted){Errors++;ServerHealth.Current.Report(new FaultContext("PP7_STATIC_IO_FAILED"),io.Exception);}io=null;}IweStaticBlocksPackage.Pump();
#if IWE_TERRAIN_CLIENT
   if(io==null&&diskWrites.Count>0){var batch=diskWrites.Values.Take(8).ToArray();foreach(var snapshot in batch)diskWrites.Remove(snapshot.Chunk);var target=store;io=Task.Run(()=>{foreach(var snapshot in batch)target.Write(snapshot);});}// a failed batch is only a cache miss later
#endif

#if IWE_TERRAIN_SERVER
   if(DateTime.UtcNow>=reportAt){reportAt=DateTime.UtcNow.AddSeconds(5);GameLog.Info("PP7_STATIC_SERVICE readers="+readers.Count+" pending="+serverRequests.Count+" dirty="+dirty.Count+" lastRead="+lastRead+" "+Diagnostics);}
   foreach(var task in readers.Where(t=>t.IsCompleted).ToArray()){if(task.IsFaulted){Errors++;ServerHealth.Current.Report(new FaultContext("static-lod-reader"),task.Exception);}readers.Remove(task);}
   while(readers.Count<Math.Max(1,Math.Min(4,Environment.ProcessorCount/4))){ClientInfo from;Request request;if(!serverRequests.TryTake(out from,out request))break;if(IweHelloPackage.ValidationEpoch(request.Peer)!=request.Session)continue;readers.Add(Task.Run(()=>ComputePacket(request.Packet,request.Peer,request.Session)));}
   Response[] ready;lock(responses){ready=responses.ToArray();responses.Clear();}
   foreach(var response in ready)
   {
    if(!object.ReferenceEquals(response.World,owner))continue;
    if(response.Peer==null){foreach(var client in new List<ClientInfo>(ConnectionManager.Instance.Clients.list))if(IweHelloPackage.IsValidated(client))Send(client,response.Packet);}
    else if(response.Session!=Guid.Empty&&IweHelloPackage.ValidationEpoch(response.Peer)==response.Session)Send(response.Peer,response.Packet);
   }
#endif
   if(DateTime.UtcNow<next)return;
#if IWE_TERRAIN_CLIENT
   next=DateTime.UtcNow.AddMilliseconds(100);
#else
   next=DateTime.UtcNow.AddMilliseconds(250);
#endif
#if IWE_TERRAIN_CLIENT
   for(int i=0;i<8;i++){IweStaticBlocksPackage packet;lock(gate){if(backgroundOutgoing.Count>0&&(i%4==3||outgoing.Count==0))packet=backgroundOutgoing.Dequeue();else if(outgoing.Count>0)packet=outgoing.Dequeue();else if(backgroundOutgoing.Count>0)packet=backgroundOutgoing.Dequeue();else break;}ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<IweStaticBlocksPackage>().Setup(packet.Kind,packet.X,packet.Z,packet.Level,packet.Revision),false);Requests++;}
#endif
#if IWE_TERRAIN_SERVER
   if(io==null)Persist(world);
#endif
  }}
#if IWE_TERRAIN_SERVER
  private static void Send(ClientInfo client,IweStaticBlocksPackage p){PeerFaults.Guard("static-block-send",client,()=>client.SendPackage(NetPackageManager.GetPackage<IweStaticBlocksPackage>().Setup(p.Kind,p.X,p.Z,p.Level,p.Revision,p.Payload)));}
  // One chunk at a time: a changed one first, otherwise one seen for the first time. The mark of a change is removed only when its new revision is durable.
  private static void Persist(World world)
  {
   long now=ServerHealth.ProcessClock();ChunkCoordinate c=default(ChunkCoordinate);bool changed=false;
   foreach(var d in dirty)if(changes.TryQueue(d,now)){c=d;changed=true;break;}
   if(!changed)lock(markGate){if(observed.Count==0)return;c=observed.Dequeue();}
   if(!Addressable(c)){dirty.Remove(c);changes.Release(c);return;}
   var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z));bool usable=chunk!=null&&!chunk.InProgressDecorating&&!chunk.InProgressUnloading&&!chunk.NeedsDecoration;
   if(!usable&&!changed)return;var index=revisions;var target=store;StaticBlockSnapshot snapshot=null;
   try{if(usable){snapshot=Capture(chunk,0,"native-replica");Remember(snapshot);}}
   catch(Exception e)when(FaultPolicy.Handleable(e)){if(changed)changes.Fail(c,now,e.GetType().Name);throw;}
   // A change made after this capture marks the chunk again.
   if(changed)dirty.Remove(c);
   io=Task.Run(()=>
   {
    long actual;bool detailed=true,notify=changed;
    try
    {
     if(snapshot==null){actual=index.Changed(c,true);if(actual==1)actual=index.Changed(c,true);}
     else{long previous=index.Revision(c);detailed=StaticBlockSource.NeedsDetailedSource(snapshot,AdvancedWorldAdapter.Source);notify|=previous==0;actual=notify?index.Changed(c,detailed):previous;if((changed||detailed)&&actual==1)actual=index.Changed(c,detailed);}
    }
    catch(Exception e)when(FaultPolicy.Handleable(e))
    {
     if(changed)lock(gate){var state=changes.Fail(c,ServerHealth.ProcessClock(),FaultPolicy.Root(e).GetType().Name);if(state!=WorkState.Failed)Mark(c);else System.Threading.Interlocked.Increment(ref droppedChanges);}
     throw;
    }
    if(changed){changes.Activate(c);changes.Release(c);}
    // Clients learn the new revision even if the copy below cannot be cached.
    if(notify)Reply(world,null,Guid.Empty,new IweStaticBlocksPackage().Setup(4,c.X,c.Z,(byte)(detailed?1:0),actual));
    if(snapshot!=null)target.Write(new StaticBlockSnapshot(snapshot.Chunk,snapshot.Blocks,snapshot.Biomes,actual,"native-server"));
   });
  }
#endif
  private static void Packet(IweStaticBlocksPackage packet,ClientInfo peer){if(owner==null)return;
#if IWE_TERRAIN_SERVER
   if(peer==null)return;var player=owner.GetEntity(peer.entityId) as EntityPlayer;if(player==null)return;var pos=player.GetBlockPosition();if(packet.Payload.Length!=0||packet.Revision<0||packet.Kind==2&&packet.Level!=0||packet.Kind==0&&(packet.Revision>1||packet.Revision==1&&packet.Level>2))return;decimal bx=(decimal)packet.X*(packet.Kind==0?(128L<<packet.Level):16),bz=(decimal)packet.Z*(packet.Kind==0?(128L<<packet.Level):16);if(Math.Abs((decimal)bx-pos.x)>65536||Math.Abs((decimal)bz-pos.z)>65536)return;
   Requests++;serverRequests.Enqueue(peer,new Request{Packet=packet,Peer=peer,Session=IweHelloPackage.ValidationEpoch(peer)});
#else
   ComputePacket(packet,peer,Guid.Empty);
#endif
  }
#if IWE_TERRAIN_SERVER
  // Bounded: a refused answer is asked for again by the client, a refused notice is replaced by the client's own periodic manifest request.
  private static void Reply(World world,ClientInfo peer,Guid session,IweStaticBlocksPackage packet){System.Threading.Interlocked.Increment(ref replies);lock(responses){if(responses.Count>=MaxResponses){System.Threading.Interlocked.Increment(ref droppedResponses);return;}responses.Enqueue(new Response{Packet=packet,Peer=peer,Session=session,World=world});}}
#endif
#if IWE_TERRAIN_SERVER
  // Copy immutable native save-queue bytes while its queue lock prevents recycling.
  // Never consume/free the queued snapshot or activate the temporary chunk.
  private static StaticBlockSnapshot ReadPending(RegionFileManager manager,long key,ChunkCoordinate coordinate,long revision)
  {
   byte[] bytes=null;lock(manager.chunkMemoryStreamsToSave){IRegionFileChunkSnapshot queued;if(manager.chunkMemoryStreamsToSave.TryGetValue(key,out queued)){var native=queued as RegionFileChunkSnapshot;if(native!=null&&native.stream!=null){if(native.stream.Length>16777216)throw new InvalidDataException("Native snapshot source byte budget");bytes=native.stream.ToArray();}}}
   if(bytes==null)return null;using(var stream=new MemoryStream(bytes,false))using(var reader=MemoryPools.poolBinaryReader.AllocSync(false)){reader.SetBaseStream(stream);if(reader.ReadByte()!=116||reader.ReadByte()!=116||reader.ReadByte()!=99||reader.ReadByte()!=0)throw new InvalidDataException("Native snapshot header");uint version=reader.ReadUInt32();return Build(reader,version,coordinate,revision,"native-save-snapshot-readonly");}
  }
  public static StaticBlockSnapshot ReadDiskReadonly(ChunkSnapshotUtil util,string directory,ChunkCoordinate coordinate,long revision)
  {
   // Never call LoadChunk here: Vanilla removes stored chunks in its error path.
   // Under the reader's lock the bytes are only fetched and copied. Building the chunk calls back into the game and happens afterwards.
   byte[] bytes;uint version;int start;var sync=util.regionFileAccess;if(!System.Threading.Monitor.TryEnter(sync,RegionReadLimitMs))throw new TimeoutException("Native region reader busy");
   try{System.Threading.Volatile.Write(ref regionReader,coordinate.X+","+coordinate.Z);var native=util.chunkReader.readIntoLoadStream(directory,checked((int)coordinate.X),checked((int)coordinate.Z),"7rg",out version);if(native==null)return null;var loaded=util.chunkReader.loadChunkMemoryStream;if(loaded.Length>16777216||loaded.Position<1||loaded.Position>=loaded.Length)throw new InvalidDataException("Native region source byte budget");start=(int)loaded.Position;bytes=loaded.ToArray();}
   finally{System.Threading.Volatile.Write(ref regionReader,null);System.Threading.Monitor.Exit(sync);}
   using(var stream=new MemoryStream(bytes,false))using(var reader=MemoryPools.poolBinaryReader.AllocSync(false)){stream.Position=start;reader.SetBaseStream(stream);return Build(reader,version,coordinate,revision,"native-persisted-readonly");}
  }
  // No lock is held here. The temporary chunk belongs to this thread and is never handed to the world.
  private static StaticBlockSnapshot Build(PooledBinaryReader reader,uint version,ChunkCoordinate coordinate,long revision,string source)
  {
   var temporary=new Chunk();try{temporary.load(reader,version);if(temporary.X!=coordinate.X||temporary.Z!=coordinate.Z)throw new InvalidDataException("Native chunk coordinate mismatch");return revision==0&&temporary.NeedsDecoration?StaticBlockSource.Generate(coordinate,AdvancedWorldAdapter.Source,System.Threading.CancellationToken.None):Capture(temporary,revision,source);}finally{temporary.Cleanup();}
  }
  // Read-only API: no cache consumption, native subscriptions, World.OnLoad or block writes.
  // The game's locks are held only to find an object. It is read without them and counts only if it was not replaced meanwhile.
  public static StaticBlockSnapshot ReadAuthoritative(ChunkCoordinate c)
  {
   var world=owner;var index=revisions;var cache=store;if(world==null||index==null||cache==null||world.ChunkCache==null)return null;
   // A change during the read makes the result worthless; the client asks again after the second attempt.
   var snapshot=SnapshotRead.Versioned(()=>index.Revision(c),revision=>ReadAt(world,cache,c,revision));return object.ReferenceEquals(world,owner)?snapshot:null;
  }
  private static StaticBlockSnapshot ReadAt(World world,StaticSnapshotStore cache,ChunkCoordinate c,long revision)
  {
   long key=WorldChunkCache.MakeChunkKey(checked((int)c.X),checked((int)c.Z));bool incomplete=false;StaticBlockSnapshot snapshot=null;
   var chunk=world.ChunkCache.GetChunkSync(key);if(revision==0&&chunk!=null&&chunk.NeedsDecoration)incomplete=true;
   if(chunk!=null&&!chunk.InProgressUnloading&&!chunk.InProgressDecorating&&!chunk.NeedsDecoration)SnapshotRead.Try(()=>world.ChunkCache.GetChunkSync(key),found=>Capture(found,revision,"native-server"),out snapshot);else snapshot=cache.Read(c,revision);
   var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;var manager=provider==null?null:provider.m_RegionFileManager;
   if(snapshot==null&&manager!=null)
   {
    Func<Chunk,string,StaticBlockSnapshot> take=(found,source)=>{if(revision!=0||!found.NeedsDecoration)return Capture(found,revision,source);incomplete=true;return null;};
    SnapshotRead.Try(()=>{manager.sync.EnterReadLock();try{Chunk found;return manager.chunks.dict.TryGetValue(key&72057594037927935L,out found)?found:null;}finally{manager.sync.ExitReadLock();}},found=>take(found,"native-region-cache-readonly"),out snapshot);
    if(snapshot==null)snapshot=ReadPending(manager,key,c,revision);bool pending;lock(manager.chunkMemoryStreamsToSave)pending=manager.chunkMemoryStreamsToSave.ContainsKey(key);
    StaticBlockSnapshot waiting;if(SnapshotRead.Try(()=>{lock(manager.chunksToSave){Chunk found;return manager.chunksToSave.TryGetValue(key,out found)?found:null;}},found=>take(found,"native-save-queue-readonly"),out waiting)&&waiting!=null)snapshot=waiting;
    lock(manager.chunksToSave)pending|=manager.chunksToSave.ContainsKey(key)||manager.chunkKeyCurrentlySaved==key;
    if(snapshot==null&&!pending&&manager.ContainsChunkSync(key)){bool inSave;lock(manager.chunksInSaveDir)inSave=manager.chunksInSaveDir.ContainsKey(key);var util=manager.snapshotUtil as ChunkSnapshotUtil;if(util==null)throw new InvalidOperationException("Unsupported native region reader implementation");snapshot=ReadDiskReadonly(util,inSave?manager.saveDirectory:manager.loadDirectory,c,revision);}
   }
   if(snapshot==null&&incomplete)snapshot=StaticBlockSource.Generate(c,AdvancedWorldAdapter.Source,System.Threading.CancellationToken.None);if(snapshot!=null&&!snapshot.Chunk.Equals(c)){System.Threading.Interlocked.Increment(ref identityRetries);snapshot=null;}
   lastRead=c.X+":"+c.Z+" revision="+revision+" source="+(snapshot==null?"unavailable":snapshot.Source)+" loaded="+(chunk!=null)+" decorating="+(chunk!=null&&chunk.NeedsDecoration);return snapshot;
  }
#endif
  // Beyond the native range a cast would silently name a different, nearby chunk.
  private static readonly NativeCoordinateWindow nativeRange=new NativeCoordinateWindow(new ChunkCoordinate(0,0),1);private static bool Addressable(ChunkCoordinate c){int x,z;return nativeRange.TryProject(c,out x,out z);}
  private static void ComputePacket(IweStaticBlocksPackage packet,ClientInfo peer,Guid session){if(owner==null)return;try{
#if IWE_TERRAIN_SERVER
   var world=owner;var revisions=StaticBlockLodService.revisions;var store=StaticBlockLodService.store;if(world==null||revisions==null||store==null)return;
   if(packet.Kind==0){var tile=new ProceduralTile(packet.X,packet.Z,packet.Level);var rows=revisions.Query(tile,1).ToDictionary(r=>r.Key,r=>r.Value);if(tile.Level==0||packet.Revision==1&&tile.Level<=2){var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;for(long cz=tile.OriginZ/16;cz<(tile.OriginZ+tile.Size)/16;cz++)for(long cx=tile.OriginX/16;cx<(tile.OriginX+tile.Size)/16;cx++){var key=new ChunkCoordinate(cx,cz);if(!Addressable(key))continue;var native=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)cx,(int)cz));bool complete=native!=null&&!native.NeedsDecoration&&!native.InProgressDecorating;if(complete)Observe(key);if(!rows.ContainsKey(key)&&(complete||native==null&&provider!=null&&provider.m_RegionFileManager.ContainsChunkSync(WorldChunkCache.MakeChunkKey((int)cx,(int)cz))))rows[key]=0;}}using(var output=new MemoryStream()){using(var w=new BinaryWriter(output,System.Text.Encoding.UTF8,true)){w.Write(rows.Count);foreach(var row in rows){w.Write(row.Key.X);w.Write(row.Key.Z);w.Write(row.Value);w.Write(revisions.Detailed(row.Key));}}Reply(world,peer,session,new IweStaticBlocksPackage().Setup(1,packet.X,packet.Z,packet.Level,packet.Revision,output.ToArray()));}}
   else if(packet.Kind==2){var c=new ChunkCoordinate(packet.X,packet.Z);if(!Addressable(c))return;var snapshot=ReadAuthoritative(c);if(snapshot!=null)Reply(world,peer,session,new IweStaticBlocksPackage().Setup(3,c.X,c.Z,(byte)(StaticBlockSource.HasStructures(snapshot)?1:0),snapshot.Revision,snapshot.Encode(store.Identity)));}
#else
   lock(gate){revisionViewDirty=true;
   if(packet.Kind==1){var incoming=new ProceduralTile(packet.X,packet.Z,packet.Level);if(packet.Revision>1||packet.Revision==1&&packet.Level>2)throw new InvalidDataException("Native metadata scope budget");if(packet.Revision==0&&packet.Level>0&&nativeMetadata.Contains(incoming))return;using(var r=new BinaryReader(new MemoryStream(packet.Payload))){int count=r.ReadInt32();if(count<0||count>65536)throw new InvalidDataException("Static manifest budget");var rows=new Dictionary<ChunkCoordinate,long>();var details=new HashSet<ChunkCoordinate>();for(int i=0;i<count;i++){var key=new ChunkCoordinate(r.ReadInt64(),r.ReadInt64());rows.Add(key,r.ReadInt64());if(r.ReadBoolean())details.Add(key);}while(manifests.Count>0&&(manifests.Count>=4096||manifests.Values.Sum(m=>m.Count)+rows.Count>131072)){var evicted=manifests.Keys.First();manifests.Remove(evicted);detailTiles.Remove(evicted);nativeMetadata.Remove(evicted);manifestReceived.Remove(evicted);}var tile=new ProceduralTile(packet.X,packet.Z,packet.Level);manifests[tile]=rows;detailTiles[tile]=details;manifestReceived[tile]=DateTime.UtcNow;if(packet.Revision==1)nativeMetadata.Add(tile);}}
   else if(packet.Kind==3){var snapshot=StaticBlockSnapshot.Decode(packet.Payload,store.Identity);if(snapshot.Chunk.X!=packet.X||snapshot.Chunk.Z!=packet.Z||snapshot.Revision!=packet.Revision)throw new InvalidDataException("Static packet/source identity");long expected=manifests.Values.Where(m=>m.ContainsKey(snapshot.Chunk)).Select(m=>m[snapshot.Chunk]).DefaultIfEmpty(0).Max();if(snapshot.Revision<expected)return;StaticBlockSnapshot previous;bool replacesProjection=memory.TryGetValue(snapshot.Chunk,out previous)&&previous.Source=="procedural-static-blocks-pp8";
    // A response is data availability, not a new world edit. Repeated replies at
    // the same authoritative revision must not invalidate every dependent tile/job.
    bool changed=snapshot.Revision>expected||replacesProjection;
    if(snapshot.Source=="procedural-static-blocks-pp8")snapshot=new StaticBlockSnapshot(snapshot.Chunk,snapshot.Blocks,snapshot.Biomes,snapshot.Revision,"server-static-projection");
    foreach(var row in manifests)if(LodStreamingPolicy.Touches(row.Key,snapshot.Chunk))row.Value[snapshot.Chunk]=snapshot.Revision;if(packet.Level==1){if(structuralChunks.Count>=4096)structuralChunks.Remove(structuralChunks.First());structuralChunks.Add(snapshot.Chunk);}else structuralChunks.Remove(snapshot.Chunk);Remember(snapshot);Received++;if(changed)Notify(snapshot.Chunk);else AvailabilityReplies++;if(diskWrites.Count<64||diskWrites.ContainsKey(snapshot.Chunk))diskWrites[snapshot.Chunk]=snapshot;}
   else if(packet.Kind==4){var c=new ChunkCoordinate(packet.X,packet.Z);bool relevant=manifests.Keys.Any(tile=>LodStreamingPolicy.Touches(tile,c));memory.Remove(c);foreach(var row in manifests)if(LodStreamingPolicy.Touches(row.Key,c)){row.Value[c]=packet.Revision;if(packet.Level==1)detailTiles[row.Key].Add(c);else detailTiles[row.Key].Remove(c);}if(relevant)Queue(new IweStaticBlocksPackage().Setup(2,c.X,c.Z,0,packet.Revision),"chunk:"+c.X+":"+c.Z);Invalidations++;Notify(c);}
   }
#endif
  }
#if IWE_TERRAIN_SERVER
  catch(Exception error)when(FaultPolicy.Handleable(error)){System.Threading.Interlocked.Increment(ref Errors);ServerHealth.Current.Report(new FaultContext("PP7_STATIC_PACKET_FAILED","at:"+packet.X+","+packet.Z,"client-asks-again",job:"client:"+peer.ClientNumber),error);}
#else
  catch(Exception error)when(FaultPolicy.Handleable(error)){Errors++;new GameLog().Error("PP7_STATIC_PACKET_FAILED",error);}
#endif
  }
 }
}
