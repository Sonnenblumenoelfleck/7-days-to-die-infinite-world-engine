using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Server;
namespace InfiniteWorld.Generation
{
 public interface IWorldGenerationService {Task<WorldManager.RegionLease> AcquireAsync(RegionCoordinate region,int priority);Task<bool> ReleaseAsync(WorldManager.RegionLease lease);}
 public interface IRegionGenerationScheduler {int Pending{get;}int Running{get;}}
 /// <summary>Bounded priority admission around the existing WorldManager. Each requester owns a distinct lease.</summary>
 public sealed class RegionGenerationScheduler : IWorldGenerationService,IRegionGenerationScheduler
 {
  private sealed class Job{public RegionCoordinate Region;public int Priority;public long Sequence;public Stopwatch Wait=Stopwatch.StartNew();public bool Running;public List<TaskCompletionSource<WorldManager.RegionLease>> Waiters=new List<TaskCompletionSource<WorldManager.RegionLease>>();}
  private readonly object gate=new object();private readonly WorldManager manager;private readonly int parallel,capacity,maxWaiters;private readonly Action<string> metric;
  private readonly Dictionary<RegionCoordinate,Job> jobs=new Dictionary<RegionCoordinate,Job>();private readonly TaskCompletionSource<bool> drained=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);private bool stopping;private int running,waiters;private long sequence;
  public RegionGenerationScheduler(WorldManager manager,int parallel=2,int capacity=16,int maxWaiters=64,Action<string> metric=null){this.manager=manager??throw new ArgumentNullException("manager");if(parallel<1||capacity<parallel||maxWaiters<capacity)throw new ArgumentException("Invalid scheduler limits.");this.parallel=parallel;this.capacity=capacity;this.maxWaiters=maxWaiters;this.metric=metric;}
  public int Pending{get{lock(gate){int n=0;foreach(var j in jobs.Values)if(!j.Running)n++;return n;}}}public int Running{get{lock(gate){int n=0;foreach(var j in jobs.Values)if(j.Running)n++;return n;}}}
  public Task<WorldManager.RegionLease> AcquireAsync(RegionCoordinate region,int priority)
  {
   lock(gate)
   {
    if(stopping)throw new InvalidOperationException("Generation scheduler is stopping.");
    if(waiters>=maxWaiters)throw new InvalidOperationException("Generation waiter budget reached.");Job job;
    if(!jobs.TryGetValue(region,out job)){if(jobs.Count>=capacity)throw new InvalidOperationException("Generation queue capacity reached.");job=new Job{Region=region,Priority=priority,Sequence=sequence++};jobs.Add(region,job);}else job.Priority=Math.Min(job.Priority,priority);
    var promise=new TaskCompletionSource<WorldManager.RegionLease>(TaskCreationOptions.RunContinuationsAsynchronously);job.Waiters.Add(promise);waiters++;
    if(running<parallel){running++;Task.Run((Func<Task>)Worker);}return promise.Task;
   }
  }
  private async Task Worker()
  {
   while(true)
   {
    Job job=null;lock(gate){foreach(var candidate in jobs.Values)if(!candidate.Running&&(job==null||candidate.Priority<job.Priority||candidate.Priority==job.Priority&&candidate.Sequence<job.Sequence))job=candidate;if(job==null){running--;if(stopping&&running==0)drained.TrySetResult(true);return;}job.Running=true;job.Wait.Stop();}
    WorldManager.RegionLease primary=null;Exception failure=null;
    try{primary=await manager.AcquireAsync(job.Region).ConfigureAwait(false);}catch(Exception ex){failure=ex;}
    // Freeze waiter membership while creating independent ready leases; acquisition on an already ready region completes synchronously.
    List<TaskCompletionSource<WorldManager.RegionLease>> promises;var leases=new List<WorldManager.RegionLease>();
    lock(gate)
    {
     promises=new List<TaskCompletionSource<WorldManager.RegionLease>>(job.Waiters);
     if(failure==null)try{foreach(var p in promises)leases.Add(manager.AcquireAsync(job.Region).GetAwaiter().GetResult());}catch(Exception ex){failure=ex;}
     if(primary!=null)primary.Dispose();jobs.Remove(job.Region);waiters-=promises.Count;
    }
    if(failure!=null){foreach(var lease in leases)lease.Dispose();foreach(var p in promises)p.TrySetException(failure);}else for(int i=0;i<promises.Count;i++)promises[i].TrySetResult(leases[i]);
    if(metric!=null)try{metric("GENERATION_QUEUE generationQueueMs="+job.Wait.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" source=logical-plan-admission");}catch{}
   }
  }
  public Task DrainAsync(){lock(gate){stopping=true;if(running==0)drained.TrySetResult(true);return drained.Task;}}
  public async Task<bool> ReleaseAsync(WorldManager.RegionLease lease){var region=lease.Region.Coordinate;lease.Dispose();return await manager.TryUnloadAsync(region).ConfigureAwait(false);}
  public static int PriorityFor(RegionCoordinate region,RegionCoordinate player,int headingX,int headingZ)
  {if(Math.Abs((long)headingX)>1||Math.Abs((long)headingZ)>1)throw new ArgumentException("Heading must be -1..1.");decimal x=(decimal)region.X-player.X,z=(decimal)region.Z-player.Z;decimal value=(Math.Abs(x)+Math.Abs(z))*4-Math.Sign(x)*headingX-Math.Sign(z)*headingZ;return (int)Math.Max(0,Math.Min(int.MaxValue,value));}
 }
}
