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
   Lazy<TValue> entry;if(map.TryGetValue(key,out entry)){if(entry.IsValueCreated)return entry.Value;}
   else
   {
    var fresh=new Lazy<TValue>(()=>build(key),LazyThreadSafetyMode.ExecutionAndPublication);entry=map.GetOrAdd(key,fresh);
    if(ReferenceEquals(entry,fresh)){Interlocked.Increment(ref misses);lock(order){order.Enqueue(key);while(order.Count>capacity){Lazy<TValue> old;map.TryRemove(order.Dequeue(),out old);}}}
   }
   // A failed build must not poison the key for the rest of the session.
   try{return entry.Value;}catch{Lazy<TValue> current;if(map.TryGetValue(key,out current)&&ReferenceEquals(current,entry))map.TryRemove(key,out current);throw;}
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
