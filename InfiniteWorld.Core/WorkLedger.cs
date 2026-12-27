using System;
using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>Counts faults per sender within a time window. The table is bounded; the limit says when a sender should lose its connection.</summary>
 public sealed class StrikeCounter<TKey>
 {
  private sealed class Row{public long Start;public int Count;}
  private readonly Dictionary<TKey,Row> rows=new Dictionary<TKey,Row>();private readonly object gate=new object();private readonly int limit,capacity;private readonly long window;
  public StrikeCounter(int limit,long windowMs,int capacity=64){if(limit<1||windowMs<1||capacity<1)throw new ArgumentException("Invalid strike limits.");this.limit=limit;window=windowMs;this.capacity=capacity;}
  public bool Strike(TKey key,long now)
  {
   lock(gate){Row r;if(!rows.TryGetValue(key,out r)){if(rows.Count>=capacity){TKey old=default(TKey);long start=long.MaxValue;foreach(var p in rows)if(p.Value.Start<start){start=p.Value.Start;old=p.Key;}rows.Remove(old);}rows.Add(key,r=new Row{Start=now});}
    if(now-r.Start>window){r.Start=now;r.Count=0;}if(++r.Count<limit)return false;rows.Remove(key);return true;}
  }
  public void Forget(TKey key){lock(gate)rows.Remove(key);}public void Clear(){lock(gate)rows.Clear();}public int Count{get{lock(gate)return rows.Count;}}
 }
 public enum WorkState { None,Queued,Generating,Ready,Active,RetryPending,Quarantined,Failed }
 public sealed class RetryPolicy
 {
  public readonly int Attempts,Rounds;public readonly long FirstDelay,MaximumDelay,Quarantine;
  /// <summary>attempts per round, then a quarantine; after the last round only an explicit Recover allows more.</summary>
  public RetryPolicy(int attempts=4,long firstDelayMs=1000,long maximumDelayMs=30000,long quarantineMs=120000,int rounds=3)
  {if(attempts<1||rounds<1||firstDelayMs<0||maximumDelayMs<firstDelayMs||quarantineMs<0)throw new ArgumentException("Invalid retry policy.");Attempts=attempts;Rounds=rounds;FirstDelay=firstDelayMs;MaximumDelay=maximumDelayMs;Quarantine=quarantineMs;}
  /// <summary>Exponential from the first failure on.</summary>
  public long Delay(int failures){long d=FirstDelay;for(int i=1;i<failures&&d<MaximumDelay;i++)d*=2;return Math.Min(d,MaximumDelay);}
 }
 /// <summary>Life cycle of bounded, keyed work such as chunks and regions. It never touches the data it describes:
 /// a failed or quarantined item is only not requested again, its saved state stays as it is.</summary>
 public sealed class WorkLedger<TKey>
 {
  private sealed class Entry{public WorkState State;public int Failures,Round;public long Until,Since;public string Error;}
  public struct Row{public TKey Key;public WorkState State;public int Failures;public long Until;public string Error;}
  private readonly object gate=new object();private readonly Dictionary<TKey,Entry> entries;private readonly RetryPolicy policy;private readonly int capacity;private readonly long requeue;
  private long rejected,evicted,failures,recovered;
  public WorkLedger(RetryPolicy policy,int capacity=4096,long requeueMs=5000){this.policy=policy??throw new ArgumentNullException("policy");if(capacity<1)throw new ArgumentOutOfRangeException("capacity");this.capacity=capacity;requeue=requeueMs;entries=new Dictionary<TKey,Entry>();}
  /// <summary>Transitions that were refused because the current state does not allow them.</summary>
  public long RejectedTransitions{get{lock(gate)return rejected;}}
  public long Evicted{get{lock(gate)return evicted;}}public long Failures{get{lock(gate)return failures;}}public long Recovered{get{lock(gate)return recovered;}}
  public int Count{get{lock(gate)return entries.Count;}}
  public WorkState State(TKey key){lock(gate){Entry e;return entries.TryGetValue(key,out e)?e.State:WorkState.None;}}
  public int Tally(WorkState state){lock(gate){int n=0;foreach(var e in entries.Values)if(e.State==state)n++;return n;}}
  /// <summary>True when the item may be started now. A queued item may be requested again after the requeue time, a failed one after its delay.</summary>
  public bool TryQueue(TKey key,long now)
  {
   lock(gate)
   {
    Entry e;if(!entries.TryGetValue(key,out e)){if(!Room())return false;entries.Add(key,new Entry{State=WorkState.Queued,Since=now});return true;}
    switch(e.State)
    {
     case WorkState.Queued:case WorkState.Generating:case WorkState.Ready:if(now-e.Since<requeue)return false;break;
     case WorkState.RetryPending:if(now<e.Until)return false;break;
     case WorkState.Quarantined:if(now<e.Until)return false;e.Failures=0;break;
     case WorkState.Failed:return false;
     case WorkState.Active:return false;
    }
    e.State=WorkState.Queued;e.Since=now;return true;
   }
  }
  /// <summary>Work has begun. Native generation also starts without a request of ours.</summary>
  public bool Begin(TKey key,long now){lock(gate){Entry e;if(!entries.TryGetValue(key,out e)){if(!Room())return false;entries.Add(key,e=new Entry());}else if(e.State==WorkState.Active){rejected++;return false;}e.State=WorkState.Generating;e.Since=now;return true;}}
  public bool Complete(TKey key){lock(gate){Entry e;if(!entries.TryGetValue(key,out e)||e.State!=WorkState.Generating){rejected++;return false;}if(e.Error!=null)recovered++;e.State=WorkState.Ready;e.Failures=e.Round=0;e.Error=null;return true;}}
  /// <summary>The item is observed usable, whoever produced it. This also ends earlier failures.</summary>
  public void Activate(TKey key){lock(gate){Entry e;if(!entries.TryGetValue(key,out e)){if(!Room())return;entries.Add(key,e=new Entry());}if(e.Error!=null)recovered++;e.State=WorkState.Active;e.Failures=e.Round=0;e.Error=null;}}
  /// <summary>Nobody needs the item. Healthy items are forgotten; failures are kept, so leaving and returning does not reset a limit.</summary>
  public void Release(TKey key){lock(gate){Entry e;if(!entries.TryGetValue(key,out e))return;if(e.Failures>0||e.Round>0){if(e.State==WorkState.Queued||e.State==WorkState.Generating){e.State=WorkState.RetryPending;}return;}entries.Remove(key);}}
  /// <summary>Records one failure and returns the resulting state: RetryPending, Quarantined or, when all rounds are used, Failed.</summary>
  public WorkState Fail(TKey key,long now,string error)
  {
   lock(gate)
   {
    failures++;Entry e;if(!entries.TryGetValue(key,out e)){Room(true);entries.Add(key,e=new Entry());}
    if(e.State==WorkState.Failed)return e.State;e.Error=error??"unknown";e.Failures++;e.Since=now;
    if(e.Failures<policy.Attempts){e.State=WorkState.RetryPending;e.Until=now+policy.Delay(e.Failures);}
    else if(++e.Round<policy.Rounds){e.State=WorkState.Quarantined;e.Until=now+policy.Quarantine*e.Round;}
    else{e.State=WorkState.Failed;e.Until=long.MaxValue;}
    return e.State;
   }
  }
  public int FailureCount(TKey key){lock(gate){Entry e;return entries.TryGetValue(key,out e)?e.Failures:0;}}
  /// <summary>Explicit operator action: quarantined and given up items may be tried again.</summary>
  /// <summary>The item itself is gone. If it comes back, it starts without a history.</summary>
  public void Forget(TKey key){lock(gate)entries.Remove(key);}
  public int Recover(){lock(gate){int n=0;foreach(var e in entries.Values)if(e.State==WorkState.Quarantined||e.State==WorkState.Failed){e.State=WorkState.RetryPending;e.Failures=e.Round=0;e.Until=0;n++;}return n;}}
  public Row[] Problems(int limit=64){lock(gate){var rows=new List<Row>();foreach(var p in entries)if(p.Value.State==WorkState.Quarantined||p.Value.State==WorkState.Failed||p.Value.State==WorkState.RetryPending){if(rows.Count>=limit)break;rows.Add(new Row{Key=p.Key,State=p.Value.State,Failures=p.Value.Failures,Until=p.Value.Until,Error=p.Value.Error});}return rows.ToArray();}}
  public void Clear(){lock(gate)entries.Clear();}
  // Healthy entries make room first, then the failures that are cheapest to forget: waiting ones, quarantined ones and last the given up ones.
  // A table full of failures must not keep new, healthy work from starting. Work in progress leaves only when a failure has to be recorded.
  private static int Rank(WorkState s){switch(s){case WorkState.Ready:case WorkState.Active:return 0;case WorkState.RetryPending:return 1;case WorkState.Quarantined:return 2;case WorkState.Failed:return 3;default:return 4;}}
  private bool Room(bool force=false)
  {
   if(entries.Count<capacity)return true;TKey victim=default(TKey);int best=force?5:4;long oldest=long.MaxValue;
   foreach(var p in entries){int rank=Rank(p.Value.State);if(rank<best||rank==best&&best<(force?5:4)&&p.Value.Since<oldest){best=rank;oldest=p.Value.Since;victim=p.Key;}}
   if(best==(force?5:4))return false;entries.Remove(victim);evicted++;return true;
  }
 }
}
