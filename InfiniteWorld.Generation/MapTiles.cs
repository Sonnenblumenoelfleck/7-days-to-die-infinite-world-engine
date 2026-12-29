using System;using System.Collections.Concurrent;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Threading;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Turns exploration records into map pixels the way the game does: its colours, and its soft edge towards unexplored neighbours.
 /// Works on plain arrays only and may run on any thread.
 /// </summary>
 public sealed class MapTileComposer<T>
 {
  /// <summary>Stamp of a tile that was never drawn, and of one without a record.</summary>
  public const ulong Never=0,Unexplored=1;
  private readonly T[] opaque=new T[65536];private readonly Func<ushort,byte,T> colour;private readonly byte[][] masks;
  public MapTileComposer(Func<ushort,byte,T> colour,byte[][] masks){if(masks==null||masks.Length!=13||masks.Any(m=>m==null||m.Length!=256))throw new ArgumentException("masks");this.colour=colour;this.masks=masks;for(int i=0;i<65536;i++)opaque[i]=colour((ushort)i,255);}
  /// <summary>Which of the 13 edge masks of the game applies. neighbours: MapVisualRevision.Neighbors.</summary>
  public static int Mask(byte neighbours)
  {
   bool sw=(neighbours&1)!=0,s=(neighbours&2)!=0,se=(neighbours&4)!=0,w=(neighbours&8)!=0,e=(neighbours&16)!=0,nw=(neighbours&32)!=0,n=(neighbours&64)!=0,ne=(neighbours&128)!=0;
   if(n&&s&&w&&e)return !nw?9:!ne?10:!se?11:sw?4:12;return (s?n?3:6:0)+(w?e?1:2:0);
  }
  public static ulong Stamp(ushort[] record,byte neighbours){if(record==null)return Unexplored;unchecked{ulong h=14695981039346656037UL^neighbours;for(int i=0;i<256;i++)h=(h^record[i])*1099511628211UL;return h<2?h+2:h;}}
  public void Draw(ushort[] record,byte neighbours,bool fog,T[] pixels){int mask=fog?Mask(neighbours):4;var alpha=masks[mask];for(int i=0;i<256;i++)pixels[i]=alpha[i]==255?opaque[record[i]]:colour(record[i],alpha[i]);}
 }
 public struct MapTileRequest{public ChunkCoordinate Chunk;public ulong Stamp;}
 public struct MapTileResult<T>{public ChunkCoordinate Chunk;public ulong Stamp;/// <summary>Null for an unexplored chunk.</summary>
  public T[] Pixels;}
 /// <summary>
 /// Compares and draws map tiles on a worker, one batch after the other. The owner hands over a batch when the previous one is done, so what is
 /// visible now always comes next and nothing outdated waits in a line. Only tiles whose record differs from what is drawn come back.
 /// </summary>
 public sealed class MapTileWorker<T>
 {
  private readonly ConcurrentQueue<MapTileResult<T>> done=new ConcurrentQueue<MapTileResult<T>>();private readonly ConcurrentBag<T[]> spare=new ConcurrentBag<T[]>();private readonly Action<Action> start;private int busy,epoch;private long compared,drawn,ticks;private readonly long[] recent=new long[2048];private int recentCount;private readonly object gate=new object();private volatile Exception failure;
  /// <summary>start runs an action on a worker, or at once.</summary>
  public MapTileWorker(Action<Action> start){this.start=start;}
  public bool Busy{get{return Volatile.Read(ref busy)!=0;}}public int Waiting{get{return done.Count;}}public Exception Failure{get{return failure;}}
  public long Compared{get{return Interlocked.Read(ref compared);}}public long Drawn{get{return Interlocked.Read(ref drawn);}}
  public double HitRate{get{long c=Compared;return c==0?0:1-Drawn/(double)c;}}
  /// <summary>record: colours of a chunk or null. It may be written to by the game meanwhile; a torn copy differs from the next one and is drawn again.</summary>
  public bool Begin(MapTileRequest[] batch,Func<ChunkCoordinate,ushort[]> record,Func<ChunkCoordinate,byte> neighbours,MapTileComposer<T> composer,bool fog)
  {
   if(failure!=null||Interlocked.CompareExchange(ref busy,1,0)!=0)return false;int mine=Volatile.Read(ref epoch);
   try{start(()=>{try{var copy=new ushort[256];foreach(var r in batch){if(Volatile.Read(ref epoch)!=mine)break;One(r,record,neighbours,composer,fog,copy,mine);}}catch(Exception e){failure=e;}finally{Volatile.Write(ref busy,0);}});}
   catch{Volatile.Write(ref busy,0);throw;}
   return true;
  }
  private void One(MapTileRequest r,Func<ChunkCoordinate,ushort[]> record,Func<ChunkCoordinate,byte> neighbours,MapTileComposer<T> composer,bool fog,ushort[] copy,int mine)
  {
   long begin=Stopwatch.GetTimestamp();var live=record(r.Chunk);if(live!=null&&live.Length!=256)live=null;byte near=0;if(live!=null){Array.Copy(live,copy,256);near=neighbours(r.Chunk);}ulong stamp=MapTileComposer<T>.Stamp(live==null?null:copy,near);Interlocked.Increment(ref compared);if(stamp==r.Stamp)return;
   T[] pixels=null;if(live!=null){if(!spare.TryTake(out pixels))pixels=new T[256];composer.Draw(copy,near,fog,pixels);}long took=Stopwatch.GetTimestamp()-begin;Interlocked.Increment(ref drawn);Interlocked.Add(ref ticks,took);lock(gate){recent[recentCount++%recent.Length]=took;}
   // Work of a map that has been left meanwhile must never reach the next one.
   lock(gate){if(Volatile.Read(ref epoch)==mine)done.Enqueue(new MapTileResult<T>{Chunk=r.Chunk,Stamp=stamp,Pixels=pixels});}
  }
  public bool TryTake(out MapTileResult<T> result){return done.TryDequeue(out result);}
  public void Return(T[] pixels){if(pixels!=null&&spare.Count<2048)spare.Add(pixels);}
  /// <summary>Another world or record: results on their way are dropped.</summary>
  public void Cancel(){lock(gate){epoch++;MapTileResult<T> old;while(done.TryDequeue(out old));}failure=null;}
  /// <summary>Average and 95th percentile of the time for one changed tile in microseconds.</summary>
  public void Times(out double average,out double p95){long[] sorted;lock(gate)sorted=recent.Take(Math.Min(recentCount,recent.Length)).OrderBy(v=>v).ToArray();double unit=1e6/Stopwatch.Frequency;long d=Drawn;average=d==0?0:Interlocked.Read(ref ticks)*unit/d;p95=sorted.Length==0?0:sorted[(int)((sorted.Length-1)*.95)]*unit;}
 }
 /// <summary>
 /// The server of the game answers a reported map centre with the explored chunks 8 around it and nothing beyond. For a larger view several centres
 /// are reported one after the other, from the middle outwards. The server alone decides what this player has explored.
 /// </summary>
 public sealed class MapRequestSweep
 {
  public const int Reach=8,Step=Reach*2+1;private readonly Dictionary<ChunkCoordinate,int> asked=new Dictionary<ChunkCoordinate,int>();
  public int Asked{get{return asked.Count;}}
  /// <summary>The map was opened or belongs to another record: everything may be asked for again.</summary>
  public void Clear(){asked.Clear();}
  public static ChunkCoordinate Cell(long chunkX,long chunkZ){return new ChunkCoordinate(CoordinateConverter.FloorDivide(chunkX+Reach,Step),CoordinateConverter.FloorDivide(chunkZ+Reach,Step));}
  /// <summary>Next centre in chunks for a view around a chunk with this half width, or false if everything has been asked for.</summary>
  public bool Next(long chunkX,long chunkZ,int half,out ChunkCoordinate centre)
  {
   if(asked.Count>4096)asked.Clear();var low=Cell(chunkX-half,chunkZ-half);var high=Cell(chunkX+half,chunkZ+half);var mid=Cell(chunkX,chunkZ);long best=long.MaxValue;var pick=mid;
   for(long z=low.Z;z<=high.Z;z++)for(long x=low.X;x<=high.X;x++){int n;var c=new ChunkCoordinate(x,z);asked.TryGetValue(c,out n);if(n>0)continue;long far=Math.Max(Math.Abs(x-mid.X),Math.Abs(z-mid.Z));if(far<best){best=far;pick=c;}}
   centre=new ChunkCoordinate(pick.X*Step,pick.Z*Step);if(best==long.MaxValue)return false;asked[pick]=1;return true;
  }
 }
}
