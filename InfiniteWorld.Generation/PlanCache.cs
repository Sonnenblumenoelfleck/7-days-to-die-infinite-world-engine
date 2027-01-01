using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Threads one planning step may use. The client lowers it to its worker budget, so that background planning does not take the cores the game needs.</summary>
 public static class PlanWork
 {
  private static volatile int threads=Math.Max(1,Environment.ProcessorCount/2);
  public static int Threads{get{return threads;}set{threads=Math.Max(1,Math.Min(Environment.ProcessorCount,value));}}
  /// <summary>Who runs the helpers, null for the pool of the runtime. May run a helper late or not at all; For never waits for one that has not started.</summary>
  public static volatile Action<Action> Helper;
  /// <summary>
  /// Runs body for 0..count-1 on the calling thread and up to workers-1 pool threads. Unlike Parallel.For it never waits for a helper that has not
  /// started: planners call this while others wait for their result, and if those others are all threads of the pool, no helper can ever start.
  /// </summary>
  public static void For(int count,int workers,Action<int> body)
  {
   if(body==null)throw new ArgumentNullException("body");if(count<=0)return;workers=Math.Min(workers,count);if(workers<2){for(int i=0;i<count;i++)body(i);return;}
   var run=new Shared(count,body);var helper=Helper;for(int i=1;i<workers;i++)if(helper!=null)helper(run.Work);else ThreadPool.QueueUserWorkItem(_=>run.Work());run.Work();run.Finish();
  }
  private sealed class Shared
  {
   private readonly object gate=new object();private readonly int count;private readonly Action<int> body;private int next,busy;private Exception failure;
   public Shared(int count,Action<int> body){this.count=count;this.body=body;}
   public void Work()
   {
    while(true)
    {
     int item;lock(gate){if(failure!=null||next>=count)return;item=next++;busy++;}
     Exception failed=null;try{body(item);}catch(Exception e){failed=e;}
     lock(gate){busy--;if(failed!=null&&failure==null)failure=failed;if(busy==0)Monitor.PulseAll(gate);}
    }
   }
   /// <summary>Only for the caller, after its own Work: nothing is left to take, so this waits for parts that really run.</summary>
   public void Finish(){lock(gate){while(busy>0)Monitor.Wait(gate);if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();}}
  }
 }
 /// <summary>
 /// Bounded cache of immutable, deterministic plans. Finished plans are read without
 /// a lock. Different keys build in parallel; the same key is built once and shared.
 /// Planners depend on each other in one direction only (places, roads, settlements,
 /// water, terrain), so waiting for a build cannot form a cycle.
 /// </summary>
 internal sealed class PlanCache<TKey,TValue> where TKey:IEquatable<TKey> where TValue:class
 {
  private readonly ConcurrentDictionary<TKey,Lazy<TValue>> map=new ConcurrentDictionary<TKey,Lazy<TValue>>();private readonly Queue<TKey> order=new Queue<TKey>();private readonly int capacity;private readonly Func<TKey,TValue> build;private long hits,misses;
  public PlanCache(int capacity,Func<TKey,TValue> build){if(capacity<1)throw new ArgumentOutOfRangeException("capacity");this.capacity=capacity;this.build=build??throw new ArgumentNullException("build");}
  public int Count{get{return map.Count;}}public long Hits{get{return Interlocked.Read(ref hits);}}public long Misses{get{return Interlocked.Read(ref misses);}}
  public TValue Get(TKey key)
  {
   Lazy<TValue> entry;if(map.TryGetValue(key,out entry)){if(entry.IsValueCreated)return entry.Value;}else entry=Order(key);
   // A failed build must not poison the key for the rest of the session.
   try{return entry.Value;}catch{Lazy<TValue> current;if(map.TryGetValue(key,out current)&&ReferenceEquals(current,entry))map.TryRemove(key,out current);throw;}
  }
  // Apart from Get: the compiler creates the object that carries the key into the lambda at the start of a method, and Get runs several times per ground column.
  private Lazy<TValue> Order(TKey key)
  {
   var fresh=new Lazy<TValue>(()=>build(key),LazyThreadSafetyMode.ExecutionAndPublication);var entry=map.GetOrAdd(key,fresh);
   if(ReferenceEquals(entry,fresh)){Interlocked.Increment(ref misses);lock(order){order.Enqueue(key);while(order.Count>capacity){Lazy<TValue> old;map.TryRemove(order.Dequeue(),out old);}}}return entry;
  }
  /// <summary>Counted lookup for diagnostics; Get stays free of shared writes on a hit.</summary>
  public TValue Counted(TKey key){if(Ready(key))Interlocked.Increment(ref hits);return Get(key);}
  public bool Ready(TKey key){Lazy<TValue> entry;return map.TryGetValue(key,out entry)&&entry.IsValueCreated;}
 }
 internal struct EdgeKey:IEquatable<EdgeKey>
 {
  public readonly long X,Z;public readonly bool North;public EdgeKey(long x,long z,bool north){X=x;Z=z;North=north;}
  public bool Equals(EdgeKey b){return X==b.X&&Z==b.Z&&North==b.North;}public override bool Equals(object b){return b is EdgeKey&&Equals((EdgeKey)b);}public override int GetHashCode(){unchecked{return (X.GetHashCode()*397^Z.GetHashCode())*2+(North?1:0);}}
 }
}
