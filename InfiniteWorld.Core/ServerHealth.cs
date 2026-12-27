using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
namespace InfiniteWorld.Core
{
 public enum HealthState { Healthy,Degraded,RecoveryPending,Critical }
 public sealed class HealthReport
 {
  public HealthState State;public string Reason;public bool WritesAllowed,RestartRequired,Ready;public long HeartbeatAgeMs;
  public long Recoverable,Isolated,CriticalFaults,PersistenceErrors,CacheErrors,JobsFinished,JobsFailed;public int RetryPending,Quarantined,GivenUp,PersistenceFailuresInRow;
  public double AverageJobMs,MaximumJobMs;public KeyValuePair<string,long>[] Gauges;
  public string Line(){var c=CultureInfo.InvariantCulture;var b=new StringBuilder("IWE_HEALTH state=").Append(State).Append(" reason=").Append(FaultLog.Value(Reason)).Append(" ready=").Append(Ready).Append(" writesAllowed=").Append(WritesAllowed).Append(" restartRequired=").Append(RestartRequired).Append(" heartbeatAgeMs=").Append(HeartbeatAgeMs.ToString(c)).Append(" recoverable=").Append(Recoverable.ToString(c)).Append(" isolated=").Append(Isolated.ToString(c)).Append(" critical=").Append(CriticalFaults.ToString(c)).Append(" persistenceErrors=").Append(PersistenceErrors.ToString(c)).Append(" cacheErrors=").Append(CacheErrors.ToString(c)).Append(" jobsFinished=").Append(JobsFinished.ToString(c)).Append(" jobsFailed=").Append(JobsFailed.ToString(c)).Append(" retryPending=").Append(RetryPending.ToString(c)).Append(" quarantined=").Append(Quarantined.ToString(c)).Append(" givenUp=").Append(GivenUp.ToString(c)).Append(" jobAverageMs=").Append(AverageJobMs.ToString("F1",c)).Append(" jobMaximumMs=").Append(MaximumJobMs.ToString("F1",c));foreach(var g in Gauges)b.Append(' ').Append(g.Key).Append('=').Append(g.Value.ToString(c));return b.ToString();}
 }
 /// <summary>Faults and vital signs of one server process. A running process is not called healthy by itself: that needs a ready world,
 /// a recent server update and no open failures.</summary>
 public sealed class ServerHealth
 {
  public const int HeartbeatLimitMs=10000,RecentFaultMs=60000,PersistenceLimit=3;
  private static readonly Stopwatch process=Stopwatch.StartNew();
  private static ServerHealth current=new ServerHealth((line,error)=>{},()=>process.ElapsedMilliseconds);
  /// <summary>Replaced once by the server mod; until then faults are counted but have no log target.</summary>
  public static ServerHealth Current{get{return Volatile.Read(ref current);}}
  public static void Install(ServerHealth health){if(health==null)throw new ArgumentNullException("health");Volatile.Write(ref current,health);}
  public static long ProcessClock(){return process.ElapsedMilliseconds;}
  private readonly object gate=new object();private readonly Func<long> clock;
  private readonly Dictionary<string,Func<long>> gauges=new Dictionary<string,Func<long>>();private readonly Dictionary<string,Func<WorkState,int>> ledgers=new Dictionary<string,Func<WorkState,int>>();private readonly List<Action> recoveries=new List<Action>();
  private string critical,restart;private bool ready,running;private long beat,lastFault=long.MinValue,recoverable,isolated,criticalCount,persistenceErrors,cacheErrors,finished,failed;private int persistenceRow,readRow;private double totalMs,maximumMs;private long epoch;
  public readonly FaultLog Log;
  /// <summary>Raised once per world for the first consistency error.</summary>
  public event Action<string> BecameCritical;
  public ServerHealth(Action<string,Exception> sink,Func<long> clock){this.clock=clock??throw new ArgumentNullException("clock");Log=new FaultLog(sink,clock);}
  public long Epoch{get{lock(gate)return epoch;}}
  public void BeginWorld(string world,string profile,string session)
  {
   lock(gate){epoch++;critical=restart=null;ready=false;running=true;beat=clock();lastFault=long.MinValue;recoverable=isolated=criticalCount=persistenceErrors=cacheErrors=finished=failed=0;persistenceRow=readRow=0;totalMs=maximumMs=0;}
   Log.World=world??"none";Log.Profile=profile??"none";Log.Session=session??"none";
  }
  /// <summary>world: the epoch this belongs to. A start that finishes after its world has ended changes nothing.</summary>
  public void WorldReady(long world=0){lock(gate){if(!Belongs(world))return;ready=true;beat=clock();}}
  private bool Belongs(long world){return world==0||running&&world==epoch;}
  public void EndWorld(){lock(gate){ready=running=false;gauges.Clear();ledgers.Clear();recoveries.Clear();}Log.Flush();}
  public void Heartbeat(){lock(gate)beat=clock();}
  public long HeartbeatAge{get{lock(gate)return running?clock()-beat:0;}}
  public bool IsReady{get{lock(gate)return ready;}}
  public void Gauge(string name,Func<long> read,long world=0){lock(gate)if(Belongs(world))gauges[name]=read;}
  /// <summary>Includes a ledger in the state and in explicit recovery.</summary>
  public void Track<TKey>(string name,WorkLedger<TKey> ledger,long world=0){lock(gate){if(!Belongs(world))return;ledgers[name]=ledger.Tally;recoveries.Add(()=>ledger.Recover());}}
  /// <summary>Operator action. A consistency error is not cleared by it.</summary>
  public void RecoverQuarantined(){Action[] all;lock(gate)all=recoveries.ToArray();foreach(var a in all)a();}
  /// <summary>IWE's own durable writes. False after a consistency error, until the world is started again.</summary>
  public bool WritesAllowed{get{lock(gate)return critical==null;}}
  public string CriticalReason{get{lock(gate)return critical;}}
  public void RequireWrites(string operation){string reason=CriticalReason;if(reason!=null)throw new PersistenceFault(operation+" refused after "+reason,true,null);}
  public void Report(FaultScope scope,FaultContext context,Exception error)
  {
   bool first=false;string reason=null;Action<string> handler=null;
   lock(gate)
   {
    lastFault=clock();if(scope==FaultScope.Recoverable)recoverable++;else if(scope==FaultScope.Isolated)isolated++;
    else{criticalCount++;if(critical==null){var root=FaultPolicy.Root(error);critical=reason=context.Component+(root==null?"":":"+root.GetType().Name);first=true;handler=BecameCritical;}}
   }
   Log.Write(scope,context,error);
   if(first&&handler!=null)foreach(Action<string> h in handler.GetInvocationList())try{h(reason);}catch(Exception e)when(FaultPolicy.Handleable(e)){Log.Write(FaultScope.Isolated,new FaultContext("critical-handler"),e);}
  }
  /// <summary>The classification of the error itself.</summary>
  public FaultScope Report(FaultContext context,Exception error){var scope=FaultPolicy.Classify(error);Report(scope,context,error);return scope;}
  /// <summary>Data is consistent, but the process cannot recover alone, for example a stopped native thread.</summary>
  public void RequireRestart(string reason,FaultContext context,Exception error){lock(gate){if(restart!=null)return;restart=reason;}Report(FaultScope.Recoverable,context,error);}
  public void JobDone(double milliseconds,bool success){lock(gate){if(success)finished++;else failed++;totalMs+=milliseconds;if(milliseconds>maximumMs)maximumMs=milliseconds;}}
  // Reads and writes are counted apart: a readable database says nothing about a full disk, and the other way round.
  public void PersistenceFailed(bool reading=false){lock(gate){persistenceErrors++;if(reading)readRow++;else persistenceRow++;}}
  public void PersistenceSucceeded(bool reading=false){lock(gate)if(reading)readRow=0;else persistenceRow=0;}
  public void CacheFailed(){lock(gate)cacheErrors++;}
  public HealthReport Inspect()
  {
   KeyValuePair<string,Func<long>>[] read;Func<WorkState,int>[] tallies;lock(gate){read=gauges.OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();tallies=ledgers.Values.ToArray();}
   // Gauges take other locks: never read them while holding ours.
   var values=new List<KeyValuePair<string,long>>();foreach(var g in read){long v;try{v=g.Value();}catch(Exception e)when(FaultPolicy.Handleable(e)){v=-1;}values.Add(new KeyValuePair<string,long>(g.Key,v));}
   int retry=0,quarantined=0,given=0;foreach(var t in tallies){retry+=t(WorkState.RetryPending);quarantined+=t(WorkState.Quarantined);given+=t(WorkState.Failed);}
   lock(gate)
   {
    long now=clock(),age=running?now-beat:0;int inRow=Math.Max(persistenceRow,readRow);var r=new HealthReport{Ready=ready,WritesAllowed=critical==null,RestartRequired=critical!=null||restart!=null,HeartbeatAgeMs=age,Recoverable=recoverable,Isolated=isolated,CriticalFaults=criticalCount,PersistenceErrors=persistenceErrors,CacheErrors=cacheErrors,JobsFinished=finished,JobsFailed=failed,RetryPending=retry,Quarantined=quarantined,GivenUp=given,PersistenceFailuresInRow=inRow,AverageJobMs=finished+failed==0?0:totalMs/(finished+failed),MaximumJobMs=maximumMs,Gauges=values.ToArray()};
    if(critical!=null){r.State=HealthState.Critical;r.Reason=critical;}
    else if(restart!=null){r.State=HealthState.Critical;r.Reason=restart;}
    else if(running&&ready&&age>HeartbeatLimitMs){r.State=HealthState.Critical;r.Reason="server-update-stalled";}
    else if(inRow>=PersistenceLimit){r.State=HealthState.Critical;r.Reason="persistence-failing";}
    else if(retry>0||inRow>0){r.State=HealthState.RecoveryPending;r.Reason=inRow>0?"persistence-retry":"work-retry";}
    else if(quarantined>0||given>0){r.State=HealthState.Degraded;r.Reason="quarantined-work";}
    else if(!running){r.State=HealthState.Degraded;r.Reason="no-world";}
    else if(!ready){r.State=HealthState.Degraded;r.Reason="world-not-ready";}
    else if(lastFault!=long.MinValue&&now-lastFault<RecentFaultMs){r.State=HealthState.Degraded;r.Reason="recent-fault";}
    else{r.State=HealthState.Healthy;r.Reason="none";}
    return r;
   }
  }
 }
 /// <summary>Recognises a native queue nobody works on any more: it has entries, but nothing was finished for the whole limit.</summary>
 public sealed class StallWatch
 {
  private readonly long limit;private long since=long.MinValue,seen=-1;public StallWatch(long limitMs){if(limitMs<1)throw new ArgumentOutOfRangeException("limitMs");limit=limitMs;}
  public bool Stalled(long now,int queued,long completed){if(queued==0||completed!=seen||since==long.MinValue){seen=completed;since=now;return false;}return now-since>=limit;}
 }
}
