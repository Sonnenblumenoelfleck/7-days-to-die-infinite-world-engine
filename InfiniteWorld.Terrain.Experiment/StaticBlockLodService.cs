using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading.Tasks;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 public sealed class StaticLodPendingException:Exception{}
 public sealed class StaticBlockLodService:IModApi
 {
  private static World owner;private static StaticSnapshotStore store;private static StaticRevisionIndex revisions;private static readonly object gate=new object();private static readonly Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>> manifests=new Dictionary<ProceduralTile,Dictionary<ChunkCoordinate,long>>();private static readonly Dictionary<ProceduralTile,HashSet<ChunkCoordinate>> detailTiles=new Dictionary<ProceduralTile,HashSet<ChunkCoordinate>>();private static readonly Dictionary<string,DateTime> requested=new Dictionary<string,DateTime>();private static readonly Queue<IweStaticBlocksPackage> outgoing=new Queue<IweStaticBlocksPackage>();private static readonly Queue<IweStaticBlocksPackage> backgroundOutgoing=new Queue<IweStaticBlocksPackage>();[ThreadStatic]public static bool BackgroundReads=false;private static long identityRetries=0;private static readonly HashSet<ChunkCoordinate> structuralChunks=new HashSet<ChunkCoordinate>();private static readonly HashSet<ChunkCoordinate> dirty=new HashSet<ChunkCoordinate>();private static readonly HashSet<ChunkCoordinate> observedReady=new HashSet<ChunkCoordinate>();private static readonly Queue<ChunkCoordinate> observedOrder=new Queue<ChunkCoordinate>();private static readonly Queue<ChunkCoordinate> observed=new Queue<ChunkCoordinate>();private static readonly Dictionary<ChunkCoordinate,StaticBlockSnapshot> memory=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();private static readonly Queue<ChunkCoordinate> memoryOrder=new Queue<ChunkCoordinate>();private static readonly List<Task> readers=new List<Task>();private static readonly Queue<Tuple<IweStaticBlocksPackage,ClientInfo,World>> responses=new Queue<Tuple<IweStaticBlocksPackage,ClientInfo,World>>();private static readonly Queue<Tuple<IweStaticBlocksPackage,ClientInfo>> serverRequests=new Queue<Tuple<IweStaticBlocksPackage,ClientInfo>>();private static readonly Dictionary<ChunkCoordinate,StaticBlockSnapshot> diskWrites=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();private static Task io;private static DateTime next;
#if IWE_TERRAIN_SERVER
  private static DateTime reportAt;
#endif
private static readonly HashSet<ProceduralTile> nativeMetadata=new HashSet<ProceduralTile>();private static readonly Dictionary<ProceduralTile,DateTime> manifestReceived=new Dictionary<ProceduralTile,DateTime>();private static string lastRead="none";private static long replies;public static long Captured,Received,Invalidations,Requests,Errors,AvailabilityReplies;public static event Action<ChunkCoordinate> ChangedChunk;private static void Notify(ChunkCoordinate c){var callback=ChangedChunk;if(callback!=null)callback(c);}
  public void InitMod(Mod mod){
#if IWE_TERRAIN_SERVER
   RuntimeGuard.Verify(mod,true);
#else
   RuntimeGuard.Verify(mod,false);
#endif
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
  public static void BeginRegionRead(ChunkSnapshotUtil __instance,out object __state){__state=null;var sync=__instance.regionFileAccess;System.Threading.Monitor.Enter(sync);__state=sync;}
  public static Exception EndRegionRead(Exception __exception,object __state){if(__state!=null)System.Threading.Monitor.Exit(__state);return __exception;}
  private static void Shutdown(ref ModEvents.SWorldShuttingDownData data){
#if IWE_TERRAIN_SERVER
   if(revisions!=null)foreach(var c in dirty.ToArray())revisions.Changed(c,true);
#endif
   Task.WaitAll(readers.ToArray());readers.Clear();if(io!=null)io.GetAwaiter().GetResult();if(store!=null)foreach(var snapshot in diskWrites.Values)store.Write(snapshot);lock(gate){owner=null;waterChangesAt.Clear();store=null;revisions=null;manifests.Clear();nativeMetadata.Clear();manifestReceived.Clear();revisionViewDirty=true;revisionView=new KeyValuePair<ChunkCoordinate,long>[0];detailTiles.Clear();requested.Clear();outgoing.Clear();backgroundOutgoing.Clear();structuralChunks.Clear();dirty.Clear();observed.Clear();observedReady.Clear();observedOrder.Clear();memory.Clear();memoryOrder.Clear();diskWrites.Clear();serverRequests.Clear();lock(responses)responses.Clear();}IweStaticBlocksPackage.Clear();}
  private static void Bind(World world){if(object.ReferenceEquals(owner,world))return;owner=world;string identity=InfiniteNativeWorldAdapter.BoundWorldId+"/"+AdvancedWorldProfile.Fingerprint(AdvancedWorldAdapter.Source.Terrain.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings);string path=Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLod-v1",InfiniteNativeWorldAdapter.BoundWorldId);store=new StaticSnapshotStore(Path.Combine(path,"snapshots"),InfiniteNativeWorldAdapter.BoundWorldId,identity);revisions=new StaticRevisionIndex(Path.Combine(path,"revisions"),identity);}
  public static void Observe(ChunkCoordinate c){
#if IWE_TERRAIN_SERVER
   lock(gate){if(observed.Count>=512||!observedReady.Add(c))return;if(observedReady.Count>4096)observedReady.Remove(observedOrder.Dequeue());observedOrder.Enqueue(c);observed.Enqueue(c);}
#endif
  }
  private static readonly Dictionary<ChunkCoordinate,long> waterChangesAt=new Dictionary<ChunkCoordinate,long>();private static long waterInvalidations;
  public static void WaterChanged(Chunk __0){if(__0==null||owner==null||AdvancedWorldAdapter.Source==null||AdvancedWorldAdapter.Source.Hydrology==null||__0.NeedsDecoration||__0.InProgressDecorating)return;var c=new ChunkCoordinate(__0.X,__0.Z);long now=System.Diagnostics.Stopwatch.GetTimestamp();lock(gate){long previous;if(waterChangesAt.TryGetValue(c,out previous)&&now-previous<System.Diagnostics.Stopwatch.Frequency*20)return;if(waterChangesAt.Count>=512&&!waterChangesAt.ContainsKey(c))waterChangesAt.Remove(waterChangesAt.Keys.First());waterChangesAt[c]=now;if(dirty.Count<512){dirty.Add(c);waterInvalidations++;}}}
  public static void BlocksChanged(List<BlockChangeInfo> __1){if(!InfiniteNativeWorldAdapter.DiagnosticScope)return;lock(gate)foreach(var change in __1){var p=change.blockValueRef.BlockPosition;var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16));var chunk=owner==null?null:owner.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z));if(chunk==null||chunk.NeedsDecoration||chunk.InProgressDecorating)continue;if(dirty.Count<512)dirty.Add(c);}}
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

  public static string Diagnostics{get{lock(gate)return "Static LOD waterInvalidations="+waterInvalidations+" requests="+Requests+" replies="+replies+" lastAuthorityRead="+lastRead+" transportDrops="+IweStaticBlocksPackage.Dropped+" revisionIndex="+(revisions!=null)+" snapshots="+memory.Count+" snapshotPayloadBytes="+((long)memory.Count*65536*System.Runtime.InteropServices.Marshal.SizeOf(typeof(StaticVoxel)))+" pendingDiskSnapshots="+diskWrites.Count+" captured="+Captured+" received="+Received+" availabilityReplies="+AvailabilityReplies+" manifestTiles="+manifests.Count+" queued="+outgoing.Count+" backgroundQueued="+backgroundOutgoing.Count+" sourceIdentityRetries="+identityRetries+" invalidations="+Invalidations+" errors="+Errors+" cacheHits="+(store==null?0:store.Hits)+" cacheMisses="+(store==null?0:store.Misses)+" revisionMismatches="+(store==null?0:store.RevisionMismatches);}}
  private void Update(ref ModEvents.SUnityUpdateData data){var world=GameManager.Instance==null?null:GameManager.Instance.World;if(world==null||!AdvancedWorldAdapter.Enabled||!InfiniteNativeWorldAdapter.DiagnosticScope)return;lock(gate){Bind(world);if(io!=null&&io.IsCompleted){if(io.IsFaulted){Errors++;new GameLog().Error("PP7_STATIC_IO_FAILED",io.Exception);}io=null;}IweStaticBlocksPackage.Pump();
#if IWE_TERRAIN_CLIENT
   if(io==null&&diskWrites.Count>0){var batch=diskWrites.Values.Take(8).ToArray();foreach(var snapshot in batch)diskWrites.Remove(snapshot.Chunk);var target=store;io=Task.Run(()=>{foreach(var snapshot in batch)target.Write(snapshot);});}
#endif

#if IWE_TERRAIN_SERVER
   if(DateTime.UtcNow>=reportAt){reportAt=DateTime.UtcNow.AddSeconds(5);GameLog.Info("PP7_STATIC_SERVICE readers="+readers.Count+" pending="+serverRequests.Count+" dirty="+dirty.Count+" lastRead="+lastRead+" "+Diagnostics);}
   foreach(var task in readers.Where(t=>t.IsCompleted).ToArray()){if(task.IsFaulted){Errors++;var ignored=task.Exception;}readers.Remove(task);}while(readers.Count<Math.Max(1,Math.Min(4,Environment.ProcessorCount/4))&&serverRequests.Count>0){var request=serverRequests.Dequeue();readers.Add(Task.Run(()=>ComputePacket(request.Item1,request.Item2)));}lock(responses)while(responses.Count>0){var response=responses.Dequeue();if(object.ReferenceEquals(response.Item3,owner)&&response.Item2==null){var p=response.Item1;foreach(var client in ConnectionManager.Instance.Clients.list)if(IweHelloPackage.IsValidated(client))client.SendPackage(NetPackageManager.GetPackage<IweStaticBlocksPackage>().Setup(p.Kind,p.X,p.Z,p.Level,p.Revision,p.Payload));}else if(object.ReferenceEquals(response.Item3,owner)&&IweHelloPackage.IsValidated(response.Item2)){var p=response.Item1;response.Item2.SendPackage(NetPackageManager.GetPackage<IweStaticBlocksPackage>().Setup(p.Kind,p.X,p.Z,p.Level,p.Revision,p.Payload));}}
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
   if(io==null&&(dirty.Count>0||observed.Count>0)){var c=dirty.Count>0?dirty.First():observed.Dequeue();bool changed=dirty.Remove(c);var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(checked((int)c.X),checked((int)c.Z)));
#if IWE_TERRAIN_SERVER
    if(changed&&(chunk==null||chunk.InProgressDecorating||chunk.InProgressUnloading||chunk.NeedsDecoration)){var index=revisions;io=Task.Run(()=>{long actual=index.Changed(c,true);if(actual==1)actual=index.Changed(c,true);Reply(null,new IweStaticBlocksPackage().Setup(4,c.X,c.Z,1,actual));});}
#endif
if(chunk!=null&&!chunk.InProgressDecorating&&!chunk.InProgressUnloading&&!chunk.NeedsDecoration){long revision=0;
#if IWE_TERRAIN_SERVER
    // Revision file access is performed by the bounded IO task below.
#endif
    var snapshot=Capture(chunk,revision,"native-replica");Remember(snapshot);
#if IWE_TERRAIN_SERVER
    var target=store;var index=revisions;io=Task.Run(()=>{long previous=index.Revision(c);bool detailed=StaticBlockSource.NeedsDetailedSource(snapshot,AdvancedWorldAdapter.Source);long actual=changed||previous==0?index.Changed(c,detailed):previous;if((changed||detailed)&&actual==1)actual=index.Changed(c,detailed);var authoritative=new StaticBlockSnapshot(snapshot.Chunk,snapshot.Blocks,snapshot.Biomes,actual,"native-server");target.Write(authoritative);if(changed||previous==0)Reply(null,new IweStaticBlocksPackage().Setup(4,c.X,c.Z,(byte)(detailed?1:0),actual));});
#endif
#if IWE_TERRAIN_SERVER
    // Dirty notifications are published after durable revision/snapshot IO.
#endif
   }}
#endif
  }}
  private static void Packet(IweStaticBlocksPackage packet,ClientInfo peer){if(owner==null)return;
#if IWE_TERRAIN_SERVER
   var player=owner.GetEntity(peer.entityId) as EntityPlayer;if(player==null)return;var pos=player.GetBlockPosition();if(packet.Payload.Length!=0||packet.Revision<0||packet.Kind==2&&packet.Level!=0||packet.Kind==0&&(packet.Revision>1||packet.Revision==1&&packet.Level>2))return;decimal bx=(decimal)packet.X*(packet.Kind==0?(128L<<packet.Level):16),bz=(decimal)packet.Z*(packet.Kind==0?(128L<<packet.Level):16);if(Math.Abs((decimal)bx-pos.x)>65536||Math.Abs((decimal)bz-pos.z)>65536)return;
   Requests++;if(serverRequests.Count<128)serverRequests.Enqueue(Tuple.Create(packet,peer));
#else
   ComputePacket(packet,peer);
#endif
  }
  private static void Reply(ClientInfo peer,IweStaticBlocksPackage packet){System.Threading.Interlocked.Increment(ref replies);lock(responses)responses.Enqueue(Tuple.Create(packet,peer,owner));}
