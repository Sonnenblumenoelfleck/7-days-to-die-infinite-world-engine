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
  private sealed class Selection{public ChunkCoordinate[] Chunks;public HashSet<ChunkCoordinate> Ring;public Dictionary<ChunkCoordinate,HashSet<string>> Owners;}
  private Dictionary<ChunkCoordinate,HashSet<string>> owners=new Dictionary<ChunkCoordinate,HashSet<string>>();private HashSet<ChunkCoordinate> ring=new HashSet<ChunkCoordinate>();
  private sealed class Result{public NearMesh[] Meshes;public byte[] Biomes;public string CacheKey;}
  private sealed class Work{public Task<Dictionary<ChunkCoordinate,Result>> Task;public readonly Dictionary<ChunkCoordinate,KeyValuePair<int,int>> Chunks=new Dictionary<ChunkCoordinate,KeyValuePair<int,int>>();}
  private sealed class Entry{public NearPiece[] Pieces;public Texture2D First,Second;public MaterialPropertyBlock Ground;public bool Busy,Dirty=true,Force;public Result Ready;public readonly List<NearPiece> Staged=new List<NearPiece>();public int ReadyDetail,ReadyEpoch,Detail,Epoch;public string Error;public float RetryAfter;}
  private readonly StaticMeshCache geometryCache=new StaticMeshCache(System.IO.Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLodMeshes-v1",InfiniteNativeWorldAdapter.BoundWorldId,AdvancedWorldProfile.Fingerprint(AdvancedWorldAdapter.Source.Terrain.Profile,AdvancedWorldAdapter.Source.Features,AdvancedWorldAdapter.Source.CityDensity,AdvancedWorldAdapter.Source.Settings)));private readonly Dictionary<ChunkCoordinate,Entry> entries=new Dictionary<ChunkCoordinate,Entry>();private readonly List<Work> works=new List<Work>();private readonly NearGround ground=new NearGround();private static readonly System.Collections.Concurrent.ConcurrentBag<NativeChunkMesher> meshers=new System.Collections.Concurrent.ConcurrentBag<NativeChunkMesher>();private CancellationTokenSource cancellation=new CancellationTokenSource();private Task<Selection> selecting;private ChunkCoordinate[] selected=new ChunkCoordinate[0];private long selectionX,selectionZ;private bool positioned;private int selectingGeneration;private float nextSelection;private int generation;public string Status="Static proxies preparing";private readonly HashSet<ChunkCoordinate> manual=new HashSet<ChunkCoordinate>();private readonly LodRebuildTracker<ChunkCoordinate> rebuild=new LodRebuildTracker<ChunkCoordinate>();private long builds,uploads,stale;private double slowestUpload;private long buildMilliseconds;private int manualTotal;private readonly HashSet<string> reportedErrors=new HashSet<string>();private string lastError="none";
  private long readyVersion;/// <summary>Changes whenever TerrainReady does.</summary>
  public long Version{get{return readyVersion;}}
  /// <summary>Blocks from the player within which buildings keep their real shapes.</summary>
  public static int Reach(LodGraphicsSettings s,int loaded){int near=s.Buildings==0?192:s.Buildings==1?320:s.Buildings==2?512:768;return Math.Max(near,loaded+NearRing.Width(s)*16+64);}
  /// <summary>Chunks of buildings behind the ring.</summary>
  private static int Budget(LodGraphicsSettings s){return s.Buildings==0?96:s.Buildings==1?192:s.Buildings==2?384:768;}
  private bool hasSelection;private int selectedGeneration,selectedNative,selectedRadius,selectedCache;private long selectedX,selectedZ;private KeyValuePair<ChunkCoordinate,long>[] selectedRevisions;
  public StaticBlockProxies(){StaticBlockLodService.ChangedChunk+=Changed;}
  private void Changed(ChunkCoordinate chunk){foreach(var row in entries)if(Math.Abs((decimal)row.Key.X-chunk.X)<=1&&Math.Abs((decimal)row.Key.Z-chunk.Z)<=1){row.Value.Dirty=true;row.Value.Epoch++;}}
  public int ManualPending{get{return manual.Count;}}public int ManualTotal{get{return manualTotal;}}public int ManualRetired{get{return rebuild.Retired;}}public int ManualErrors{get{return manual.Count(c=>entries.ContainsKey(c)&&entries[c].Error!=null);}}
  public bool NeedsWork{get{return selected.Any(c=>!entries.ContainsKey(c)||entries[c].Dirty);}}
  public int PendingJobs{get{return works.Count;}}
  public void Regenerate(HashSet<ChunkCoordinate> native){manual.Clear();foreach(var row in entries)if(!native.Contains(row.Key)){row.Value.Dirty=true;row.Value.Epoch++;row.Value.Force=true;manual.Add(row.Key);}manualTotal=manual.Count;rebuild.Begin(manual);}
  private static Selection Select(AdvancedWorldGenerator source,long x,long z,int radius,int edge,int budget,HashSet<ChunkCoordinate> native,List<ChunkCoordinate> near,CancellationToken token)
  {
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
   selected.ExceptWith(ring);return new Selection{Ring=ring,Chunks=near.Concat(selected.OrderBy(distance).ThenBy(c=>c.X).ThenBy(c=>c.Z)).ToArray(),Owners=owners.Where(pair=>selected.Contains(pair.Key)||ring.Contains(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value)};
  }
  private static readonly int[] groups={0,1,2,5};
  /// <summary>Meshes of some chunks that lie together. What is on the disk is read, the rest is built with one shared border of neighbours.</summary>
  private Dictionary<ChunkCoordinate,Result> Build(Dictionary<ChunkCoordinate,int> wanted,AdvancedWorldGenerator source,CancellationToken token,bool force)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();var result=new Dictionary<ChunkCoordinate,Result>();var known=new Dictionary<ChunkCoordinate,StaticBlockSnapshot>();var names=new Dictionary<ChunkCoordinate,string>();bool pending=false;
   // All missing chunks are asked for at once, then the job is tried again.
   Func<ChunkCoordinate,StaticBlockSnapshot> read=c=>{StaticBlockSnapshot s;if(!known.TryGetValue(c,out s)){try{s=StaticBlockSource.Read(c,source,token);}catch(StaticLodPendingException){pending=true;s=null;}known.Add(c,s);}return s;};
   // A generated chunk is known by its place, because the folder belongs to one generator. A saved one is known by its content.
   Func<ChunkCoordinate,string> name=c=>{string n;if(names.TryGetValue(c,out n))return n;bool saved=false;try{saved=StaticBlockSource.Saved(c);}catch(StaticLodPendingException){pending=true;}if(!saved)n="g";else{var s=read(c);n=s==null?"":s.ContentHash();}names.Add(c,n);return n;};
   var keys=new Dictionary<ChunkCoordinate,string>();foreach(var c in wanted.Keys){var text=new System.Text.StringBuilder();for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)text.Append(name(new ChunkCoordinate(c.X+x,c.Z+z))).Append('/');keys.Add(c,geometryCache.Key(c.X+":"+c.Z+":"+text,wanted[c]));}
   if(pending)throw new StaticLodPendingException();if(!force)foreach(var row in keys){token.ThrowIfCancellationRequested();byte[] biomes;var cached=geometryCache.Read(row.Value,out biomes);if(cached!=null)result.Add(row.Key,new Result{Meshes=cached,Biomes=biomes,CacheKey=row.Value});}
   var open=wanted.Keys.Where(c=>!result.ContainsKey(c)).ToArray();if(open.Length==0)return result;
   long left=open.Min(c=>c.X),front=open.Min(c=>c.Z);int width=(int)(open.Max(c=>c.X)-left)+1,depth=(int)(open.Max(c=>c.Z)-front)+1;for(int z=-1;z<=depth;z++)for(int x=-1;x<=width;x++)read(new ChunkCoordinate(left+x,front+z));if(pending)throw new StaticLodPendingException();
   NativeChunkMesher mesher;if(!meshers.TryTake(out mesher))mesher=new NativeChunkMesher();Dictionary<ChunkCoordinate,VoxelMesh[]> built;try{built=mesher.Build(new ChunkCoordinate(left,front),width,depth,read,token,c=>open.Contains(c));}finally{meshers.Add(mesher);}
   BuildingHull hull=null;if(open.Any(c=>wanted[c]==Hull))hull=NearMesh.Outline(left-1,front-1,width+2,depth+2,read);
   foreach(var c in open)
   {
    var meshes=new List<NearMesh>();foreach(int g in groups){var m=NearMesh.From(built[c][g],g);if(m!=null&&wanted[c]==Hull&&(g==0||g==2)){int ox=(int)(c.X-left+1)*16,oz=(int)(c.Z-front+1)*16;m=m.Outside((x,y,z)=>hull.Visible(ox+x,y,oz+z));}if(m!=null)meshes.Add(m);}
    var one=new Result{Meshes=meshes.ToArray(),CacheKey=keys[c],Biomes=NearGround.Biomes(c,(x,z)=>read(new ChunkCoordinate(CoordinateConverter.FloorDivide(x,16),CoordinateConverter.FloorDivide(z,16))).Biomes[(int)CoordinateConverter.PositiveRemainder(z,16)*16+(int)CoordinateConverter.PositiveRemainder(x,16)])};geometryCache.Write(one.CacheKey,one.Meshes,one.Biomes);result.Add(c,one);
   }
   Interlocked.Add(ref buildMilliseconds,clock.ElapsedMilliseconds);return result;
  }
  private HashSet<ChunkCoordinate> chosen=new HashSet<ChunkCoordinate>();
  /// <summary>Chunks whose ground, water and buildings are drawn from here.</summary>
  public HashSet<ChunkCoordinate> TerrainReady(){return new HashSet<ChunkCoordinate>(entries.Where(r=>r.Value.Pieces!=null&&chosen.Contains(r.Key)).Select(r=>r.Key));}
  public void Update(World world,HashSet<ChunkCoordinate> native,HashSet<ChunkCoordinate> masked,Camera camera,LodGraphicsSettings settings,int terrainJobs,bool terrainNeedsWork,int uploadBudget)
  {
   if(!AdvancedWorldAdapter.Enabled||MeshDescription.meshes==null)return;var player=world.GetPrimaryPlayer();if(player==null)return;var p=player.GetBlockPosition();if(positioned&&LodCoverage.Discontinuity(p.x,p.z,selectionX,selectionZ,256)){generation++;cancellation.Cancel();selected=new ChunkCoordinate[0];chosen=new HashSet<ChunkCoordinate>();readyVersion++;nextSelection=0;manual.Clear();foreach(var e in entries.Values){e.Epoch++;e.Dirty=true;}}selectionX=p.x;selectionZ=p.z;positioned=true;
   if(selecting!=null&&selecting.IsCompleted){if(selecting.IsFaulted){var error=selecting.Exception;hasSelection=false;Status="Static selection failed";}else if(!selecting.IsCanceled&&selectingGeneration==generation){selected=selecting.Result.Chunks;chosen=new HashSet<ChunkCoordinate>(selected);ring=selecting.Result.Ring;readyVersion++;owners=selecting.Result.Owners;}selecting=null;}
   int loaded=GameUtils.GetViewDistance()*16,reach=Math.Min(settings.Radius,Reach(settings,loaded)),edge=Math.Max(0,loaded-NearRing.Prepared(settings)*16),budget=Budget(settings);var known=StaticBlockLodService.KnownRevisions();bool moved=!hasSelection||generation!=selectedGeneration||Math.Abs((decimal)p.x-selectedX)>=16||Math.Abs((decimal)p.z-selectedZ)>=16||!object.ReferenceEquals(known,selectedRevisions)||native.Count!=selectedNative||reach!=selectedRadius||budget+NearRing.Chunks(settings)!=selectedCache;
   if(selecting==null&&Time.realtimeSinceStartup>=nextSelection&&moved){hasSelection=true;selectedGeneration=generation;selectedX=p.x;selectedZ=p.z;selectedRevisions=known;selectedNative=native.Count;selectedRadius=reach;selectedCache=budget+NearRing.Chunks(settings);if(cancellation.IsCancellationRequested){cancellation.Dispose();cancellation=new CancellationTokenSource();}nextSelection=Time.realtimeSinceStartup+1;var token=cancellation.Token;selectingGeneration=generation;var nativeCoverage=new HashSet<ChunkCoordinate>(native);var before=ring;var here=new ChunkCoordinate(CoordinateConverter.FloorDivide(p.x,16),CoordinateConverter.FloorDivide(p.z,16));var limits=settings.Copy();selecting=Task.Run(()=>Select(AdvancedWorldAdapter.Source,p.x,p.z,reach,edge,budget,nativeCoverage,NearRing.Select(here,loaded/16,limits,nativeCoverage,before),token),token);}
   var retain=chosen;var relevantManual=retain;rebuild.Retain(relevantManual);manual.RemoveWhere(key=>!relevantManual.Contains(key));foreach(var key in entries.Keys.ToArray())if(!retain.Contains(key)&&!masked.Contains(key)&&!entries[key].Busy){if(entries[key].Pieces!=null)readyVersion++;Free(entries[key]);entries.Remove(key);}
   foreach(var work in works.Where(w=>w.Task.IsCompleted).ToArray())
   {
    works.Remove(work);bool failed=work.Task.IsFaulted;Exception reason=failed?work.Task.Exception.GetBaseException():null;if(failed&&!(reason is StaticLodPendingException)){lastError=reason.GetType().Name+":"+reason.Message;if(reportedErrors.Count<8&&reportedErrors.Add(lastError))new InfiniteWorld.Bridge.GameLog().Error("PP7_STATIC_MESH_FAILED",reason);}
    foreach(var row in work.Chunks)
    {
     Entry e;if(!entries.TryGetValue(row.Key,out e))continue;e.Busy=false;if(failed){e.Error=reason is StaticLodPendingException?null:lastError;e.RetryAfter=Time.realtimeSinceStartup+(e.Error==null?1:5);e.Dirty=true;continue;}
     if(work.Task.IsCanceled||e.Epoch!=row.Value.Value){stale++;e.Dirty=true;continue;}e.Ready=work.Task.Result[row.Key];e.ReadyDetail=row.Value.Key;e.ReadyEpoch=e.Epoch;
    }
   }
   // Nearest first, mesh by mesh, a few milliseconds per picture. The old meshes stay until the new ones are complete.
   var uploadClock=System.Diagnostics.Stopwatch.StartNew();int uploading=0;bool spent=false;foreach(var key in selected)
   {
    Entry e;if(!entries.TryGetValue(key,out e)||e.Ready==null)continue;if(spent||uploading>=uploadBudget)break;var data=e.Ready;
    try{while(e.Staged.Count<data.Meshes.Length){if(uploadClock.Elapsed.TotalMilliseconds>=2){spent=true;break;}var m=data.Meshes[e.Staged.Count];var mesh=m.Upload();e.Staged.Add(new NearPiece{Triangles=m.TriangleCount,Bytes=m.Bytes,Group=m.Group,Textures=m.Textures,Mesh=mesh,Bounds=mesh.bounds});}}
    catch(Exception error)when(FaultPolicy.Handleable(error)){Unstage(e);geometryCache.Remove(data.CacheKey);e.Error=lastError="Static proxy upload failed "+error.Message;e.Dirty=true;e.RetryAfter=Time.realtimeSinceStartup+5;continue;}
    if(e.Staged.Count<data.Meshes.Length)break;uploading++;Release(e);e.Pieces=e.Staged.ToArray();e.Staged.Clear();e.Ready=null;if(e.First==null){e.First=NearGround.Mask("IWE near chunk biome mask 1");e.Second=NearGround.Mask("IWE near chunk biome mask 2");e.Ground=ground.Properties(e.First,e.Second);}NearGround.Paint(key,data.Biomes,e.First,e.Second);
    e.Error=null;e.Force=false;e.Detail=e.ReadyDetail;e.Dirty=e.ReadyEpoch!=e.Epoch;readyVersion++;manual.Remove(key);rebuild.Complete(key);uploads++;
   }
   slowestUpload=Math.Max(slowestUpload,uploadClock.Elapsed.TotalMilliseconds);
   float time=Time.realtimeSinceStartup;foreach(var key in selected){Entry e;if(!entries.TryGetValue(key,out e))entries.Add(key,e=new Entry());if(e.Pieces!=null&&e.Detail>Detail(key))e.Dirty=true;}
   if(settings.BackgroundGenerationAllowed)foreach(var key in selected)
   {
    int reserveTerrain=terrainNeedsWork&&terrainJobs==0&&(settings.Workers>1||Time.frameCount%2!=0)?1:0;if(works.Count+terrainJobs>=settings.Workers-reserveTerrain)break;if(!Open(key,time))continue;
    long rx=CoordinateConverter.FloorDivide(key.X,Region),rz=CoordinateConverter.FloorDivide(key.Z,Region);var work=new Work();var wanted=new Dictionary<ChunkCoordinate,int>();bool force=false;
    for(int z=0;z<Region;z++)for(int x=0;x<Region;x++){var c=new ChunkCoordinate(rx*Region+x,rz*Region+z);if(!chosen.Contains(c)||!Open(c,time))continue;var e=entries[c];e.Busy=true;force|=e.Force;wanted.Add(c,Detail(c));work.Chunks.Add(c,new KeyValuePair<int,int>(Detail(c),e.Epoch));}
    var token=cancellation.Token;var source=AdvancedWorldAdapter.Source;work.Task=Task.Run(()=>Build(wanted,source,token,force),token);works.Add(work);builds++;
   }
   ground.Refresh(time);
   // A loaded chunk counts only after its last mesh was verified, therefore the sets are what is really on screen.
   var ready=new HashSet<ChunkCoordinate>(entries.Where(r=>retain.Contains(r.Key)&&r.Value.Pieces!=null).Select(r=>r.Key));BuildingLodOwnership.Publish(native,ready);
   int fragments=0,casting=0,calls=0,near=0;var visibleIds=new HashSet<string>();var planes=GeometryUtility.CalculateFrustumPlanes(camera);long triangles=0,bytes=0,resident=0,farTriangles=0;var eye=camera.transform.position;float shadowReach=settings.Shadows>=3?QualitySettings.shadowDistance:0;
   foreach(var row in entries)
   {
    var e=row.Value;if(e.Pieces==null)continue;foreach(var piece in e.Pieces)resident+=piece.Bytes;if(native.Contains(row.Key)||!retain.Contains(row.Key)&&!masked.Contains(row.Key))continue;
    var offset=new Vector3((float)((decimal)row.Key.X*16-(decimal)Origin.position.x),-Origin.position.y,(float)((decimal)row.Key.Z*16-(decimal)Origin.position.z));var matrix=Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one);
    // Real shadows where the game draws shadows at all; further away the shade is part of the distant ground.
    var middle=offset+new Vector3(8,eye.y-offset.y,8);bool cast=shadowReach>0&&(middle-eye).magnitude<shadowReach+16;if(cast)casting++;bool cut=masked.Contains(row.Key),blocks=retain.Contains(row.Key)&&!BuildingLodOwnership.NativeOwns(row.Key),seen=false;
    foreach(var piece in e.Pieces)
    {
     // Ground and water replace the distant tile, which is cut out here; buildings replace the model of the game.
     if(piece.Mesh==null||!(piece.Group==5||piece.Group==1?cut:blocks))continue;var bounds=piece.Bounds;bounds.center+=offset;if(!cast&&!GeometryUtility.TestPlanesAABB(planes,bounds))continue;var description=MeshDescription.meshes[piece.Group];var mode=cast&&description.bCastShadows?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;
     fragments++;seen=true;bytes+=piece.Bytes;if(e.Detail==Whole)triangles+=piece.Triangles;else farTriangles+=piece.Triangles;
     for(int sub=0;sub<piece.Mesh.subMeshCount;sub++){var material=ground.Of(piece,sub);if(material==null)continue;Graphics.DrawMesh(piece.Mesh,matrix,material,0,camera,sub,piece.Group==5?e.Ground:null,mode,description.bReceiveShadows);calls++;}
    }
    if(!seen)continue;near++;HashSet<string> ids;if(blocks&&owners.TryGetValue(row.Key,out ids))visibleIds.UnionWith(ids);
   }
   Status="Static visibleGlobalBuildingIds="+visibleIds.Count+" buildingMaterialFragments="+fragments+" ownership=global-chunk-single-entry reach="+reach+" firstLevel="+NearRing.Names[settings.NearDetail]+" ringChunks="+ring.Count(c=>!native.Contains(c))+" ringReady="+ring.Count(c=>ready.Contains(c)&&!native.Contains(c))+" drawnChunks="+near+" drawCalls="+calls+" ringTriangles="+triangles+" hullTriangles="+farTriangles+" preparedInsideLoaded="+ready.Count(c=>native.Contains(c))+" shadowChunks="+casting+" "+BuildingLodOwnership.Diagnostics+" lastError="+lastError+" proxies="+entries.Count+" selected="+selected.Length+" budget="+budget+" jobs="+works.Count+" pendingUploads="+entries.Values.Count(v=>v.Ready!=null)+" builds="+builds+" buildMs="+Interlocked.Read(ref buildMilliseconds)+" uploads="+uploads+" slowestUploadMs="+slowestUpload.ToString("F2")+" meshCacheHits="+geometryCache.Hits+" meshCacheMisses="+geometryCache.Misses+" stale="+stale+" selection="+generation+" visibleGpuMeshBytes="+bytes+" residentGpuMeshBytes="+resident+" manual="+(manualTotal-manual.Count)+"/"+manualTotal+" "+StaticBlockLodService.Diagnostics;
  }
  private int Detail(ChunkCoordinate c){return ring.Contains(c)?Whole:Hull;}
  private bool Open(ChunkCoordinate c,float now){Entry e;return entries.TryGetValue(c,out e)&&e.Dirty&&!e.Busy&&e.Ready==null&&now>=e.RetryAfter;}
  private static void Release(Entry e){if(e.Pieces!=null)foreach(var piece in e.Pieces)if(piece.Mesh!=null)UnityEngine.Object.Destroy(piece.Mesh);e.Pieces=null;}
  private static void Unstage(Entry e){foreach(var piece in e.Staged)if(piece.Mesh!=null)UnityEngine.Object.Destroy(piece.Mesh);e.Staged.Clear();e.Ready=null;}
  private static void Free(Entry e){Release(e);Unstage(e);if(e.First!=null)UnityEngine.Object.Destroy(e.First);if(e.Second!=null)UnityEngine.Object.Destroy(e.Second);e.First=e.Second=null;}
  public void Stop(){BuildingLodOwnership.Reset();StaticBlockLodService.ChangedChunk-=Changed;cancellation.Cancel();foreach(var work in works)work.Task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);works.Clear();foreach(var e in entries.Values)Free(e);entries.Clear();ground.Stop();}
 }
}
#endif
