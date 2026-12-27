using System;
using System.Collections.Generic;
using System.Threading;
namespace InfiniteWorld.Core
{
 /// <summary>Decides which chunks IWE asks the native generator for, and keeps a failing chunk from stopping the others.
 /// It knows coordinates and outcomes only. Chunk data stays with the native engine and is never deleted or regenerated from here.</summary>
 public sealed class ChunkGenerationControl
 {
  public const int PreparationAttempts=3,NativeStallMs=180000;
  public readonly WorkLedger<ChunkCoordinate> Ledger;private readonly Func<long> clock;private readonly StallWatch stall=new StallWatch(NativeStallMs);private long completed;private volatile HashSet<ChunkCoordinate> previous=new HashSet<ChunkCoordinate>();
  public ChunkGenerationControl(Func<long> clock,RetryPolicy policy=null){this.clock=clock??throw new ArgumentNullException("clock");Ledger=new WorkLedger<ChunkCoordinate>(policy??new RetryPolicy(4,2000,30000,120000,3),8192,5000);}
  /// <summary>Requests per pulse. Eight are enough for a few players; many moving ones need more. The length of the native queue limits the work itself.</summary>
  public static int RequestBudget(int players){return Math.Max(8,Math.Min(64,players*2));}
  public bool MayRequest(ChunkCoordinate c){return Ledger.TryQueue(c,clock());}
  public void Began(ChunkCoordinate c){Ledger.Begin(c,clock());}
  public void Ended(ChunkCoordinate c){Interlocked.Increment(ref completed);Ledger.Complete(c);if(!previous.Contains(c))Ledger.Release(c);}
  public WorkState Failed(ChunkCoordinate c,Exception error){Interlocked.Increment(ref completed);var root=FaultPolicy.Root(error);return Ledger.Fail(c,clock(),root==null?"unknown":root.GetType().Name);}
  /// <summary>Usable now, or no longer: the native engine may have unloaded it again.</summary>
  public void Observe(ChunkCoordinate c,bool ready){if(ready){if(Ledger.State(c)!=WorkState.Active)Interlocked.Increment(ref completed);Ledger.Activate(c);}else if(Ledger.State(c)==WorkState.Active)Ledger.Release(c);}
  /// <summary>Called with everything that is wanted now; the set must not change afterwards. Requests for places left behind are dropped.
  /// The native engine still finishes what it has queued: such chunks are forgotten when they end.</summary>
  public void Keep(HashSet<ChunkCoordinate> wanted){foreach(var c in previous)if(!wanted.Contains(c))Ledger.Release(c);previous=wanted;}
  /// <summary>The native queue has entries, but no chunk was finished, not even with an error, for the whole limit.</summary>
  public bool NativeStalled(int queued){return stall.Stalled(clock(),queued,Interlocked.Read(ref completed));}
  public void Clear(){Ledger.Clear();previous=new HashSet<ChunkCoordinate>();}
  /// <summary>Repeats pure planning when storage was the reason. Runs before the first block is written, therefore a repetition has no side effects.
  /// Other errors are deterministic; repeating them at once is pointless.</summary>
  public static T Prepare<T>(Func<T> plan,Action<int> pause)
  {
   for(int attempt=1;;attempt++)try{return plan();}catch(Exception e)when(attempt<PreparationAttempts&&FaultPolicy.Handleable(e)&&FaultPolicy.Transient(e)){pause(attempt==1?50:250);}
  }
 }
}