#if IWE_TERRAIN_SERVER
  // Copy immutable native save-queue bytes while its queue lock prevents recycling.
  // Never consume/free the queued snapshot or activate the temporary chunk.
  private static StaticBlockSnapshot ReadPending(RegionFileManager manager,long key,ChunkCoordinate coordinate,long revision)
  {
   byte[] bytes=null;lock(manager.chunkMemoryStreamsToSave){IRegionFileChunkSnapshot queued;if(manager.chunkMemoryStreamsToSave.TryGetValue(key,out queued)){var native=queued as RegionFileChunkSnapshot;if(native!=null&&native.stream!=null){if(native.stream.Length>16777216)throw new InvalidDataException("Native snapshot source byte budget");bytes=native.stream.ToArray();}}}
   if(bytes==null)return null;using(var stream=new MemoryStream(bytes,false))using(var reader=MemoryPools.poolBinaryReader.AllocSync(false)){reader.SetBaseStream(stream);if(reader.ReadByte()!=116||reader.ReadByte()!=116||reader.ReadByte()!=99||reader.ReadByte()!=0)throw new InvalidDataException("Native snapshot header");uint version=reader.ReadUInt32();var temporary=new Chunk();try{temporary.load(reader,version);if(temporary.X!=coordinate.X||temporary.Z!=coordinate.Z)throw new InvalidDataException("Native snapshot coordinate mismatch");return revision==0&&temporary.NeedsDecoration?StaticBlockSource.Generate(coordinate,AdvancedWorldAdapter.Source,System.Threading.CancellationToken.None):Capture(temporary,revision,"native-save-snapshot-readonly");}finally{temporary.Cleanup();}}
  }
  public static StaticBlockSnapshot ReadDiskReadonly(ChunkSnapshotUtil util,string directory,ChunkCoordinate coordinate,long revision)
  {
   // Never call LoadChunk here: Vanilla removes stored chunks in its error path.
   lock(util.regionFileAccess){uint version;var reader=util.chunkReader.readIntoLoadStream(directory,checked((int)coordinate.X),checked((int)coordinate.Z),"7rg",out version);if(reader==null)return null;var temporary=new Chunk();try{temporary.load(reader,version);if(temporary.X!=coordinate.X||temporary.Z!=coordinate.Z)throw new InvalidDataException("Native disk coordinate mismatch");return revision==0&&temporary.NeedsDecoration?StaticBlockSource.Generate(coordinate,AdvancedWorldAdapter.Source,System.Threading.CancellationToken.None):Capture(temporary,revision,"native-persisted-readonly");}finally{temporary.Cleanup();}}
  }
  // Read-only API: no cache consumption, native subscriptions, World.OnLoad or block writes.
  public static StaticBlockSnapshot ReadAuthoritative(ChunkCoordinate c){if(owner==null||revisions==null)return null;long revision=revisions.Revision(c);var chunk=owner.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(checked((int)c.X),checked((int)c.Z)));StaticBlockSnapshot snapshot=null;bool pristineIncomplete=revision==0&&chunk!=null&&chunk.NeedsDecoration;if(chunk!=null&&!chunk.InProgressUnloading&&!chunk.InProgressDecorating&&!chunk.NeedsDecoration)snapshot=Capture(chunk,revision,"native-server");else snapshot=store.Read(c,revision);if(snapshot==null){var provider=owner.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;var manager=provider==null?null:provider.m_RegionFileManager;if(manager!=null){long key=WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z);manager.sync.EnterReadLock();try{Chunk cached;if(manager.chunks.dict.TryGetValue(key&72057594037927935L,out cached)){if(revision==0&&cached.NeedsDecoration)pristineIncomplete=true;else snapshot=Capture(cached,revision,"native-region-cache-readonly");}}finally{manager.sync.ExitReadLock();}if(snapshot==null)snapshot=ReadPending(manager,key,c,revision);bool pending;lock(manager.chunkMemoryStreamsToSave)pending=manager.chunkMemoryStreamsToSave.ContainsKey(key);lock(manager.chunksToSave){Chunk queued;if(manager.chunksToSave.TryGetValue(key,out queued)){if(revision==0&&queued.NeedsDecoration)pristineIncomplete=true;else snapshot=Capture(queued,revision,"native-save-queue-readonly");}pending|=manager.chunkKeyCurrentlySaved==key;}if(snapshot==null&&!pending&&manager.ContainsChunkSync(key)){bool inSave;lock(manager.chunksInSaveDir)inSave=manager.chunksInSaveDir.ContainsKey(key);var util=manager.snapshotUtil as ChunkSnapshotUtil;if(util==null)throw new InvalidOperationException("Unsupported native region reader implementation");snapshot=ReadDiskReadonly(util,inSave?manager.saveDirectory:manager.loadDirectory,c,revision);}}}if(snapshot==null&&pristineIncomplete)snapshot=StaticBlockSource.Generate(c,AdvancedWorldAdapter.Source,System.Threading.CancellationToken.None);if(snapshot!=null&&!snapshot.Chunk.Equals(c)){System.Threading.Interlocked.Increment(ref identityRetries);snapshot=null;}lastRead=c.X+":"+c.Z+" revision="+revision+" source="+(snapshot==null?"unavailable":snapshot.Source)+" loaded="+(chunk!=null)+" decorating="+(chunk!=null&&chunk.NeedsDecoration);return snapshot;}
