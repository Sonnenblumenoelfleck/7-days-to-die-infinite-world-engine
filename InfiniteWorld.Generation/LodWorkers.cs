using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Threads of the distant view. They run below the priority of the game: a picture that is due does not wait for a core that builds landscape.
 /// Threads start when work needs them and there are never more than the limit. Work of the pool of the runtime, which the game uses as well, is not touched.
 ///
 /// Jobs (tasks) are admitted by their owners (LodWorkBudget) and always get a thread. Helpers only speed up a job that runs already: they start while
 /// fewer threads work than the budget allows, and nobody ever waits for one that has not started (PlanWork.For).
 /// </summary>
 public sealed class LodWorkers:TaskScheduler
 {
  /// <summary>Steps below the normal priority on Linux. The thread still gets about a third of a contested core, so nothing that waits for a plan starves.</summary>
  public const int Nice=5;private const int Helpers=64;
  private static readonly Lazy<LodWorkers> shared=new Lazy<LodWorkers>(()=>new LodWorkers(Math.Max(4,Math.Min(32,Environment.ProcessorCount+2)),"IWE worker"));
  public static LodWorkers Shared{get{return shared.Value;}}
  private readonly object gate=new object();private readonly Queue<KeyValuePair<Task,long>> jobs=new Queue<KeyValuePair<Task,long>>();private readonly Queue<Action> helpers=new Queue<Action>();private readonly int most,rest;private readonly string name;
  private int threads,idle,busy,limit=1,peak;private long done,helped,dropped,waitTicks,longestWait;private bool lowered;
  /// <param name="rest">Milliseconds without work after which a thread ends.</param>
  public LodWorkers(int most,string name,int rest=20000){if(most<1)throw new ArgumentOutOfRangeException("most");this.most=most;this.name=name;this.rest=rest;}
  /// <summary>Threads that may work at the same time before helpers stay away. Set by the budget.</summary>
  public int Limit{get{lock(gate)return limit;}set{lock(gate){limit=Math.Max(1,value);if(helpers.Count>0)Wake();}}}
  public int Threads{get{lock(gate)return threads;}}public int Busy{get{lock(gate)return busy;}}public int Queued{get{lock(gate)return jobs.Count;}}
  public override int MaximumConcurrencyLevel{get{return most;}}
  /// <summary>IWE_LOD_THREADS=runtime: everything runs in the pool of the runtime at normal priority, as up to build 6c44a7d. For comparing, and if a system has trouble with threads of our own.</summary>
  public static volatile bool Runtime=Environment.GetEnvironmentVariable("IWE_LOD_THREADS")=="runtime";
  public Task<T> Run<T>(Func<T> body,CancellationToken token=default(CancellationToken)){if(Runtime)return Task.Run(body,token);return Task.Factory.StartNew(body,token,TaskCreationOptions.DenyChildAttach,this);}
  public Task Run(Action body,CancellationToken token=default(CancellationToken)){if(Runtime)return Task.Run(body,token);return Task.Factory.StartNew(body,token,TaskCreationOptions.DenyChildAttach,this);}
  /// <summary>Offers a part of a running job. It may start late or never.</summary>
  public void Help(Action part){if(Runtime){ThreadPool.QueueUserWorkItem(_=>part());return;}lock(gate){if(helpers.Count>=Helpers){dropped++;return;}helpers.Enqueue(part);Wake();}}
  protected override void QueueTask(Task task){lock(gate){jobs.Enqueue(new KeyValuePair<Task,long>(task,Stopwatch.GetTimestamp()));Wake();}}
  protected override bool TryExecuteTaskInline(Task task,bool queuedBefore){return false;}
  protected override IEnumerable<Task> GetScheduledTasks(){lock(gate)return jobs.Select(j=>j.Key).ToArray();}
  // Under the lock. A sleeping thread is woken; only if there is none a new one begins.
  private void Wake()
  {
   int due=jobs.Count+(busy<limit?helpers.Count:0);if(due==0)return;if(idle>0)Monitor.Pulse(gate);if(idle>=due||threads>=most)return;
   threads++;try{new Thread(Work){IsBackground=true,Name=name+" "+threads}.Start();}catch{threads--;if(threads==0)throw;}
  }
  private void Work()
  {
   Lower();while(true)
   {
    Task job=null;Action part=null;lock(gate)
    {
     while(jobs.Count==0&&(helpers.Count==0||busy>=limit)){idle++;bool woken=Monitor.Wait(gate,rest);idle--;if(!woken&&jobs.Count==0&&(helpers.Count==0||busy>=limit)){threads--;return;}}
     if(jobs.Count>0){var next=jobs.Dequeue();job=next.Key;long waited=Stopwatch.GetTimestamp()-next.Value;waitTicks+=waited;longestWait=Math.Max(longestWait,waited);}else part=helpers.Dequeue();
     busy++;peak=Math.Max(peak,busy);if(jobs.Count+helpers.Count>0)Wake();
    }
    // A task keeps its own failure. A helper belongs to a job, which takes the failure over.
    try{if(job!=null)TryExecuteTask(job);else part();}catch(Exception e)when(!(e is ThreadAbortException)){}
    finally{lock(gate){busy--;if(job!=null)done++;else helped++;if(helpers.Count>0)Wake();}}
   }
  }
  [DllImport("libc",EntryPoint="setpriority",SetLastError=true)]private static extern int SetPriority(int which,int who,int value);
  // Linux: 0 means this thread alone, and giving up priority needs no rights. macOS would change the whole program, so only the runtime is asked there.
  private void Lower()
  {
   bool ok=false;try{Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;ok=Environment.OSVersion.Platform==PlatformID.Win32NT;}catch(Exception e)when(Unavailable(e)){}
   if(Environment.OSVersion.Platform==PlatformID.Unix&&System.IO.Directory.Exists("/proc/self/task"))try{ok=SetPriority(0,0,Nice)==0;}catch(Exception e)when(Unavailable(e)){}
   lock(gate)lowered=ok;
  }
  private static bool Unavailable(Exception e){return e is DllNotFoundException||e is EntryPointNotFoundException||e is NotSupportedException||e is ThreadStateException;}
  /// <summary>Numbers for the log: threads, work done, how long jobs waited for a thread.</summary>
  public string Status{get{if(Runtime)return "workerThreads=runtime";lock(gate)return "workerThreads="+threads+" workerPeak="+peak+" belowGame="+lowered+" jobs="+done+" helpers="+helped+" helpersDropped="+dropped+" jobWaitMs="+(done==0?0:waitTicks*1000.0/Stopwatch.Frequency/done).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" longestJobWaitMs="+(longestWait*1000.0/Stopwatch.Frequency).ToString("F1",System.Globalization.CultureInfo.InvariantCulture);}}
 }
}
