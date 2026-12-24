using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Recoverable: the operation is repeated. Isolated: one chunk, region, client or cache entry is affected.
 /// Critical: consistency is in doubt; IWE stops writing and the server has to be restarted by an operator.</summary>
 public enum FaultScope { Recoverable,Isolated,Critical }
 /// <summary>A failed durable operation. Critical means that repeating it cannot be safe.</summary>
 public sealed class PersistenceFault:Exception
 {
  public readonly bool Critical;public readonly string Operation;
  public PersistenceFault(string operation,bool critical,Exception inner):base("IWE persistence failed: "+operation+(inner==null?"":" ("+inner.Message+")"),inner){Operation=operation;Critical=critical;}
 }
 /// <summary>No room at the moment. Ordinary pressure, repeated with the next sample.</summary>
 public sealed class RegionCapacityException:InvalidOperationException{public RegionCapacityException(string message):base(message){}}
 public static class FaultPolicy
 {
  /// <summary>The exception that describes the cause, without task and reflection wrappers.</summary>
  public static Exception Root(Exception error)
  {
   for(int i=0;i<16&&error!=null;i++){var many=error as AggregateException;if(many!=null&&many.InnerExceptions.Count>0){Exception pick=null;foreach(var e in many.InnerExceptions)if(pick==null||!Handleable(e))pick=e;error=pick;continue;}if(error is System.Reflection.TargetInvocationException&&error.InnerException!=null){error=error.InnerException;continue;}break;}
   return error;
  }
  /// <summary>False for faults after which managed state cannot be trusted. Boundaries use it as an exception filter, so these always pass through.</summary>
  public static bool Handleable(Exception error)
  {
   var many=error as AggregateException;if(many!=null){foreach(var e in many.InnerExceptions)if(!Handleable(e))return false;return true;}
   for(int i=0;i<16&&error!=null;i++,error=error.InnerException)
    if(error is OutOfMemoryException&&!(error is InsufficientMemoryException)||error is StackOverflowException||error is AccessViolationException||error is System.Threading.ThreadAbortException||error is InvalidProgramException||error is BadImageFormatException||error is System.Runtime.InteropServices.SEHException)return false;
   return true;
  }
  public static bool Cancelled(Exception error){return Root(error) is OperationCanceledException;}
  /// <summary>Repeating the same work can succeed: storage and timing. Everything else is deterministic for a pure generator.</summary>
  public static bool Transient(Exception error){error=Root(error);return error is IOException&&!(error is EndOfStreamException)||error is UnauthorizedAccessException||error is TimeoutException||error is RegionCapacityException;}
  /// <summary>Scope of an error raised while working on one item.</summary>
  public static FaultScope Classify(Exception error)
  {
   var persistence=Root(error) as PersistenceFault;if(persistence!=null)return persistence.Critical?FaultScope.Critical:FaultScope.Recoverable;
   error=Root(error);if(error is MissingMemberException||error is TypeLoadException)return FaultScope.Critical;// another game build than the verified one
   return Transient(error)?FaultScope.Recoverable:FaultScope.Isolated;
  }
 }
 /// <summary>Who an error belongs to. All fields are optional except the component.</summary>
 public sealed class FaultContext
 {
  public string Component,Subject,Job,Recovery;public int Attempt;
  public FaultContext(string component,string subject=null,string recovery=null,int attempt=0,string job=null){if(string.IsNullOrWhiteSpace(component))throw new ArgumentException("Component required.");Component=component;Subject=subject;Recovery=recovery;Attempt=attempt;Job=job;}
 }
 /// <summary>Structured errors, one key=value line plus stack trace. Repetitions of the same component and exception type are counted, not printed.</summary>
 public sealed class FaultLog
 {
  private sealed class Series{public long Next,Suppressed,Total;}
  public const int MaxSeries=256;
  private readonly object gate=new object();private readonly Dictionary<string,Series> series=new Dictionary<string,Series>();
  private readonly Action<string,Exception> sink;private readonly Func<long> clock;private readonly long window;private long sinkFailures;
  public string World="none",Profile="none",Session="none";
  public long SinkFailures{get{lock(gate)return sinkFailures;}}
  public FaultLog(Action<string,Exception> sink,Func<long> clock,int windowMs=30000){this.sink=sink??throw new ArgumentNullException("sink");this.clock=clock??throw new ArgumentNullException("clock");window=windowMs;}
  /// <summary>Returns true when the error was printed.</summary>
  public bool Write(FaultScope scope,FaultContext context,Exception error)
  {
   var root=FaultPolicy.Root(error);string type=root==null?"none":root.GetType().FullName;long suppressed,total;
   lock(gate)
   {
    long now=clock();string key=(int)scope+"|"+context.Component+"|"+type;Series s;
    // A bounded number of series; further kinds share one, so nothing disappears without a count.
    if(!series.TryGetValue(key,out s)){if(series.Count>=MaxSeries)key="overflow";if(!series.TryGetValue(key,out s))series.Add(key,s=new Series{Next=long.MinValue});}
    s.Total++;if(now<s.Next){s.Suppressed++;return false;}
    s.Next=now+window;suppressed=s.Suppressed;s.Suppressed=0;total=s.Total;
   }
   Emit("IWE_FAULT severity="+scope+" component="+Value(context.Component)+" world="+Value(World)+" profile="+Value(Profile)+" build="+BuildIdentity.Id+" session="+Value(Session)+" subject="+Value(context.Subject)+" job="+Value(context.Job)+" attempt="+context.Attempt.ToString(CultureInfo.InvariantCulture)+" type="+type+" recovery="+Value(context.Recovery)+" suppressed="+suppressed.ToString(CultureInfo.InvariantCulture)+" total="+total.ToString(CultureInfo.InvariantCulture)+" utc="+DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture),error);return true;
  }
  /// <summary>Prints what is still only counted, for example before shutdown.</summary>
  public void Flush()
  {
   var rows=new List<string>();lock(gate)foreach(var s in series)if(s.Value.Suppressed>0){rows.Add("IWE_FAULT_SUMMARY series="+Value(s.Key)+" suppressed="+s.Value.Suppressed.ToString(CultureInfo.InvariantCulture)+" total="+s.Value.Total.ToString(CultureInfo.InvariantCulture));s.Value.Suppressed=0;}
   foreach(var row in rows)Emit(row,null);
  }
  // A failing log target must not turn one error into two. The loss itself stays visible as a counter.
  private void Emit(string line,Exception error){try{sink(line,error);}catch(Exception e)when(FaultPolicy.Handleable(e)){lock(gate)sinkFailures++;}}
  /// <summary>Single token: no line breaks or spaces from exception or peer data can forge another field.</summary>
  public static string Value(string text)
  {
   if(string.IsNullOrEmpty(text))return "none";var b=new StringBuilder(Math.Min(text.Length,160));foreach(char c in text){if(b.Length==160)break;b.Append(c<=' '||c=='='||c=='"'||char.IsControl(c)?'_':c);}return b.ToString();
  }
 }
}
