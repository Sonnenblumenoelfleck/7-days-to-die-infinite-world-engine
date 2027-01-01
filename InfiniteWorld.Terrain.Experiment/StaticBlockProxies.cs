#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// The first levels of the distant view, made of the game's own chunk meshes. Every chunk of the ring behind the loaded ones (NearRing) gets the
 /// ground, blocks, windows and water exactly as a loaded chunk has them. Buildings further away keep their real shapes without closed rooms.
 /// Loaded chunks near their edge are prepared too: when the game removes one, the same picture stands there already.
 /// </summary>
 internal sealed class StaticBlockProxies
 {
  private const int Whole=1,Hull=2,Region=4;
  private sealed class Selection{public ChunkCoordinate[] Chunks;public double Milliseconds;public HashSet<ChunkCoordinate> Ring,Early;public Dictionary<ChunkCoordinate,HashSet<string>> Owners;}
  private Dictionary<ChunkCoordinate,HashSet<string>> owners=new Dictionary<ChunkCoordinate,HashSet<string>>();private HashSet<ChunkCoordinate> ring=new HashSet<ChunkCoordinate>();
  private sealed class Result
  {
   public PackedMesh[] Meshes;public byte[] Biomes;public string CacheKey;/// <summary>The main thread, and the writer of the cache for new meshes.</summary>
   public int Users=1;
   /// <summary>The last user gives the arrays back. Results that nobody finishes are left to the collector.</summary>
   public void Finished(){if(Interlocked.Decrement(ref Users)==0)foreach(var m in Meshes)m.Recycle();}
  }
  private sealed class Work{public Task Task;public CancellationTokenSource Cancel;public readonly System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<ChunkCoordinate,Result>> Done=new System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<ChunkCoordinate,Result>>();public readonly Dictionary<ChunkCoordinate,KeyValuePair<int,int>> Chunks=new Dictionary<ChunkCoordinate,KeyValuePair<int,int>>();}
  private sealed class Entry
  {
   public ChunkCoordinate Key;public int Order;/// <summary>Part of the selection, and of the ring.</summary>
   public bool Chosen,Ring;/// <summary>Prepared for a fast vehicle, not part of the picture yet.</summary>
   public bool Early;public Bounds Bounds;public Vector3 Offset;public Matrix4x4 Matrix;private Vector3 origin;private bool placed;public float Rank;
   /// <summary>Place in the picture. The game moves its origin rarely, so this is worked out once.</summary>
   public void Place(Vector3 now){if(placed&&origin==now)return;placed=true;origin=now;Offset=new Vector3((float)((decimal)Key.X*16-(decimal)now.x),-now.y,(float)((decimal)Key.Z*16-(decimal)now.z));Matrix=Matrix4x4.TRS(Offset,Quaternion.identity,Vector3.one);}
   public NearPiece[] Pieces;public Texture2D First,Second;public MaterialPropertyBlock Ground;public bool Busy,Dirty=true,Force;public Result Ready;public readonly List<NearPiece> Staged=new List<NearPiece>();public int ReadyDetail,ReadyEpoch,Detail,Epoch;public string Error;public float RetryAfter;
  }
  private readonly StaticMeshCache geometryCache=new StaticMeshCache(System.IO.Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLodMeshes-v1",InfiniteNativeWorldAdapter.BoundWorldId,AdvancedWorldProfile.Fingerprint(AdvancedWorldAdapter.Source.Terrain.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings)),CacheLimits.Current.Meshes);private readonly Dictionary<ChunkCoordinate,Entry> entries=new Dictionary<ChunkCoordinate,Entry>();private readonly List<Work> works=new List<Work>();private readonly NearGround ground=new NearGround();private static readonly System.Collections.Concurrent.ConcurrentBag<NativeChunkMesher> meshers=new System.Collections.Concurrent.ConcurrentBag<NativeChunkMesher>();private CancellationTokenSource cancellation=new CancellationTokenSource();private Task<Selection> selecting;private ChunkCoordinate[] selected=new ChunkCoordinate[0];private long selectionX,selectionZ;private bool positioned;private int selectingGeneration;private float nextSelection;private int generation;private readonly HashSet<ChunkCoordinate> manual=new HashSet<ChunkCoordinate>();private readonly LodRebuildTracker<ChunkCoordinate> rebuild=new LodRebuildTracker<ChunkCoordinate>();private long builds,uploads,stale;private double slowestUpload;private readonly UploadPacer pacer=new UploadPacer();private long buildMilliseconds;private int manualTotal;private readonly HashSet<string> reportedErrors=new HashSet<string>();private string lastError="none";
  private long readyVersion;/// <summary>Changes whenever TerrainReady does.</summary>
  public long Version{get{return readyVersion;}}
  /// <summary>Blocks from the player within which buildings keep their real shapes.</summary>
  public static int Reach(LodGraphicsSettings s,int loaded){int near=s.Buildings==0?192:s.Buildings==1?320:s.Buildings==2?512:768;return Math.Max(near,loaded+NearRing.Width(s)*16+64);}
  /// <summary>Chunks of buildings behind the ring.</summary>
  private static int Budget(LodGraphicsSettings s){return s.Buildings==0?96:s.Buildings==1?192:s.Buildings==2?384:768;}
  private static readonly HashSet<ChunkCoordinate> none=new HashSet<ChunkCoordinate>();private long aheadX,aheadZ,abandoned;private double selectMs;private int early,edgeRow;
  /// <summary>Where the player will be in a moment (LodLookAhead). Call before Update. Only what is prepared follows it, never what is drawn.</summary>
  public void Ahead(long x,long z){aheadX=x;aheadZ=z;ahead=true;}private bool ahead;
  private bool hasSelection;private int selectedGeneration,selectedNative,selectedRadius,selectedCache;private long selectedX,selectedZ;private KeyValuePair<ChunkCoordinate,long>[] selectedRevisions;
  public StaticBlockProxies(){StaticBlockLodService.ChangedChunk+=Changed;}
  private void Changed(ChunkCoordinate chunk){foreach(var row in entries)if(Math.Abs((decimal)row.Key.X-chunk.X)<=1&&Math.Abs((decimal)row.Key.Z-chunk.Z)<=1){row.Value.Dirty=true;row.Value.Epoch++;}}
  // The selection as entries, nearest first; those that left it but are still on screen; those whose meshes wait for the graphics card.
  private Entry[] order=new Entry[0];private readonly List<Entry> leaving=new List<Entry>(),waiting=new List<Entry>();private bool retainManual;private int open;private long residentBytes;
  /// <summary>Chunks that still need a mesh.</summary>
  public int Backlog{get{return open;}}/// <summary>Milliseconds of the main thread for the last hand-over and the last drawing.</summary>
  public int PendingUploads{get{return waiting.Count;}}
  public double UploadMs{get;private set;}public double DrawMs{get;private set;}
  public int ManualPending{get{return manual.Count;}}public int ManualTotal{get{return manualTotal;}}public int ManualRetired{get{return rebuild.Retired;}}public int ManualErrors{get{return manual.Count(c=>entries.ContainsKey(c)&&entries[c].Error!=null);}}
  public bool NeedsWork{get{return open>0;}}
  public int PendingJobs{get{return works.Count;}}
  public void Regenerate(HashSet<ChunkCoordinate> native){manual.Clear();foreach(var row in entries)if(!native.Contains(row.Key)){row.Value.Dirty=true;row.Value.Epoch++;row.Value.Force=true;manual.Add(row.Key);}manualTotal=manual.Count;rebuild.Begin(manual);retainManual=true;}
  private static Selection Select(AdvancedWorldGenerator source,long x,long z,int radius,int edge,int budget,HashSet<ChunkCoordinate> native,List<ChunkCoordinate> near,Func<HashSet<ChunkCoordinate>,List<ChunkCoordinate>> ahead,CancellationToken token)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();
   var changed=new HashSet<ChunkCoordinate>(StaticBlockLodService.KnownRevisions().Where(r=>r.Value>1).Select(r=>r.Key));var owners=new Dictionary<ChunkCoordinate,HashSet<string>>();var ring=new HashSet<ChunkCoordinate>(near);var selected=new HashSet<ChunkCoordinate>();var groups=new List<HashSet<ChunkCoordinate>>();
   Func<ChunkCoordinate,bool> relevant=c=>{double dx=Math.Abs((double)c.X*16+8-x),dz=Math.Abs((double)c.Z*16+8-z);return dx<=radius&&dz<=radius&&(Math.Max(dx,dz)>=edge||!native.Contains(c));};
   Func<ChunkCoordinate,decimal> distance=c=>{decimal dx=(decimal)c.X*16-x,dz=(decimal)c.Z*16-z;return dx*dx+dz*dz;};
   foreach(var row in StaticBlockLodService.KnownModified().Where(r=>relevant(r.Key)&&!ring.Contains(r.Key)).OrderByDescending(r=>StaticBlockLodService.IsStructural(r.Key)).ThenBy(r=>distance(r.Key)).Take(Math.Max(1,budget/2)))selected.Add(row.Key);
   long minX=CoordinateConverter.FloorDivide(x-radius,4096),maxX=CoordinateConverter.FloorDivide(x+radius,4096),minZ=CoordinateConverter.FloorDivide(z-radius,4096),maxZ=CoordinateConverter.FloorDivide(z+radius,4096);
   for(long cz=minZ;cz<=maxZ;cz++)for(long cx=minX;cx<=maxX;cx++){
    token.ThrowIfCancellationRequested();if(source.Hydrology!=null)foreach(bool north in new[]{false,true}){if(north&&!source.RegionalRoads.HasNorthEdge(cx,cz))continue;var road=source.RegionalRoads.Edge(cx,cz,north);var bridgeGroup=new HashSet<ChunkCoordinate>();foreach(var chunk in BridgeLodCoverage.Chunks(road)){if(!relevant(chunk))continue;bridgeGroup.Add(chunk);HashSet<string> ids;if(!owners.TryGetValue(chunk,out ids)){ids=new HashSet<string>();owners.Add(chunk,ids);}ids.Add("bridge:"+road.Id);}if(bridgeGroup.Count>0)groups.Add(bridgeGroup);}
    foreach(var lot in StaticBlockSource.Lots(source,cx*4096+2048,cz*4096+2048)){
     var p=VanillaPrefabCatalog.Choose(lot,source.Terrain.Profile.Seed);long ox=lot.X-p.Width/2,oz=lot.Z-p.Depth/2;var group=new HashSet<ChunkCoordinate>();
     for(long bz=CoordinateConverter.FloorDivide(oz,16);bz<=CoordinateConverter.FloorDivide(oz+p.Depth-1,16);bz++)for(long bx=CoordinateConverter.FloorDivide(ox,16);bx<=CoordinateConverter.FloorDivide(ox+p.Width-1,16);bx++){var chunk=new ChunkCoordinate(bx,bz);if(relevant(chunk)){group.Add(chunk);HashSet<string> ids;if(!owners.TryGetValue(chunk,out ids)){ids=new HashSet<string>();owners.Add(chunk,ids);}ids.Add(lot.Id);}}if(group.Count>0)groups.Add(group);
    }
   }
   foreach(var group in groups.OrderByDescending(g=>g.Any(c=>owners[c].Any(id=>id.StartsWith("bridge:",StringComparison.Ordinal)))).ThenByDescending(g=>g.Any(c=>changed.Contains(c))).ThenBy(g=>g.Min(distance)).ThenBy(g=>g.Min(c=>c.X)).ThenBy(g=>g.Min(c=>c.Z))){int additional=group.Count(c=>!selected.Contains(c)&&!ring.Contains(c)&&!native.Contains(c));if(selected.Count+additional<=budget)selected.UnionWith(group);}
   selected.ExceptWith(ring);var early=ahead(ring);early.RemoveAll(selected.Contains);return new Selection{Ring=ring,Early=new HashSet<ChunkCoordinate>(early),Milliseconds=clock.Elapsed.TotalMilliseconds,Chunks=near.Concat(selected.OrderBy(distance).ThenBy(c=>c.X).ThenBy(c=>c.Z)).Concat(early).ToArray(),Owners=owners.Where(pair=>selected.Contains(pair.Key)||ring.Contains(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value)};
  }
  private const string generated="g:"+StaticBlockSource.Generation;private static readonly int[] groups={0,1,2,5};
  /// <summary>
  /// Meshes of some chunks that lie together. What is on the disk is read, the rest is built with one shared border of neighbours. Every chunk is
  /// handed on as soon as it is complete; the file is written after that.
  /// </summary>
  private void Build(Dictionary<ChunkCoordinate,int> wanted,AdvancedWorldGenerator source,CancellationToken token,bool force,Action<ChunkCoordinate,Result> done)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();var finished=new HashSet<ChunkCoordinate>();var known=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();var names=new Dictionary<ChunkCoordinate,string>();bool pending=false;
   // All missing chunks are asked for at once, then the job is tried again.
   Func<ChunkCoordinate,StaticBlockSnapshot> read=c=>{StaticBlockSnapshot s;if(!known.TryGetValue(c,out s)){try{s=StaticBlockSource.Read(c,source,token);}catch(StaticLodPendingException){pending=true;s=null;}known.Add(c,s);}return s;};
   // A generated chunk is known by its place and the rules it was made by, because the folder belongs to one generator. A saved one is known by its content.
   Func<ChunkCoordinate,string> name=c=>{string n;if(names.TryGetValue(c,out n))return n;bool saved=false;try{saved=StaticBlockSource.Saved(c);}catch(StaticLodPendingException){pending=true;}if(!saved)n=generated;else{var s=read(c);n=s==null?"":s.ContentHash();}names.Add(c,n);return n;};
   var keys=new Dictionary<ChunkCoordinate,string>();foreach(var c in wanted.Keys){var text=new System.Text.StringBuilder();for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)text.Append(name(new ChunkCoordinate(c.X+x,c.Z+z))).Append('/');keys.Add(c,geometryCache.Key(c.X+":"+c.Z+":"+text,wanted[c]));}
   if(pending)throw new StaticLodPendingException();if(!force)foreach(var row in keys){token.ThrowIfCancellationRequested();byte[] biomes;var cached=geometryCache.Read(row.Value,out biomes);if(cached==null)continue;finished.Add(row.Key);done(row.Key,new Result{Meshes=cached,Biomes=biomes,CacheKey=row.Value});}
   var open=wanted.Keys.Where(c=>!finished.Contains(c)).ToArray();if(open.Length==0)return;
   long left=open.Min(c=>c.X),front=open.Min(c=>c.Z);int width=(int)(open.Max(c=>c.X)-left)+1,depth=(int)(open.Max(c=>c.Z)-front)+1;Gather(left-1,front-1,width+2,depth+2,source,token,known);for(int z=-1;z<=depth;z++)for(int x=-1;x<=width;x++)read(new ChunkCoordinate(left+x,front+z));if(pending)throw new StaticLodPendingException();
   BuildingHull hull=null;if(open.Any(c=>wanted[c]==Hull))hull=NearMesh.Outline(left-1,front-1,width+2,depth+2,read);NativeChunkMesher mesher;if(!meshers.TryTake(out mesher))mesher=new NativeChunkMesher();
   try{mesher.Build(new ChunkCoordinate(left,front),width,depth,read,token,c=>open.Contains(c),(c,built)=>
   {
    var meshes=new List<PackedMesh>();foreach(int g in groups){var m=NearMesh.Borrowed(built[g],g);if(m!=null&&wanted[c]==Hull&&(g==0||g==2)){int ox=(int)(c.X-left+1)*16,oz=(int)(c.Z-front+1)*16;m=m.Outside((x,y,z)=>hull.Visible(ox+x,y,oz+z));}if(m!=null)meshes.Add(PackedMesh.From(m));}
    var one=new Result{Users=2,Meshes=meshes.ToArray(),CacheKey=keys[c],Biomes=NearGround.Biomes(c,(x,z)=>read(new ChunkCoordinate(CoordinateConverter.FloorDivide(x,16),CoordinateConverter.FloorDivide(z,16))).Biomes[(int)CoordinateConverter.PositiveRemainder(z,16)*16+(int)CoordinateConverter.PositiveRemainder(x,16)])};done(c,one);geometryCache.Write(one.CacheKey,one.Meshes,one.Biomes,one.Finished);
   });}finally{meshers.Add(mesher);}
   Interlocked.Add(ref buildMilliseconds,clock.ElapsedMilliseconds);
  }
  // Neighbouring jobs need the same chunks along their common border. What another worker makes at this moment is left for the end instead of waited for.
  private static void Gather(long left,long front,int width,int depth,AdvancedWorldGenerator source,CancellationToken token,Dictionary<ChunkCoordinate,StaticBlockSnapshot> known)
  {
   for(int z=0;z<depth;z++)for(int x=0;x<width;x++){var c=new ChunkCoordinate(left+x,front+z);if(known.ContainsKey(c))continue;StaticBlockSnapshot s;try{if(StaticBlockSource.TryRead(c,source,token,out s))known.Add(c,s);}catch(StaticLodPendingException){}}
  }
  private HashSet<ChunkCoordinate> chosen=new HashSet<ChunkCoordinate>(),ready=new HashSet<ChunkCoordinate>();private long readySeen=-1;
  /// <summary>Chunks that wait for a worker.</summary>
  public int Waiting{get{return open;}}
  /// <summary>Chunks up to one row behind the loaded area that neither the game nor this class shows.</summary>
  public int EdgeMissing(long x,long z,HashSet<ChunkCoordinate> native)
  {
   long cx=CoordinateConverter.FloorDivide(x,16),cz=CoordinateConverter.FloorDivide(z,16);int far=GameUtils.GetViewDistance()+1,missing=0;var have=TerrainReady();for(int j=-far;j<=far;j++)for(int i=-far;i<=far;i++){var c=new ChunkCoordinate(cx+i,cz+j);if(!native.Contains(c)&&!have.Contains(c))missing++;}return missing;
  }
  /// <summary>Chunks whose ground, water and buildings are drawn from here. A new set after every change, never changed itself.</summary>
  public HashSet<ChunkCoordinate> TerrainReady(){if(readySeen!=readyVersion){readySeen=readyVersion;var next=new HashSet<ChunkCoordinate>();foreach(var e in order)if(e.Pieces!=null&&!e.Early)next.Add(e.Key);ready=next;}return ready;}
  // Takes over a selection: entries keep their meshes, those left over go when nothing shows them any more.
  private void Choose(ChunkCoordinate[] chunks,HashSet<ChunkCoordinate> inRing,HashSet<ChunkCoordinate> early,Dictionary<ChunkCoordinate,HashSet<string>> ids)
  {
   selected=chunks;ring=inRing;owners=ids;chosen=new HashSet<ChunkCoordinate>(chunks);readyVersion++;retainManual=true;foreach(var e in entries.Values)e.Chosen=e.Ring=false;
   var next=new Entry[chunks.Length];for(int i=0;i<chunks.Length;i++){Entry e;if(!entries.TryGetValue(chunks[i],out e))entries.Add(chunks[i],e=new Entry{Key=chunks[i]});e.Chosen=true;e.Early=early.Contains(e.Key);e.Ring=e.Early||ring.Contains(e.Key);e.Order=i;if(e.Pieces!=null&&e.Detail>Detail(e))e.Dirty=true;next[i]=e;}order=next;
   leaving.Clear();foreach(var e in entries.Values)if(!e.Chosen){e.Order=int.MaxValue;e.Early=false;leaving.Add(e);}
   // A job none of whose chunks is wanted any more makes room for one that is.
   foreach(var work in works){bool needed=false;foreach(var c in work.Chunks.Keys)if(chosen.Contains(c)){needed=true;break;}if(!needed&&work.Chunks.Count>0&&!work.Cancel.IsCancellationRequested){work.Cancel.Cancel();abandoned++;}}
  }
  private static readonly Comparison<Entry> byRank=(a,b)=>{int o=a.Rank.CompareTo(b.Rank);return o!=0?o:a.Order.CompareTo(b.Order);};
  private static bool InView(Entry e,Plane[] planes){e.Place(Origin.position);return GeometryUtility.TestPlanesAABB(planes,new Bounds(e.Offset+new Vector3(8,128,8),new Vector3(18,258,18)));}
  /// <param name="p">Block of the player.</param>
  /// <param name="planes">Sides of the picture of the camera.</param>
  /// <param name="uploadMilliseconds">Main thread time for new meshes in this picture. One mesh is always handed over.</param>
  public void Update(Vector3i p,HashSet<ChunkCoordinate> native,HashSet<ChunkCoordinate> masked,Camera camera,Plane[] planes,LodGraphicsSettings settings,int terrainJobs,bool terrainNeedsWork,double uploadMilliseconds)
  {
   if(!AdvancedWorldAdapter.Enabled||MeshDescription.meshes==null)return;float time=Time.realtimeSinceStartup;if(positioned&&LodCoverage.Discontinuity(p.x,p.z,selectionX,selectionZ,256)){generation++;cancellation.Cancel();Choose(new ChunkCoordinate[0],ring,none,owners);nextSelection=0;manual.Clear();foreach(var e in entries.Values){e.Epoch++;e.Dirty=true;}}selectionX=p.x;selectionZ=p.z;positioned=true;if(!ahead){aheadX=p.x;aheadZ=p.z;}
   if(selecting!=null&&selecting.IsCompleted){if(selecting.IsFaulted){lastError="selection: "+selecting.Exception.GetBaseException().Message;hasSelection=false;}else if(!selecting.IsCanceled&&selectingGeneration==generation){var s=selecting.Result;Choose(s.Chunks,s.Ring,s.Early,s.Owners);selectMs=s.Milliseconds;early=s.Early.Count;}selecting=null;}
   int loaded=GameUtils.GetViewDistance()*16;edgeRow=loaded/16+2;int reach=Math.Min(settings.Radius,Reach(settings,loaded)),edge=Math.Max(0,loaded-NearRing.Prepared(settings)*16),budget=Budget(settings);var known=StaticBlockLodService.KnownRevisions();bool moved=!hasSelection||generation!=selectedGeneration||Math.Abs((long)p.x-selectedX)>=16||Math.Abs((long)p.z-selectedZ)>=16||!object.ReferenceEquals(known,selectedRevisions)||native.Count!=selectedNative||reach!=selectedRadius||budget+NearRing.Chunks(settings)!=selectedCache;
   if(selecting==null&&time>=nextSelection&&moved)StartSelection(p,native,settings,loaded,reach,edge,budget,known,time);
   if(retainManual){retainManual=false;rebuild.Retain(chosen);manual.RemoveWhere(key=>!chosen.Contains(key));}
   for(int i=leaving.Count-1;i>=0;i--){var e=leaving[i];if(e.Busy||masked.Contains(e.Key))continue;Free(e);entries.Remove(e.Key);waiting.Remove(e);leaving.RemoveAt(i);}
   Collect(time);Upload(planes,uploadMilliseconds,time);
   int still=0;foreach(var e in order)if(e.Dirty)still++;open=still;if(settings.BackgroundGenerationAllowed&&open>0)Start(planes,settings,terrainJobs,terrainNeedsWork,time);ground.Refresh(time);
   // A loaded chunk counts only after its last mesh was verified, therefore the sets are what is really on screen.
   BuildingLodOwnership.Publish(native,TerrainReady());long begin=System.Diagnostics.Stopwatch.GetTimestamp();Draw(native,masked,camera,planes,settings);DrawMs=Since(begin);lastReach=reach;lastBudget=budget;lastDetail=settings.NearDetail;lastNative=native;
  }
  private static double Since(long begin){return (System.Diagnostics.Stopwatch.GetTimestamp()-begin)*1000.0/System.Diagnostics.Stopwatch.Frequency;}
  private void StartSelection(Vector3i p,HashSet<ChunkCoordinate> native,LodGraphicsSettings settings,int loaded,int reach,int edge,int budget,KeyValuePair<ChunkCoordinate,long>[] known,float time)
  {
   hasSelection=true;selectedGeneration=generation;selectedX=p.x;selectedZ=p.z;selectedRevisions=known;selectedNative=native.Count;selectedRadius=reach;selectedCache=budget+NearRing.Chunks(settings);if(cancellation.IsCancellationRequested){cancellation.Dispose();cancellation=new CancellationTokenSource();}nextSelection=time+(Math.Abs(aheadX-p.x)+Math.Abs(aheadZ-p.z)>64?.35f:1);var token=cancellation.Token;selectingGeneration=generation;var nativeCoverage=new HashSet<ChunkCoordinate>(native);var before=ring;var here=new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16));var limits=settings.Copy();var there=new ChunkCoordinate(CoordinateConverter.FloorDivide(aheadX,16),CoordinateConverter.FloorDivide(aheadZ,16));
   selecting=LodWorkers.Shared.Run(()=>Select(AdvancedWorldAdapter.Source,p.x,p.z,reach,edge,budget,nativeCoverage,NearRing.Select(here,loaded/16,limits,nativeCoverage,before),near=>NearRing.Early(here,there,loaded/16,limits,nativeCoverage,near),token),token);
  }
  // Finished chunks of running jobs, then the ends of jobs. What a job did not deliver is asked for again.
  private void Collect(float time)
  {
   for(int i=works.Count-1;i>=0;i--)
   {
    // The order matters: a job that is complete here has already delivered everything.
    var work=works[i];bool ended=work.Task.IsCompleted;KeyValuePair<ChunkCoordinate,Result> row;while(work.Done.TryDequeue(out row))
    {
     KeyValuePair<int,int> asked;Entry e;if(!work.Chunks.TryGetValue(row.Key,out asked)||!work.Chunks.Remove(row.Key)||!entries.TryGetValue(row.Key,out e))continue;e.Busy=false;if(e.Epoch!=asked.Value){stale++;e.Dirty=true;continue;}
     e.Ready=row.Value;e.ReadyDetail=asked.Key;e.ReadyEpoch=e.Epoch;waiting.Add(e);
    }
    if(!ended)continue;works.RemoveAt(i);work.Cancel.Dispose();bool failed=work.Task.IsFaulted;Exception reason=failed?work.Task.Exception.GetBaseException():null;if(failed&&!(reason is StaticLodPendingException)){lastError=reason.GetType().Name+":"+reason.Message;if(reportedErrors.Count<8&&reportedErrors.Add(lastError))new InfiniteWorld.Bridge.GameLog().Error("PP7_STATIC_MESH_FAILED",reason);}
    foreach(var left in work.Chunks){Entry e;if(!entries.TryGetValue(left.Key,out e))continue;e.Busy=false;e.Dirty=true;if(!failed){stale++;continue;}e.Error=reason is StaticLodPendingException?null:lastError;e.RetryAfter=time+(e.Error==null?1:5);}
   }
  }
  // Begun chunks first, then what is in the picture, nearest first. The old meshes of a chunk stay until the new ones are complete.
  private void Upload(Plane[] planes,double milliseconds,float time)
  {
   UploadMs=0;if(waiting.Count==0)return;long begin=System.Diagnostics.Stopwatch.GetTimestamp();pacer.Begin(milliseconds);foreach(var e in waiting)e.Rank=e.Staged.Count>0?0:!e.Chosen?4:e.Early?3:InView(e,planes)?1:2;waiting.Sort(byRank);int finished=0;
   foreach(var e in waiting)
   {
    var data=e.Ready;bool full=false;
    try{while(e.Staged.Count<data.Meshes.Length){var m=data.Meshes[e.Staged.Count];if(!pacer.Next(m.Bytes)){full=true;break;}long start=System.Diagnostics.Stopwatch.GetTimestamp();var mesh=m.Upload();e.Staged.Add(new NearPiece{Triangles=m.TriangleCount,Bytes=m.Bytes,Group=m.Group,Textures=m.Textures,Mesh=mesh,Bounds=m.Bounds,Parts=m.Lengths.Length});pacer.Done(m.Bytes,Since(start));}}
    catch(Exception error)when(FaultPolicy.Handleable(error)){finished++;Unstage(e);geometryCache.Remove(data.CacheKey);e.Error=lastError="Static proxy upload failed "+error.Message;e.Dirty=true;e.RetryAfter=time+5;continue;}
    if(full)break;finished++;long rest=System.Diagnostics.Stopwatch.GetTimestamp();Release(e);e.Pieces=e.Staged.ToArray();e.Staged.Clear();e.Ready=null;for(int i=0;i<e.Pieces.Length;i++){residentBytes+=e.Pieces[i].Bytes;if(i==0)e.Bounds=e.Pieces[i].Bounds;else e.Bounds.Encapsulate(e.Pieces[i].Bounds);}
    var common=ground.Shared(data.Biomes);if(common!=null){e.Ground=common;FreeMasks(e);}
    else{if(e.First==null){e.First=NearGround.Mask("IWE near chunk biome mask 1");e.Second=NearGround.Mask("IWE near chunk biome mask 2");}e.Ground=ground.Properties(e.First,e.Second);NearGround.Paint(e.Key,data.Biomes,e.First,e.Second);}data.Finished();
    e.Error=null;e.Force=false;e.Detail=e.ReadyDetail;e.Dirty=e.ReadyEpoch!=e.Epoch||e.Chosen&&e.Detail>Detail(e);readyVersion++;manual.Remove(e.Key);rebuild.Complete(e.Key);uploads++;pacer.Also(Since(rest));
   }
   waiting.RemoveRange(0,finished);UploadMs=Since(begin);slowestUpload=Math.Max(slowestUpload,UploadMs);
  }
  // What is built next, lower first; the nearest within a step. The rows right behind the loaded chunks are the next to be seen alone, so they come first
  // even behind the back of the player. Then what is in the picture, then what the vehicle is about to reach, then the rest for the next turn of the head.
  private int Urgency(Entry e,Plane[] planes,long x,long z){bool edge=!e.Early&&e.Ring&&Math.Max(Math.Abs(e.Key.X-x),Math.Abs(e.Key.Z-z))<=edgeRow,seen=!e.Early&&InView(e,planes);return edge?seen?0:1:seen?2:e.Early?3:4;}
  private void Start(Plane[] planes,LodGraphicsSettings settings,int terrainJobs,bool terrainNeedsWork,float time)
  {
   // Finished meshes that wait for the graphics card fill the memory; then building pauses.
   int reserveTerrain=terrainNeedsWork&&terrainJobs==0&&(settings.Workers>1||Time.frameCount%2!=0)?1:0;
   long hereX=CoordinateConverter.FloorDivide(selectionX,16),hereZ=CoordinateConverter.FloorDivide(selectionZ,16);
   while(works.Count+terrainJobs<settings.Workers-reserveTerrain&&waiting.Count<128)
   {
    Entry first=null;int best=int.MaxValue;foreach(var e in order){if(!Open(e,time))continue;int rank=Urgency(e,planes,hereX,hereZ);if(rank>=best)continue;first=e;best=rank;if(rank==0)break;}if(first==null)return;
    long rx=CoordinateConverter.FloorDivide(first.Key.X,Region),rz=CoordinateConverter.FloorDivide(first.Key.Z,Region);var work=new Work();var wanted=new Dictionary<ChunkCoordinate,int>();bool force=false;
    for(int z=0;z<Region;z++)for(int x=0;x<Region;x++){Entry e;if(!entries.TryGetValue(new ChunkCoordinate(rx*Region+x,rz*Region+z),out e)||!e.Chosen||!Open(e,time))continue;e.Busy=true;force|=e.Force;wanted.Add(e.Key,Detail(e));work.Chunks.Add(e.Key,new KeyValuePair<int,int>(Detail(e),e.Epoch));}
    work.Cancel=CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);var token=work.Cancel.Token;var source=AdvancedWorldAdapter.Source;var queue=work.Done;work.Task=LodWorkers.Shared.Run(()=>Build(wanted,source,token,force,(c,result)=>queue.Enqueue(new KeyValuePair<ChunkCoordinate,Result>(c,result))),token);works.Add(work);builds++;
   }
  }
  private int fragments,casting,calls,near;private long triangles,bytes,farTriangles;private readonly List<ChunkCoordinate> drawnBlocks=new List<ChunkCoordinate>();
  private void Draw(HashSet<ChunkCoordinate> native,HashSet<ChunkCoordinate> masked,Camera camera,Plane[] planes,LodGraphicsSettings settings)
  {
   fragments=casting=calls=near=0;triangles=bytes=farTriangles=0;drawnBlocks.Clear();float shadowReach=settings.Shadows>=3?QualitySettings.shadowDistance:0;var eye=camera.transform.position;var origin=Origin.position;ground.Begin();
   foreach(var e in order)Draw(e,native,masked,camera,planes,eye,origin,shadowReach);foreach(var e in leaving)Draw(e,native,masked,camera,planes,eye,origin,shadowReach);
  }
  private void Draw(Entry e,HashSet<ChunkCoordinate> native,HashSet<ChunkCoordinate> masked,Camera camera,Plane[] planes,Vector3 eye,Vector3 origin,float shadowReach)
  {
   if(e.Pieces==null||e.Pieces.Length==0)return;e.Place(origin);
   // Real shadows where the game draws shadows at all; further away the shade is part of the distant ground.
   float dx=e.Offset.x+8-eye.x,dz=e.Offset.z+8-eye.z,far=shadowReach+16;bool cast=shadowReach>0&&dx*dx+dz*dz<far*far;var whole=e.Bounds;whole.center+=e.Offset;if(!cast&&!GeometryUtility.TestPlanesAABB(planes,whole))return;
   if(native.Contains(e.Key))return;bool cut=masked.Contains(e.Key),chosen=e.Chosen&&!e.Early;if(!chosen&&!cut)return;if(cast)casting++;bool blocks=chosen&&!BuildingLodOwnership.NativeOwns(e.Key),seen=false;
   foreach(var piece in e.Pieces)
   {
    // Ground and water replace the distant tile, which is cut out here; buildings replace the model of the game.
    if(piece.Mesh==null||!(piece.Group==5||piece.Group==1?cut:blocks))continue;var bounds=piece.Bounds;bounds.center+=e.Offset;if(!cast&&!GeometryUtility.TestPlanesAABB(planes,bounds))continue;var description=MeshDescription.meshes[piece.Group];var mode=cast&&description.bCastShadows?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;
    fragments++;seen=true;bytes+=piece.Bytes;if(e.Detail==Whole)triangles+=piece.Triangles;else farTriangles+=piece.Triangles;
    for(int sub=0;sub<piece.Parts;sub++){var material=ground.Of(piece,sub);if(material==null)continue;Graphics.DrawMesh(piece.Mesh,e.Matrix,material,0,camera,sub,piece.Group==5?e.Ground:null,mode,description.bReceiveShadows);calls++;}
   }
   if(!seen)return;near++;if(blocks)drawnBlocks.Add(e.Key);
  }
  private int lastReach,lastBudget,lastDetail;private HashSet<ChunkCoordinate> lastNative=new HashSet<ChunkCoordinate>();
  /// <summary>Numbers of the last picture. Put together only when somebody reads them.</summary>
  public string Status{get{
   var visibleIds=new HashSet<string>();foreach(var c in drawnBlocks){HashSet<string> ids;if(owners.TryGetValue(c,out ids))visibleIds.UnionWith(ids);}var shown=TerrainReady();var native=lastNative;
   return "Static visibleGlobalBuildingIds="+visibleIds.Count+" buildingMaterialFragments="+fragments+" ownership=global-chunk-single-entry reach="+lastReach+" firstLevel="+NearRing.Names[lastDetail]+" ringChunks="+ring.Count(c=>!native.Contains(c))+" ringReady="+ring.Count(c=>shown.Contains(c)&&!native.Contains(c))+" drawnChunks="+near+" drawCalls="+calls+" ringTriangles="+triangles+" hullTriangles="+farTriangles+" preparedInsideLoaded="+shown.Count(c=>native.Contains(c))+" shadowChunks="+casting+" "+BuildingLodOwnership.Diagnostics+" lastError="+lastError+" proxies="+entries.Count+" selected="+selected.Length+" budget="+lastBudget+" jobs="+works.Count+" openChunks="+open+" pendingUploads="+waiting.Count+" builds="+builds+" buildMs="+Interlocked.Read(ref buildMilliseconds)+" uploads="+uploads+" lastUploadMs="+UploadMs.ToString("F2")+" slowestUploadMs="+slowestUpload.ToString("F2")+" uploadBudgetMs="+pacer.Budget.ToString("F2")+" drawMs="+DrawMs.ToString("F2")+" meshCacheHits="+geometryCache.Hits+" meshCacheMisses="+geometryCache.Misses+" meshCacheWaiting="+geometryCache.Waiting+" meshCacheDropped="+geometryCache.Dropped+" stale="+stale+" abandoned="+abandoned+" early="+early+" selectMs="+selectMs.ToString("F1")+" selection="+generation+" visibleGpuMeshBytes="+bytes+" residentGpuMeshBytes="+residentBytes+" manual="+(manualTotal-manual.Count)+"/"+manualTotal+" "+StaticBlockLodService.Diagnostics;}}
  private static int Detail(Entry e){return e.Ring?Whole:Hull;}
  private static bool Open(Entry e,float now){return e.Dirty&&!e.Busy&&e.Ready==null&&now>=e.RetryAfter;}
  private void Release(Entry e){if(e.Pieces!=null)foreach(var piece in e.Pieces){residentBytes-=piece.Bytes;if(piece.Mesh!=null)UnityEngine.Object.Destroy(piece.Mesh);}e.Pieces=null;}
  private static void Unstage(Entry e){foreach(var piece in e.Staged)if(piece.Mesh!=null)UnityEngine.Object.Destroy(piece.Mesh);e.Staged.Clear();e.Ready=null;}
  private static void FreeMasks(Entry e){if(e.First!=null)UnityEngine.Object.Destroy(e.First);if(e.Second!=null)UnityEngine.Object.Destroy(e.Second);e.First=e.Second=null;}
  private void Free(Entry e){Release(e);Unstage(e);FreeMasks(e);}
  public void Stop(){BuildingLodOwnership.Reset();StaticBlockLodService.ChangedChunk-=Changed;cancellation.Cancel();foreach(var work in works)work.Task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);works.Clear();foreach(var e in entries.Values)Free(e);entries.Clear();order=new Entry[0];leaving.Clear();waiting.Clear();open=0;ground.Stop();geometryCache.Drain(2000);BytePool.Clear();}
 }
}
#endif
