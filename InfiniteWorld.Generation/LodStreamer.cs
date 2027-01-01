using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Chunks whose ground, water, trees or buildings are drawn by something more detailed. Sets are never changed after they were handed over.</summary>
 public sealed class LodMasks
 {
  public static readonly LodMasks None=new LodMasks(new HashSet<ChunkCoordinate>(),new HashSet<ChunkCoordinate>(),new HashSet<ChunkCoordinate>(),new HashSet<ChunkCoordinate>());
  public readonly HashSet<ChunkCoordinate> Terrain,Water,Trees,Buildings;public LodMasks(HashSet<ChunkCoordinate> terrain,HashSet<ChunkCoordinate> water,HashSet<ChunkCoordinate> trees,HashSet<ChunkCoordinate> buildings){Terrain=terrain;Water=water;Trees=trees;Buildings=buildings;}
 }
 /// <summary>Saved changes that reach a tile. Complete is false while some of them are still on their way.</summary>
 public sealed class LodEditSet
 {
  public static readonly LodEditSet None=new LodEditSet(null,true);public readonly IDictionary<ChunkCoordinate,LodChunkEdit> Chunks;public readonly bool Complete;
  /// <summary>Changes with the content. An unchanged stamp needs no new mesh.</summary>
  public readonly long Stamp;public LodEditSet(IDictionary<ChunkCoordinate,LodChunkEdit> chunks,bool complete,long stamp=0){Chunks=chunks;Complete=complete;Stamp=stamp;}
 }
 /// <summary>
 /// Decides which tile is built, meshed, uploaded and shown when. Free of Unity;
 /// every method belongs to one thread (the game's main thread), only tile work
 /// runs on the pool. Work that a move or teleport made useless is cancelled,
 /// and the number of tiles, jobs and waiting meshes is bounded by the plan.
 /// </summary>
 public sealed class LodStreamer:IDisposable
 {
  public sealed class Counters{public long Previews,Completed,Meshed,Cancelled,Discarded,Failed,EditRetries,Replans,MemoryHits,DiskHits;public int PeakJobs;public string LastFailure="none";}
  private sealed class Tile
  {
   public ProceduralTile Key;public LodTile Data;public int Wanted=1,Meshed;public LodTileMeshes Ready;public bool Present,InView,Shown,Refresh,Switch,Sorted;public double Retry;public double Poll=double.MaxValue,PollDelay;public long Stamp;public int Failures;public Job Work;public double Distance;
   public bool Complete{get{return Data!=null&&Data.Stage==LodTileStage.Complete&&!Refresh;}}
  }
  private sealed class Job{public CancellationTokenSource Cancel=new CancellationTokenSource();public Task<Result> Task;public int Revision;public bool Heavy,Polling;public Tile Owner;}
  private sealed class Result{public LodTile Data;public LodTileMeshes Meshes;public bool EditsComplete;public long Stamp;public int Source;}
  private readonly AdvancedWorldGenerator world;private readonly LodTileStore store;private LodTileMemory memory;private readonly Func<ProceduralTile,LodEditSet> edits;private readonly Func<int,LodMass> mass;private readonly byte[] layers;private readonly Dictionary<ProceduralTile,Tile> tiles=new Dictionary<ProceduralTile,Tile>();private readonly List<Job> jobs=new List<Job>();private readonly List<ProceduralTile> removed=new List<ProceduralTile>();
  private LodGraphicsSettings settings;private LodMasks masks=LodMasks.None;private LodDisc disc;private HashSet<ProceduralTile> plan=new HashSet<ProceduralTile>();private long planX,planZ;private bool planned,stopped;private int viewport=1080;private double fov=60;private double nextView;private int switchReach;private long aheadX,aheadZ;
  public readonly Counters Stats=new Counters();public readonly LodStageTimings Timings=new LodStageTimings();
  /// <summary>Pictures of the installed trees. Set before the first Update; null draws simple crowns.</summary>
  public LodImpostorSheet Impostors;
  public LodStreamer(AdvancedWorldGenerator world,LodTileStore store,LodGraphicsSettings settings,Func<ProceduralTile,LodEditSet> edits=null,Func<int,LodMass> mass=null,byte[] layers=null)
  {
   if(world==null||settings==null)throw new ArgumentNullException();this.world=world;this.store=store;this.edits=edits;this.mass=mass;this.layers=layers;this.settings=settings.Copy();memory=new LodTileMemory(MemoryBytes(settings));
  }
  private static long MemoryBytes(LodGraphicsSettings s){return Math.Min(s.CacheTiles*300000L,CacheLimits.Current.TileMemory);}
  public LodDisc Disc{get{return disc;}}public int Planned{get{return plan.Count;}}public int Jobs{get{return jobs.Count;}}public int WaitingUploads{get{return tiles.Values.Count(t=>t.Ready!=null);}}public int Tiles{get{return tiles.Count;}}public long MemoryBytesUsed{get{return memory.Bytes;}}
  public int Coarse{get{return plan.Count(k=>{Tile t;return !tiles.TryGetValue(k,out t)||!t.Complete;});}}
  /// <summary>True when every tile of the plan is final, meshed with the newest state and handed over.</summary>
  public bool Settled{get{return planned&&jobs.Count==0&&plan.All(k=>{Tile t;return tiles.TryGetValue(k,out t)&&t.Complete&&t.Present&&t.Ready==null&&t.Meshed==t.Wanted&&t.Poll==double.MaxValue;});}}
  public IEnumerable<ProceduralTile> Shown{get{return tiles.Values.Where(t=>t.Shown).Select(t=>t.Key);}}
  public bool IsShown(ProceduralTile key){Tile t;return tiles.TryGetValue(key,out t)&&t.Shown;}
  /// <summary>How far land is on screen without a gap in one direction, in blocks from this place.</summary>
  public int ShownDistance(long x,long z,double dx,double dz){int at=0;for(;at<settings.Radius;at+=64){long px=x+(long)Math.Round(dx*at),pz=z+(long)Math.Round(dz*at);bool found=false;for(int level=0;level<8&&!found;level++){Tile t;found=tiles.TryGetValue(new ProceduralTile(CoordinateConverter.FloorDivide(px,128<<level),CoordinateConverter.FloorDivide(pz,128<<level),level),out t)&&t.Shown;}if(!found)break;}return Math.Min(at,settings.Radius);}
  /// <summary>Shadows for new meshes, or null. The caller renews them on its own when the sun moves.</summary>
  public LodShade Light;
  /// <summary>Workers also prepare finished meshes for the graphics card (LodUpload).</summary>
  public bool PrepareUploads;
  /// <summary>What is on screen now. The tiles themselves never change.</summary>
  public LodTile[] Scene(){return tiles.Values.Where(t=>t.Shown&&t.Data!=null).Select(t=>t.Data).ToArray();}
  public LodTile Data(ProceduralTile key){Tile t;return tiles.TryGetValue(key,out t)?t.Data:null;}

  public void Configure(LodGraphicsSettings next)
  {
   bool rebuild=next.Geometry!=settings.Geometry||next.Material!=settings.Material,replan=rebuild||next.Radius!=settings.Radius||next.TileBudget!=settings.TileBudget;if(next.CacheTiles!=settings.CacheTiles)memory=new LodTileMemory(MemoryBytes(next));settings=next.Copy();if(!replan)return;planned=false;fresh=false;if(rebuild)foreach(var t in tiles.Values){t.Refresh=true;t.Wanted++;Stop(t);}
  }
  /// <summary>Recomputes everything that is loaded, ignoring both caches.</summary>
  public void Regenerate(){memory.Clear();fresh=true;foreach(var t in tiles.Values){t.Refresh=true;t.Wanted++;t.Retry=0;t.Failures=0;Stop(t);}}
  private bool fresh;
  /// <summary>
  /// Tiles closer than this contain every chunk, sorted, so that the caller can show and hide each of them at once (LodSwitch).
  /// It covers the loaded chunks and some room for what a fast vehicle reaches next. 0: every change of a mask makes a new mesh.
  /// </summary>
  public int SwitchReach{get{return switchReach;}set{if(value==switchReach)return;switchReach=value;foreach(var t in tiles.Values)Near(t);}}
  // Stays until the tile goes: walking back and forth at the edge causes no work.
  private void Near(Tile t){if(t.Switch||switchReach<=0||LodQualitySettings.Distance(t.Key,planX,planZ)>switchReach||t.Key.Size/LodTileSettings.Cells(settings,t.Key)>16)return;t.Switch=true;t.Wanted++;}
  /// <summary>Where the player will be in a moment. Only the order of the work follows it, never what is drawn.</summary>
  public void Ahead(long x,long z){aheadX=x;aheadZ=z;}
  /// <summary>A chunk was saved or changed: its tiles and those that share its border are meshed again.</summary>
  public void Changed(ChunkCoordinate chunk){for(int level=0;level<8;level++){int chunks=8<<level;for(int i=0;i<4;i++){long cx=chunk.X-(i&1),cz=chunk.Z-(i>>1);var key=new ProceduralTile(CoordinateConverter.FloorDivide(cx,chunks),CoordinateConverter.FloorDivide(cz,chunks),level);if(i>0&&!LodStreamingPolicy.Touches(key,chunk))continue;Tile t;if(tiles.TryGetValue(key,out t)){t.Wanted++;t.PollDelay=0;}}}}
  /// <summary>Returns the chunks that differ from before. Sorted tiles are left to the caller.</summary>
  public HashSet<ChunkCoordinate> SetMasks(LodMasks next)
  {
   var touched=new HashSet<ChunkCoordinate>();Difference(masks.Terrain,next.Terrain,touched);Difference(masks.Water,next.Water,touched);Difference(masks.Trees,next.Trees,touched);Difference(masks.Buildings,next.Buildings,touched);masks=next;if(touched.Count==0)return touched;
   var keys=new HashSet<ProceduralTile>();foreach(var c in touched)for(int level=0;level<8;level++)keys.Add(new ProceduralTile(CoordinateConverter.FloorDivide(c.X,8<<level),CoordinateConverter.FloorDivide(c.Z,8<<level),level));foreach(var key in keys){Tile t;if(tiles.TryGetValue(key,out t)&&!t.Sorted)t.Wanted++;}return touched;
  }
  private static void Difference(HashSet<ChunkCoordinate> a,HashSet<ChunkCoordinate> b,HashSet<ChunkCoordinate> result){if(object.ReferenceEquals(a,b))return;foreach(var c in a)if(!b.Contains(c))result.Add(c);foreach(var c in b)if(!a.Contains(c))result.Add(c);}

  /// <summary>Call once per frame. workers bounds background jobs; 0 still finishes changes close to the player.</summary>
  public void Update(long x,long z,double now,int workers,int viewportHeight,double verticalFov,Func<ProceduralTile,bool> inView=null)
  {
   if(stopped)return;if(viewportHeight>0&&(Math.Abs(viewportHeight-viewport)>viewport*.1||Math.Abs(verticalFov-fov)>12)){viewport=viewportHeight;fov=verticalFov;foreach(var t in tiles.Values)t.Wanted++;}
   Collect(now);if(!planned||Math.Abs((decimal)x-planX)>64||Math.Abs((decimal)z-planZ)>64)Plan(x,z);if(now>=nextView){nextView=now+.2;foreach(var t in tiles.Values){t.InView=inView==null||inView(t.Key);t.Distance=LodQualitySettings.Distance(t.Key,x,z);if(aheadX!=x||aheadZ!=z)t.Distance=Math.Min(t.Distance,LodQualitySettings.Distance(t.Key,aheadX,aheadZ));}}Schedule(now,workers);
  }
  private void Plan(long x,long z)
  {
   planX=x;planZ=z;planned=true;Stats.Replans++;var next=LodDisc.Around(x,z,settings.Radius);bool moved=!next.Equals(disc);var old=disc;disc=next;plan=new HashSet<ProceduralTile>(LodPlanner.Plan(x,z,settings.Radius,settings.TileBudget));
   foreach(var key in plan)if(!tiles.ContainsKey(key))tiles.Add(key,new Tile{Key=key,InView=true,Distance=LodQualitySettings.Distance(key,x,z)});foreach(var t in tiles.Values)Near(t);
   foreach(var t in tiles.Values.ToArray()){if(moved&&t.Data!=null&&!(old.Contains(t.Key)&&next.Contains(t.Key)))t.Wanted++;if(plan.Contains(t.Key))continue;Stop(t);t.Ready=null;if(!t.Shown)Remove(t);}Arrange();
  }
  private void Stop(Tile t){if(t.Work==null)return;t.Work.Cancel.Cancel();t.Work.Owner=null;t.Work=null;Stats.Cancelled++;}
  private void Remove(Tile t){Stop(t);tiles.Remove(t.Key);if(t.Present)removed.Add(t.Key);}
  /// <summary>Tiles whose meshes are no longer needed since the last call.</summary>
  public ProceduralTile[] DrainRemoved(){if(removed.Count==0)return none;var r=removed.ToArray();removed.Clear();return r;}private static readonly ProceduralTile[] none=new ProceduralTile[0];

  private static bool Inside(ProceduralTile outer,ProceduralTile inner){return outer.Level>=inner.Level&&inner.X>>(outer.Level-inner.Level)==outer.X&&inner.Z>>(outer.Level-inner.Level)==outer.Z;}
  // Swaps old tiles for new ones per quadtree branch, and only as a whole. No
  // ground is missing or drawn twice while a new plan fills in.
  private void Arrange()
  {
   var shown=tiles.Values.Where(t=>t.Shown).ToList();var waiting=tiles.Values.Where(t=>!t.Shown&&plan.Contains(t.Key)).ToList();
   foreach(var old in shown.ToArray())
   {
    if(plan.Contains(old.Key))continue;var finer=plan.Where(k=>Inside(old.Key,k)).ToArray();
    if(finer.Length>0){if(finer.All(k=>tiles[k].Present)){old.Shown=false;foreach(var k in finer)tiles[k].Shown=true;Remove(old);}continue;}
    // Coarser replacement, or outside of the circle now.
    var over=waiting.FirstOrDefault(t=>Inside(t.Key,old.Key));if(over==null&&!plan.Any(k=>Inside(k,old.Key))||over!=null&&over.Present||over==null){old.Shown=false;Remove(old);if(over!=null)over.Shown=true;}
   }
   foreach(var t in waiting)if(!t.Shown&&t.Present&&!shown.Any(o=>o.Shown&&(Inside(o.Key,t.Key)||Inside(t.Key,o.Key))))t.Shown=true;
  }
  private void Collect(double now)
  {
   for(int i=jobs.Count-1;i>=0;i--)
   {
    var job=jobs[i];if(!job.Task.IsCompleted)continue;jobs.RemoveAt(i);job.Cancel.Dispose();var t=job.Owner;var failure=job.Task.IsFaulted?job.Task.Exception.GetBaseException():null;if(t==null){Stats.Discarded++;continue;}t.Work=null;
    if(job.Task.IsCanceled||failure is OperationCanceledException){t.Retry=now+.05;continue;}
    if(failure!=null){Stats.Failed++;Stats.LastFailure=t.Key.X+","+t.Key.Z+",L"+t.Key.Level+" "+failure.GetType().Name+": "+failure.Message;t.Failures=Math.Min(6,t.Failures+1);t.Retry=now+Math.Min(30,.5*(1<<t.Failures));continue;}
    var r=job.Task.Result;t.Failures=0;t.PollDelay=r.EditsComplete?0:Math.Min(8,Math.Max(.5,job.Polling&&r.Meshes==null?t.PollDelay*2:.5));t.Poll=r.EditsComplete?double.MaxValue:now+t.PollDelay;if(!r.EditsComplete)Stats.EditRetries++;if(r.Meshes==null)continue;t.Stamp=r.Stamp;if(r.Data.Stage==LodTileStage.Complete){if(!t.Complete){Stats.Completed++;if(r.Source==1)Stats.MemoryHits++;else if(r.Source==2)Stats.DiskHits++;}t.Refresh=false;}else Stats.Previews++;Stats.Meshed++;t.Data=r.Data;t.Ready=r.Meshes;t.Meshed=job.Revision;t.Sorted=r.Meshes.Grid>0;
   }
  }
  // Lower runs first. Changes to what is on screen never wait for new land.
  private int Priority(Tile t){bool stale=t.Meshed!=t.Wanted;if(t.Present&&t.Data!=null&&stale&&!t.Refresh)return t.InView?0:1;if(!t.Present&&t.Data==null)return t.InView?2:3;if(!t.Complete)return t.InView?4:5;return stale?1:t.Poll<=clock?1:9;}private double clock;
  private void Schedule(double now,int workers)
  {
   clock=now;int limit=Math.Max(0,workers);if(jobs.Count>limit)return;int heavy=jobs.Count(j=>j.Heavy);List<Tile> due=null;foreach(var t in tiles.Values){if(t.Work!=null||t.Ready!=null||now<t.Retry||!plan.Contains(t.Key)&&!t.Shown||Priority(t)==9)continue;if(due==null)due=new List<Tile>();due.Add(t);}if(due==null)return;
   due.Sort((a,b)=>{int c=Priority(a)-Priority(b);if(c!=0)return c;c=a.Distance.CompareTo(b.Distance);if(c!=0)return c;c=a.Key.Level-b.Key.Level;return c!=0?c:a.Key.X!=b.Key.X?a.Key.X.CompareTo(b.Key.X):a.Key.Z.CompareTo(b.Key.Z);});
   foreach(var t in due)
   {
    int p=Priority(t);// One extra slot for quick changes; long final builds always leave a slot for a first view.
    if(p<=1?jobs.Count>limit:jobs.Count>=limit)break;bool finish=p>=4;if(finish&&heavy>=Math.Max(1,limit-1))break;if(finish)heavy++;Start(t,finish);
   }
  }
  private void Start(Tile t,bool finish)
  {
   var job=new Job{Owner=t,Revision=t.Wanted,Heavy=finish};var token=job.Cancel.Token;var key=t.Key;var data=t.Data;bool poll=t.Meshed==t.Wanted&&t.Complete&&t.Present;job.Polling=poll;long known=t.Stamp;int cells=LodTileSettings.Cells(settings,key),detail=settings.Geometry,share=LodForest.ShareFor(key.Level,detail);bool ignore=fresh&&t.Refresh,sorted=t.Switch;if(!t.Complete&&!finish&&data==null||finish)data=null;var q=disc;var m=masks;var cache=memory;var light=Light;bool prepare=PrepareUploads;double error=LodMesher.ErrorFor(key,LodTileSettings.Pixels(settings),viewport,fov);
   job.Task=Timings.Run(data!=null?"remesh":finish?"complete":"first",()=>
   {
    var r=new Result();if(data==null&&!ignore){data=cache.Get(key,cells,share);if(data!=null)r.Source=1;else if(store!=null){data=store.Read(key,cells,share);if(data!=null){r.Source=2;cache.Put(data);}}}
    if(data==null){data=finish?LodTileBuilder.Build(world,key,LodTileStage.Complete,cells,detail,token):LodTileBuilder.Build(world,key,LodTileStage.Landscape,Math.Min(cells,LodTileSettings.PreviewCells),detail,token);if(finish){cache.Put(data);if(store!=null)store.Write(data);}}
    token.ThrowIfCancellationRequested();var e=edits==null?LodEditSet.None:edits(key);r.EditsComplete=e.Complete;r.Stamp=e.Stamp;r.Data=data;if(poll&&e.Stamp==known)return r;var o=new LodMeshOptions{Error=error,Disc=q,Edits=e.Chunks,LayerOf=layers,MassOf=mass,Impostors=Impostors,Switchable=sorted&&LodMesher.CanSwitch(data)};
    o.AnyTerrainHidden=Any(m.Terrain,key);o.TerrainHidden=m.Terrain.Contains;o.AnyWaterHidden=Any(m.Water,key);o.WaterHidden=m.Water.Contains;o.AnyTreesHidden=Any(m.Trees,key);o.TreesHidden=m.Trees.Contains;o.AnyBuildingsHidden=Any(m.Buildings,key);o.BuildingsHidden=m.Buildings.Contains;
    r.Meshes=LodMesher.Build(data,o,token);if(light!=null){r.Meshes.Shade=light.Compute(data,token);r.Meshes.Light=light;}if(prepare)LodUpload.Prepare(r.Meshes);return r;
   },token);t.Work=job;jobs.Add(job);Stats.PeakJobs=Math.Max(Stats.PeakJobs,jobs.Count);
  }
  private static bool Any(HashSet<ChunkCoordinate> set,ProceduralTile k){long x=k.OriginX/16,z=k.OriginZ/16;int n=k.Size/16;if(set.Count<(long)n*n){foreach(var c in set)if(c.X>=x-1&&c.Z>=z-1&&c.X<=x+n&&c.Z<=z+n)return true;return false;}for(int j=-1;j<=n;j++)for(int i=-1;i<=n;i++)if(set.Contains(new ChunkCoordinate(x+i,z+j)))return true;return false;}
  /// <summary>Next finished mesh. The caller uploads it and calls Uploaded, or Rejected if that failed.</summary>
  public bool TryUpload(out ProceduralTile key,out LodTileMeshes meshes)
  {
   Tile best=null;foreach(var t in tiles.Values)if(t.Ready!=null&&(best==null||Rank(t)<Rank(best)))best=t;if(best==null){key=default(ProceduralTile);meshes=null;return false;}key=best.Key;meshes=best.Ready;return true;
  }
  private static double Rank(Tile t){return (t.Present&&t.Shown?0:t.InView?1e12:2e12)+t.Distance;}
  public void Uploaded(ProceduralTile key){Tile t;if(!tiles.TryGetValue(key,out t))return;bool first=!t.Present;t.Ready=null;t.Present=true;if(first)Arrange();}
  public void Rejected(ProceduralTile key,double now){Tile t;if(!tiles.TryGetValue(key,out t))return;t.Ready=null;t.Meshed=0;t.Retry=now+2;Stats.Failed++;}
  public void Dispose(){if(stopped)return;stopped=true;foreach(var t in tiles.Values)Stop(t);tiles.Clear();plan.Clear();foreach(var job in jobs){var c=job.Cancel;job.Task.ContinueWith(t=>{var ignored=t.Exception;c.Dispose();});}jobs.Clear();memory.Clear();}
 }
}
