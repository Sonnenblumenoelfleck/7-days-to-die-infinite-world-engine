using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Server;
using InfiniteWorld.Persistence;
using Mono.Data.Sqlite;
class Program
{
 static int checks;
 static void Assert(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
 sealed class Log:IWorldLog{public void Error(string message,Exception error){}}
 sealed class Blocking:IWorldGenerator
 {
  public readonly TaskCompletionSource<bool> Gate=new TaskCompletionSource<bool>();public readonly List<long> Order=new List<long>();public int Calls;public string Version{get{return "queue-test-v1";}}
  public async Task<WorldRegion> GenerateAsync(RegionCoordinate r,long seed){lock(Order){Order.Add(r.X);Calls++;}if(r.X==0)await Gate.Task;return new WorldRegion(r,seed,Version,new byte[]{(byte)r.X});}
 }
 sealed class FailOnce:IWorldGenerator
 {public int Calls;public string Version{get{return "retry-test-v1";}}public Task<WorldRegion> GenerateAsync(RegionCoordinate r,long seed){if(Interlocked.Increment(ref Calls)==1)throw new InvalidOperationException("injected generation failure");return Task.FromResult(new WorldRegion(r,seed,Version,new byte[]{1}));}}
 static void Wait(Func<bool> test){var until=DateTime.UtcNow.AddSeconds(5);while(!test()){if(DateTime.UtcNow>until)throw new Exception("test timeout");Thread.Sleep(5);}}
 static void Main()
 {
  string dir=Path.Combine(Path.GetTempPath(),"iwe-generation-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
  try
  {
   var config=new WorldConfiguration("generation-plan-tests",414141,regionSize:32,maxResidentRegions:8);var g=new TerrainPlanGenerator(config);
   var a=g.GenerateAsync(new RegionCoordinate(-1,0),config.Seed).Result;var b=g.GenerateAsync(new RegionCoordinate(0,0),config.Seed).Result;var pa=a.GetPayload();var pb=b.GetPayload();int edge=33,count=edge*edge;
   for(int plane=0;plane<3;plane++)for(int z=0;z<edge;z++)Assert(pa[8+plane*count+z*edge+32]==pb[8+plane*count+z*edge],"shared ghost edge");
   Assert(pa.SequenceEqual(g.GenerateAsync(new RegionCoordinate(-1,0),config.Seed).Result.GetPayload()),"generation order independent");
   Assert(!pa.SequenceEqual(g.GenerateAsync(new RegionCoordinate(-1,0),config.Seed+1).Result.GetPayload()),"seed affects plan");
   var height=new HeightTerrainGenerator();foreach(long x in new[]{long.MinValue,long.MaxValue,-3072L,-513L,-1L,0L,512L,3072L,9007199254741999L})Assert(height.Height(x,x,42)==height.Height(x,x,42),"Int64 sample reproducibility");
   var features=new GlobalFeaturePlanner();for(long z=-2048;z<=2048;z+=16)Assert(features.Features(0,z,0)==1,"reserved corridor connected");
   Assert(RegionGenerationScheduler.PriorityFor(new RegionCoordinate(long.MaxValue,long.MaxValue),new RegionCoordinate(long.MinValue,long.MinValue),1,1)==int.MaxValue,"priority distance no overflow");
   Assert(RegionGenerationScheduler.PriorityFor(new RegionCoordinate(1,0),new RegionCoordinate(0,0),1,0)<RegionGenerationScheduler.PriorityFor(new RegionCoordinate(-1,0),new RegionCoordinate(0,0),1,0),"movement bias");
   string db=Path.Combine(dir,"plans.sqlite");
   using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+db),config,g.Version))
   {
    store.SaveAsync(a).Wait();Assert(store.LoadAsync(a.Coordinate).Result.GetPayload().SequenceEqual(pa),"SQLite plan roundtrip");
   }
   using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+db),config,g.Version))Assert(store.LoadAsync(a.Coordinate).Result.GetPayload().SequenceEqual(pa),"SQLite reopen plan");
   var blocking=new Blocking();string queueDb=Path.Combine(dir,"queue.sqlite");
   using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+queueDb),config,blocking.Version))
   {
    var manager=new WorldManager(config,blocking,store,new WorldEvents(new Log()),new Log());var scheduler=new RegionGenerationScheduler(manager,parallel:1,capacity:4,maxWaiters:8);
    var first=scheduler.AcquireAsync(new RegionCoordinate(0,0),0);Wait(()=>blocking.Calls==1);
    var duplicate=scheduler.AcquireAsync(new RegionCoordinate(0,0),-2);var far=scheduler.AcquireAsync(new RegionCoordinate(3,0),30);var near=scheduler.AcquireAsync(new RegionCoordinate(1,0),1);var middle=scheduler.AcquireAsync(new RegionCoordinate(2,0),10);
    bool capped=false;try{scheduler.AcquireAsync(new RegionCoordinate(4,0),0);}catch(InvalidOperationException){capped=true;}Assert(capped,"bounded distinct queue");Assert(scheduler.Pending==3&&scheduler.Running==1,"pending/running measured");
    var requests=new List<Task<WorldManager.RegionLease>>{first,duplicate,far,near,middle};for(int i=0;i<3;i++)requests.Add(scheduler.AcquireAsync(new RegionCoordinate(0,0),0));bool waitersCapped=false;try{scheduler.AcquireAsync(new RegionCoordinate(0,0),0);}catch(InvalidOperationException){waitersCapped=true;}Assert(waitersCapped,"bounded duplicate waiters");
    blocking.Gate.SetResult(true);var leases=Task.WhenAll(requests).Result;scheduler.DrainAsync().Wait();
    Assert(blocking.Order.SequenceEqual(new long[]{0,1,2,3}),"distance priority order");Assert(blocking.Calls==4,"duplicate jobs share generator");
    Assert(!object.ReferenceEquals(leases[0],leases[1]),"distinct lease ownership");Assert(manager.GetStatus(new RegionCoordinate(0,0)).Active,"region active");
    foreach(var lease in leases)scheduler.ReleaseAsync(lease).Wait();Assert(manager.ResidentCount==0,"all leases released and unloaded");
    bool stopped=false;try{scheduler.AcquireAsync(new RegionCoordinate(0,0),0);}catch(InvalidOperationException){stopped=true;}Assert(stopped,"drain rejects new work");
   }
   var failing=new FailOnce();
   using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+Path.Combine(dir,"retry.sqlite")),config,failing.Version))
   {
    var manager=new WorldManager(config,failing,store,new WorldEvents(new Log()),new Log());var scheduler=new RegionGenerationScheduler(manager,parallel:1,capacity:2,maxWaiters:2);bool failed=false;
    try{scheduler.AcquireAsync(new RegionCoordinate(0,0),0).GetAwaiter().GetResult();}catch(InvalidOperationException){failed=true;}Assert(failed,"generation failure reaches requester");
    var lease=scheduler.AcquireAsync(new RegionCoordinate(0,0),0).Result;Assert(failing.Calls==2,"failed generation can retry");scheduler.ReleaseAsync(lease).Wait();scheduler.DrainAsync().Wait();Assert(manager.ResidentCount==0&&scheduler.Pending==0&&scheduler.Running==0,"failure/drain leave no leaked job or lease");
   }
   Console.WriteLine("PASS generation planning/scheduler/SQLite: "+checks+" assertions; no rendering/collision claimed.");
  }finally{Directory.Delete(dir,true);}
 }
}