#endif
  private static void ComputePacket(IweStaticBlocksPackage packet,ClientInfo peer){if(owner==null)return;try{
#if IWE_TERRAIN_SERVER

   if(packet.Kind==0){var tile=new ProceduralTile(packet.X,packet.Z,packet.Level);var rows=revisions.Query(tile,1).ToDictionary(r=>r.Key,r=>r.Value);if(tile.Level==0||packet.Revision==1&&tile.Level<=2){var provider=owner.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;for(long cz=tile.OriginZ/16;cz<(tile.OriginZ+tile.Size)/16;cz++)for(long cx=tile.OriginX/16;cx<(tile.OriginX+tile.Size)/16;cx++){var key=new ChunkCoordinate(cx,cz);var native=owner.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)cx,(int)cz));bool complete=native!=null&&!native.NeedsDecoration&&!native.InProgressDecorating;if(complete)Observe(key);if(!rows.ContainsKey(key)&&(complete||native==null&&provider!=null&&provider.m_RegionFileManager.ContainsChunkSync(WorldChunkCache.MakeChunkKey((int)cx,(int)cz))))rows[key]=0;}}using(var output=new MemoryStream()){using(var w=new BinaryWriter(output,System.Text.Encoding.UTF8,true)){w.Write(rows.Count);foreach(var row in rows){w.Write(row.Key.X);w.Write(row.Key.Z);w.Write(row.Value);w.Write(revisions.Detailed(row.Key));}}Reply(peer,new IweStaticBlocksPackage().Setup(1,packet.X,packet.Z,packet.Level,packet.Revision,output.ToArray()));}}
   else if(packet.Kind==2){var c=new ChunkCoordinate(packet.X,packet.Z);var snapshot=ReadAuthoritative(c);if(snapshot!=null)Reply(peer,new IweStaticBlocksPackage().Setup(3,c.X,c.Z,(byte)(StaticBlockSource.HasStructures(snapshot)?1:0),snapshot.Revision,snapshot.Encode(store.Identity)));}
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
  }catch(Exception error){Errors++;new GameLog().Error("PP7_STATIC_PACKET_FAILED",error);}}
 }
}
