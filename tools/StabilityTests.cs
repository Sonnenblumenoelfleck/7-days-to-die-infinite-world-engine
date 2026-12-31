using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Hosting;
using InfiniteWorld.Persistence;
using InfiniteWorld.Protocol;
using InfiniteWorld.Server;
using Mono.Data.Sqlite;
/// <summary>Fault injection against the real IWE classes that do not need the game. Native Harmony callbacks, the native
/// generator thread and rendering are not exercised here; NativeQueue below is only a source of requests and outcomes.</summary>
static class StabilityTests
{
 static int checks,failures;static string temp;
 static void Check(bool ok,string what){checks++;if(!ok&&failures++<40)Console.WriteLine("  FAIL "+what);}
 static T Throws<T>(Action work,string what)where T:Exception{try{work();}catch(Exception e){var root=e as T??FaultPolicy.Root(e)as T;Check(root!=null,what+" (was "+e.GetType().Name+": "+e.Message+")");return root;}Check(false,what+" (nothing thrown)");return null;}
 static string Dir(string name){string p=Path.Combine(temp,name);Directory.CreateDirectory(p);return p;}
 static int Leftovers(string dir){return Directory.GetFiles(dir,"*.tmp-*",SearchOption.AllDirectories).Length;}
 static byte[] Bytes(string file){return File.ReadAllBytes(file);}
 static void Corrupt(string file){var b=Bytes(file);b[b.Length/2]^=0x55;File.WriteAllBytes(file,b);}
 sealed class Clock{public long Now=1000;public long Read(){return Interlocked.Read(ref Now);}}
 sealed class Sink{public readonly List<string> Lines=new List<string>();public void Write(string line,Exception error){lock(Lines)Lines.Add(line);}public int Count(string text){lock(Lines)return Lines.Count(l=>l.Contains(text));}}
 sealed class Log:IWorldLog{public int Errors;public void Error(string message,Exception error){Interlocked.Increment(ref Errors);}}
 sealed class Store:IWorldPersistenceProvider
 {
  public readonly Dictionary<RegionCoordinate,WorldRegion> Rows=new Dictionary<RegionCoordinate,WorldRegion>();public Func<RegionCoordinate,bool> BadLoad=c=>false,BadSave=c=>false;public int Delay,Loads,Saves;
  public async Task<WorldRegion> LoadAsync(RegionCoordinate c){Interlocked.Increment(ref Loads);if(Delay>0)await Task.Delay(Delay);if(BadLoad(c))throw new IOException("injected load failure");lock(Rows){WorldRegion r;return Rows.TryGetValue(c,out r)?r:null;}}
  public async Task SaveAsync(WorldRegion r){Interlocked.Increment(ref Saves);if(Delay>0)await Task.Delay(Delay);if(BadSave(r.Coordinate))throw new IOException("injected save failure");lock(Rows)Rows[r.Coordinate]=r;}
 }
 sealed class Generator:IWorldGenerator
 {
  public Func<RegionCoordinate,Exception> Fault=c=>null;public int Calls;public string Version{get{return "stability-1";}}
  public Task<WorldRegion> GenerateAsync(RegionCoordinate c,long seed){Interlocked.Increment(ref Calls);var e=Fault(c);if(e!=null)throw e;return Task.FromResult(new WorldRegion(c,seed,Version,Encoding.UTF8.GetBytes(c.X+","+c.Z)));}
 }
 /// <summary>Requests in, outcomes out. Says nothing about how the game schedules.</summary>
 sealed class NativeQueue
 {
  public readonly HashSet<ChunkCoordinate> Queued=new HashSet<ChunkCoordinate>(),Loaded=new HashSet<ChunkCoordinate>();public Func<ChunkCoordinate,Exception> Fault=c=>null;public int Requests,Peak;
  public void Tick(IweInfiniteWorld world,ChunkGenerationControl control,int work,Action<ChunkCoordinate,Exception> report)
  {
   var wanted=new HashSet<ChunkCoordinate>(world.Desired());control.Keep(wanted);Loaded.RemoveWhere(c=>!wanted.Contains(c));
   foreach(var c in world.Desired()){int x,z;if(!world.NativeWindow.TryProject(c,out x,out z)){Check(false,"desired chunk outside the native window "+c.X+","+c.Z);continue;}Check(x==c.X&&z==c.Z,"native index without wrap");bool ready=Loaded.Contains(c);world.Observe(c,ready);control.Observe(c,ready);if(!ready&&control.MayRequest(c)){Queued.Add(c);Requests++;}}
   Peak=Math.Max(Peak,Queued.Count);
   foreach(var c in Queued.Take(work).ToArray()){Queued.Remove(c);control.Began(c);var e=Fault(c);if(e==null){control.Ended(c);if(wanted.Contains(c))Loaded.Add(c);}else{control.Failed(c,e);report(c,e);}}
  }
 }
 static WorldConfiguration Config(int capacity=16){return new WorldConfiguration("stability",42,maxResidentRegions:capacity);}
 static NativeWorldSnapshot Snap(long n,params ChunkCoordinate[] chunks){return new NativeWorldSnapshot(n,chunks,new NativePlayerSample[0]);}
 static bool Wait(Task t){return t.Wait(20000);}

 static void Faults()
 {
  Check(FaultPolicy.Classify(new IOException())==FaultScope.Recoverable&&FaultPolicy.Classify(new AggregateException(new TimeoutException()))==FaultScope.Recoverable,"storage and timing are recoverable");
  Check(FaultPolicy.Classify(new InvalidDataException())==FaultScope.Isolated&&FaultPolicy.Classify(new EndOfStreamException())==FaultScope.Isolated&&FaultPolicy.Classify(new NullReferenceException())==FaultScope.Isolated,"damaged data and logic errors stay with their item");
  Check(FaultPolicy.Classify(new PersistenceFault("x",true,null))==FaultScope.Critical&&FaultPolicy.Classify(new MissingMethodException())==FaultScope.Critical,"consistency and version errors are critical");
  Check(!FaultPolicy.Handleable(new OutOfMemoryException())&&!FaultPolicy.Handleable(new AggregateException(new IOException(),new AccessViolationException()))&&!FaultPolicy.Handleable(new Exception("x",new StackOverflowException())),"fatal runtime errors pass every boundary");
  var clock=new Clock();var sink=new Sink();var health=new ServerHealth(sink.Write,clock.Read);health.BeginWorld("w","p","s");
  Check(health.Inspect().State!=HealthState.Healthy,"a running process without a ready world is not healthy");health.WorldReady();Check(health.Inspect().State==HealthState.Healthy,"ready world is healthy");
  for(int i=0;i<1000;i++)health.Report(new FaultContext("chunk-generation","chunk:"+i+",0"),new InvalidOperationException("bad\nIWE_FAULT severity=Critical"));
  Check(sink.Count("IWE_FAULT ")==1,"1000 equal errors give one line, not "+sink.Count("IWE_FAULT "));clock.Now+=31000;health.Report(new FaultContext("chunk-generation","a b=c\nd"),new InvalidOperationException());
  Check(sink.Lines.Last().Contains("suppressed=999")&&sink.Lines.Last().Contains("total=1001")&&sink.Lines.Last().Contains("subject=a_b_c_d")&&sink.Lines.Last().IndexOf('\n')<0,"repetitions are counted and fields cannot be forged");
  foreach(string field in new[]{"severity=","component=","world=w","profile=p","build=","session=s","job=","attempt=","type=","recovery=","utc="})Check(sink.Lines[0].Contains(field),"error line has "+field);
  for(int i=0;i<2000;i++)health.Report(new FaultContext("part"+i),new IOException());Check(sink.Lines.Count<2*FaultLog.MaxSeries,"different errors are bounded too");
  clock.Now+=ServerHealth.HeartbeatLimitMs+1;var stalled=health.Inspect();Check(stalled.State==HealthState.Critical&&stalled.Reason=="server-update-stalled","a silent server update is critical");health.Heartbeat();clock.Now+=5000;health.Heartbeat();
  for(int i=0;i<3;i++)health.PersistenceFailed();Check(health.Inspect().Reason=="persistence-failing","repeated save errors are critical");health.PersistenceSucceeded();Check(health.Inspect().State!=HealthState.Critical,"a successful save ends that");
  int raised=0;health.BecameCritical+=r=>{raised++;throw new InvalidOperationException("handler");};health.Report(new FaultContext("store"),new PersistenceFault("save",true,null));health.Report(new FaultContext("store"),new PersistenceFault("save",true,null));
  Check(raised==1&&!health.WritesAllowed&&health.Inspect().State==HealthState.Critical,"consistency error stops writes once and survives a failing handler");Throws<PersistenceFault>(()=>health.RequireWrites("save"),"later writes are refused");health.RecoverQuarantined();Check(!health.WritesAllowed,"releasing a quarantine does not clear a consistency error");
  health.Gauge("broken",()=>{throw new InvalidOperationException();});Check(health.Inspect().Gauges.Single().Value==-1,"a failing gauge does not break the report");
  var broken=new FaultLog((l,e)=>{throw new IOException("disk");},clock.Read);broken.Write(FaultScope.Isolated,new FaultContext("x"),new IOException());Check(broken.SinkFailures==1,"a failing log target is counted");
  health.BeginWorld("w2","p","s2");Check(health.WritesAllowed&&health.Inspect().CriticalFaults==0,"a new world starts clean");
 }
 static void Ledger()
 {
  long now=0;var ledger=new WorkLedger<int>(new RetryPolicy(3,1000,4000,10000,2),8,5000);
  Check(ledger.TryQueue(1,now)&&!ledger.TryQueue(1,now),"no duplicate request");ledger.Begin(1,now);Check(ledger.Complete(1)&&!ledger.Complete(1)&&ledger.RejectedTransitions==1,"a job ends exactly once");
  var states=new List<WorkState>();int tries=0;for(now=0;now<200000;now+=100)if(ledger.TryQueue(2,now)){tries++;ledger.Begin(2,now);states.Add(ledger.Fail(2,now,"x"));}
  Check(tries==6&&string.Join(",",states)=="RetryPending,RetryPending,Quarantined,RetryPending,RetryPending,Failed","retries are limited: "+tries+" "+string.Join(",",states));
  ledger.Release(2);Check(ledger.State(2)==WorkState.Failed,"leaving the place does not reset the limit");Check(ledger.Recover()==1&&ledger.TryQueue(2,now),"explicit recovery allows it again");ledger.Begin(2,now);ledger.Complete(2);Check(ledger.State(2)==WorkState.Ready&&ledger.Recovered==1,"recovered");
  for(int i=0;i<1000;i++){ledger.TryQueue(i,now);ledger.Fail(i,now,"x");}Check(ledger.Count<=8,"bounded table "+ledger.Count);
  var policy=new RetryPolicy(9,1000,30000);Check(string.Join(",",Enumerable.Range(1,7).Select(policy.Delay))=="1000,2000,4000,8000,16000,30000,30000","exponential delay");
  var shared=new WorkLedger<int>(new RetryPolicy(),64,0);int granted=0;Parallel.For(0,2000,i=>{int key=i%50;if(shared.TryQueue(key,i)){shared.Begin(key,i);if(shared.Complete(key))Interlocked.Increment(ref granted);}if(i%7==0)shared.Fail(key,i,"x");shared.Problems();shared.Tally(WorkState.Ready);});Check(granted>0&&shared.Count<=50,"concurrent use");
  var stall=new StallWatch(1000);Check(!stall.Stalled(0,5,0)&&!stall.Stalled(900,5,0)&&!stall.Stalled(950,5,1)&&!stall.Stalled(1900,5,1)&&stall.Stalled(1950,5,1)&&!stall.Stalled(9999,0,1),"a slow worker is no stall, a dead one is");
  var strikes=new StrikeCounter<string>(8,60000,4);int cut=0;for(int i=0;i<8;i++)if(strikes.Strike("bad",i))cut++;Check(cut==1&&!strikes.Strike("good",9),"only the faulty sender reaches its limit");for(int i=0;i<100;i++)strikes.Strike("c"+i,i);Check(strikes.Count<=4,"sender table bounded");
 }
 static void Teleport()
 {
  var targets=new[]{new WorldPosition(10000,5000),new WorldPosition(50000,0),new WorldPosition(-50000,0),new WorldPosition(100000,100000),new WorldPosition(-100000,-100000)};
  foreach(var t in targets)
  {
   var c=IweInfiniteWorld.ChunkAt(t);var r=IweInfiniteWorld.RegionAt(c);Check(c.X*16<=t.X&&t.X<c.X*16+16&&c.Z*16<=t.Z&&t.Z<c.Z*16+16&&r.X*32<=c.X&&c.X<r.X*32+32&&r.Z*32<=c.Z&&c.Z<r.Z*32+32,"chunk and region of "+t.X+","+t.Z);
   Check(NativeCoordinateCodec.Unpack24(NativeCoordinateCodec.Pack24((int)c.X,(int)c.Z)).Equals(c)&&NativeCoordinateCodec.FitsOverwritePacket(c),"native key of "+t.X+","+t.Z);Check((long)(float)t.X==t.X&&(long)(float)t.Z==t.Z,"exact in single precision");
  }
  var clock=new Clock();var sink=new Sink();var health=new ServerHealth(sink.Write,clock.Read);health.BeginWorld("w","p","s");health.WorldReady();
  var world=new IweInfiniteWorld("w",1,"p");var control=new ChunkGenerationControl(clock.Read);var native=new NativeQueue();Action<ChunkCoordinate,Exception> report=(c,e)=>health.Report(new FaultContext("chunk-generation","chunk:"+c.X+","+c.Z),e);
  var token=world.ConnectActor("a",new WorldPosition(8,8),"w","p");world.ConnectActor("b",new WorldPosition(-3000,3000),"w","p");Action<int,int> run=(ticks,work)=>{for(int i=0;i<ticks;i++){native.Tick(world,control,work,report);clock.Now+=250;health.Heartbeat();}};int sequence=0;
  foreach(var t in targets)
  {
   run(3,5);// leave while the start area is still being generated
   world.SetActor("a",t);Check(!world.Allows("a",t,clock.Now),"no movement before the target is ready");run(40,20);Check(world.NeighborhoodReady(IweInfiniteWorld.ChunkAt(t)),"target becomes ready "+t.X+","+t.Z);
   Check(world.Confirm("a",token,1,++sequence,IweInfiniteWorld.ChunkAt(t),true,clock.Now)&&world.Allows("a",t,clock.Now),"player admitted at "+t.X+","+t.Z);Check(control.Ledger.Count<=2*49&&native.Queued.Count<=2*49,"nothing is kept for the old place");
  }
  // Teleports faster than anything can be generated, every few ticks to another place.
  var random=new Random(5);native.Peak=0;int before=native.Requests;for(int i=0;i<400;i++){world.SetActor("a",targets[random.Next(targets.Length)]);run(1,3);}Check(native.Peak<=49*(targets.Length+1),"native queue bounded during rapid teleports: "+native.Peak);Check(native.Requests-before<400*49,"no request storm");
  world.SetActor("a",targets[0]);run(120,20);Check(world.NeighborhoodReady(IweInfiniteWorld.ChunkAt(targets[0])),"stable after 400 teleports");Check(world.NeighborhoodReady(IweInfiniteWorld.ChunkAt(new WorldPosition(-3000,3000))),"the other player was never affected");
  // One place that always fails, right where the player arrives.
  var bad=IweInfiniteWorld.ChunkAt(targets[1]);native.Fault=c=>c.Equals(bad)?new InvalidDataException("injected"):null;world.SetActor("a",targets[1]);int atStart=native.Requests;run(8000,20);
  Check(control.Ledger.State(bad)==WorkState.Failed,"faulty chunk is given up after its rounds: "+control.Ledger.State(bad));Check(native.Requests-atStart<49+13,"12 attempts at most, not "+(native.Requests-atStart-48));Check(native.Loaded.Count==97,"all other chunks are loaded: "+native.Loaded.Count);
  Check(!world.NeighborhoodReady(bad)&&health.WritesAllowed&&health.Inspect().State!=HealthState.Critical,"the player waits, the server runs");Check(sink.Count("IWE_FAULT ")>=1&&sink.Count("IWE_FAULT ")<=12,"logged without flooding");
  world.SetActor("a",targets[2]);run(60,20);Check(world.NeighborhoodReady(IweInfiniteWorld.ChunkAt(targets[2])),"the player can leave the faulty place");native.Fault=c=>null;health.Track("chunks",control.Ledger);health.RecoverQuarantined();world.SetActor("a",targets[1]);run(60,20);Check(world.NeighborhoodReady(bad),"explicit recovery after the cause is fixed");
  // The native limit is a refusal, never a wrapped index.
  foreach(long far in new[]{524288L,-524289L,2147483648L,4294967296L,long.MaxValue,long.MinValue}){var p=new WorldPosition(far,0);int x,z;Check(!world.NativeWindow.TryProject(IweInfiniteWorld.ChunkAt(p),out x,out z)&&world.Availability(p)==WorldAvailability.RequiresNativeMapping,"refused at "+far);}
  int nx,nz;Check(world.NativeWindow.TryProject(IweInfiniteWorld.ChunkAt(new WorldPosition(524287,-524288)),out nx,out nz)&&nx==32767&&nz==-32768,"last native chunk");
  // Late answers for an earlier place, token or time.
  world.SetActor("a",targets[3]);run(60,20);var here=IweInfiniteWorld.ChunkAt(targets[3]);Check(!world.Confirm("a",Guid.NewGuid(),1,99,here,true,clock.Now)&&!world.Confirm("a",token,2,99,here,true,clock.Now)&&!world.Confirm("a",token,1,sequence,here,true,clock.Now)&&!world.Confirm("a",token,1,99,bad,true,clock.Now),"forged token, epoch, repeated sequence and old place are refused");
  world.RemoveActor("a");Check(!world.Confirm("a",token,1,100,here,true,clock.Now)&&!world.Allows("a",targets[3],clock.Now),"messages after a disconnect have no effect");run(5,50);Check(control.Ledger.Count<=49,"a disconnect frees its requests");
  world.Stop();Check(world.DesiredCount==0&&world.NativeAvailability(targets[0],c=>true)==WorldAvailability.WaitingForData,"stopped world admits nobody");Throws<InvalidOperationException>(()=>world.SetActor("b",targets[0]),"stopped world takes no actors");
  int plans=0,pauses=0;Check(ChunkGenerationControl.Prepare(()=>{if(++plans<3)throw new IOException();return 7;},ms=>pauses++)==7&&plans==3&&pauses==2,"short storage errors are repeated before the first block");plans=0;Throws<InvalidDataException>(()=>ChunkGenerationControl.Prepare<int>(()=>{plans++;throw new InvalidDataException();},ms=>{}),"a deterministic error is passed on");Check(plans==1,"and not repeated");plans=0;Throws<IOException>(()=>ChunkGenerationControl.Prepare<int>(()=>{plans++;throw new IOException();},ms=>{}),"lasting storage error");Check(plans==3,"three attempts");
 }
 static void Regions()
 {
  var bad=new RegionCoordinate(3,0);var store=new Store();var generator=new Generator{Fault=c=>c.Equals(bad)?new InvalidDataException("injected"):null};var log=new Log();var events=new WorldEvents(log);var manager=new WorldManager(Config(),generator,store,events,log);var tracker=new NativeRegionTracker(manager,Config(),events,log,_=>{});
  var three=new[]{new ChunkCoordinate(0,0),new ChunkCoordinate(96,0),new ChunkCoordinate(-1,-1)};Throws<InvalidDataException>(()=>Wait(tracker.Submit(Snap(1,three))),"a failing region is reported");
  Check(manager.GetState(new RegionCoordinate(0,0))==RegionState.Active&&manager.GetState(new RegionCoordinate(-1,-1))==RegionState.Active,"the others are active");Check(tracker.Ledger.State(bad)==WorkState.RetryPending,"faulty region waits");
  int calls=generator.Calls;for(int i=0;i<50;i++)try{Wait(tracker.Submit(Snap(2+i,three)));}catch(AggregateException){}Check(generator.Calls-calls<8,"no hot retry loop: "+(generator.Calls-calls));
  generator.Fault=c=>null;for(int i=0;i<100&&manager.GetState(bad)!=RegionState.Active;i++){Thread.Sleep(100);Wait(tracker.Submit(Snap(100+i,three)));}Check(manager.GetState(bad)==RegionState.Active,"works again after recovery");
  // Failed save: the region stays in memory and is not reported as saved.
  var changed=manager.AcquireAsync(bad).Result;manager.UpdatePayload(changed,new byte[]{9,9});changed.Dispose();store.BadSave=c=>c.Equals(bad);Throws<IOException>(()=>Wait(tracker.Submit(Snap(301,three[0]))),"a failed save is reported");Check(manager.GetState(bad)==RegionState.Inactive&&store.Rows[bad].GetPayload().Length!=2,"changed region stays in memory");Check(manager.GetState(new RegionCoordinate(-1,-1))==RegionState.Unloaded,"the other one is unloaded");
  bool ended=false,clean=true;var stopping=tracker.StopAsync();try{ended=Wait(stopping);}catch(AggregateException){ended=true;clean=false;}Check(ended&&!clean,"stop with failing storage ends and says so");store.BadSave=c=>false;Check(manager.TryUnloadAsync(bad).Result&&store.Rows[bad].GetPayload().SequenceEqual(new byte[]{9,9}),"the change is saved once storage works");
  store.BadSave=c=>c.X==20;Throws<IOException>(()=>manager.AcquireAsync(new RegionCoordinate(20,0)).Wait(),"new region that cannot be saved is not handed out");Check(manager.GetState(new RegionCoordinate(20,0))==RegionState.Unloaded,"and not kept half ready");store.BadSave=c=>false;
  // Many users of one region, slow storage: one generation, one owner list.
  var slow=new Store{Delay=30};var once=new Generator();var shared=new WorldManager(Config(4),once,slow,new WorldEvents(log),log);var region=new RegionCoordinate(7,-7);var leases=Task.WhenAll(Enumerable.Range(0,40).Select(i=>Task.Run(()=>shared.AcquireAsync(region)))).Result;Check(once.Calls==1&&leases.All(l=>ReferenceEquals(l.Region,leases[0].Region)),"40 concurrent users, one generation");
  Parallel.ForEach(leases,l=>{l.Dispose();l.Dispose();});Check(shared.TryUnloadAsync(region).Result&&shared.ResidentCount==0&&slow.Rows.Count==1,"leases are released once each");
  var full=Enumerable.Range(0,4).Select(i=>shared.AcquireAsync(new RegionCoordinate(i,0)).Result).ToArray();Throws<RegionCapacityException>(()=>shared.AcquireAsync(new RegionCoordinate(9,9)).Wait(),"capacity limit");foreach(var l in full)l.Dispose();foreach(var l in full)shared.TryUnloadAsync(l.Coordinate).Wait();var again=shared.AcquireAsync(new RegionCoordinate(9,9)).Result;again.Dispose();Check(shared.TryUnloadAsync(again.Coordinate).Result&&shared.ResidentCount==0,"usable after pressure");
  // World change while work is running: the old world finishes alone and does not reach the new one.
  var oldStore=new Store{Delay=150};var oldLog=new Log();var oldEvents=new WorldEvents(oldLog);var oldWorld=new WorldManager(Config(),new Generator(),oldStore,oldEvents,oldLog);var oldTracker=new NativeRegionTracker(oldWorld,Config(),oldEvents,oldLog,_=>{});var pending=oldTracker.Submit(Snap(1,three));var stop=oldTracker.StopAsync();
  var newStore=new Store();var newWorld=new WorldManager(Config(),new Generator(),newStore,new WorldEvents(log),log);var lease=newWorld.AcquireAsync(new RegionCoordinate(0,0)).Result;Throws<InvalidOperationException>(()=>Wait(oldTracker.Submit(Snap(2,three))),"stopping world takes no work");Check(Wait(Task.WhenAll(pending,stop))&&oldWorld.ResidentCount==0,"old jobs end");Check(newWorld.ResidentCount==1&&newStore.Rows.Keys.Single().Equals(new RegionCoordinate(0,0)),"nothing of the old world reaches the new one");lease.Dispose();
 }
 static void Files()
 {
  string dir=Dir("atomic"),file=Path.Combine(dir,"a.bin");AtomicFile.Write(file,new byte[]{1,2,3});
  Throws<IOException>(()=>AtomicFile.Write(file,s=>{s.Write(new byte[4096],0,4096);throw new IOException("injected disk full");}),"interrupted write is reported");Check(Bytes(file).Length==3&&Leftovers(dir)==0,"old content and no remains");
  Parallel.For(0,200,i=>AtomicFile.Write(file,Enumerable.Repeat((byte)i,5000).ToArray()));var last=Bytes(file);Check(last.Length==5000&&last.All(b=>b==last[0])&&Leftovers(dir)==0,"200 concurrent writers never mix");
  string orphan=file+".tmp-"+new string('a',32),foreign=Path.Combine(dir,"my.tmp-notes");File.WriteAllText(orphan,"x");File.WriteAllText(foreign,"x");File.SetLastWriteTimeUtc(orphan,DateTime.UtcNow.AddHours(-1));File.SetLastWriteTimeUtc(foreign,DateTime.UtcNow.AddHours(-1));Check(AtomicFile.RemoveLeftovers(dir,TimeSpan.FromMinutes(10))==1&&File.Exists(foreign),"only own remains are removed");
  // POI identities: referenced by saves, never replaced.
  string pois=Dir("pois");var index=new PoiSpatialIndex(pois,"id");for(int i=0;i<3;i++)index.Put(new GlobalPoiRecord{Id="p"+i,Prefab="house",Tags="",QuestTags="",X=i*1024L+5,Z=5,Y=60,Width=10,Height=10,Depth=10,NativeId=i+1});Check(new PoiSpatialIndex(pois,"id").Verify()==3,"three partitions");
  string part=Path.Combine(pois,"1_0.pois");var cut=Bytes(part).Take(40).ToArray();File.WriteAllBytes(part,cut);var damaged=new PoiSpatialIndex(pois,"id");var named=Throws<InvalidDataException>(()=>damaged.Verify(),"damaged identities are found at the start");Check(named!=null&&named.Message.Contains("1_0.pois"),"and named");
  Throws<InvalidDataException>(()=>damaged.Put(new GlobalPoiRecord{Id="n",Prefab="h",X=1030,Z=5,Y=60,Width=1,Height=1,Depth=1}),"no write over a damaged partition");Check(Bytes(part).SequenceEqual(cut)&&damaged.Find("p0",5,5)!=null&&damaged.Find("p2",2053,5)!=null,"file unchanged, neighbours readable");
  // Revisions of player changes: disk first, damaged ones isolated.
  string revs=Dir("revisions");var revisions=new StaticRevisionIndex(revs,"id");var c0=new ChunkCoordinate(1,1);Check(revisions.Changed(c0,true)==1&&revisions.Changed(c0,true)==2&&new StaticRevisionIndex(revs,"id").Revision(c0)==2,"revisions are durable");string rev=Directory.GetFiles(revs).Single();var sealedBytes=Bytes(rev);
  File.WriteAllBytes(rev,sealedBytes.Take(sealedBytes.Length-40).ToArray());Check(new StaticRevisionIndex(revs,"id").Revision(c0)==2,"files of older builds without checksum are read");
  File.WriteAllBytes(rev,sealedBytes);Corrupt(rev);var hurt=Bytes(rev);var reopened=new StaticRevisionIndex(revs,"id");Throws<InvalidDataException>(()=>reopened.Revision(c0),"changed byte is found");Throws<InvalidDataException>(()=>reopened.Changed(c0,true),"no write over a damaged partition");Check(Bytes(rev).SequenceEqual(hurt)&&reopened.Changed(new ChunkCoordinate(5000,5000),true)==1,"file unchanged, others usable");
  // Snapshots repeat what the world stores: rebuilt.
  string snaps=Dir("snapshots");var cache=new StaticSnapshotStore(snaps,"w","id");var shot=new StaticBlockSnapshot(c0,new StaticVoxel[65536],new byte[256],3,"native-server");cache.Write(shot);Check(cache.Read(c0,3)!=null&&cache.Read(new ChunkCoordinate(9,9))==null,"snapshot hit and missing file");
  string snap=Directory.GetFiles(snaps,"*",SearchOption.AllDirectories).Single();File.WriteAllBytes(snap,Bytes(snap).Take(20).ToArray());Check(cache.Read(c0,3)==null&&cache.Discarded==1&&!File.Exists(snap),"truncated snapshot is a miss");cache.Write(shot);Check(cache.Read(c0,3)!=null,"and is built again");
  var ledgerFile=Path.Combine(Dir("edits"),"edits.bin");var edits=new LodEditLedger(ledgerFile,"id");edits.Remember(c0,4);Check(edits.Save()&&new LodEditLedger(ledgerFile,"id").Count==1,"edit list");Corrupt(ledgerFile);var rejected=new LodEditLedger(ledgerFile,"id");Check(rejected.Rejected&&rejected.Count==0,"damaged edit list is refused");rejected.Remember(c0,5);Check(rejected.Save()&&File.Exists(ledgerFile+".damaged")&&new LodEditLedger(ledgerFile,"id").Count==1,"and set aside, not overwritten");
  if(Environment.UserName!="root")
  {
   string locked=Dir("locked");string kept=Path.Combine(locked,"k");File.WriteAllText(kept,"old");Chmod("555",locked);try{Throws<UnauthorizedAccessException>(()=>AtomicFile.WriteText(kept,"new"),"permission denied is reported");}finally{Chmod("755",locked);}Check(File.ReadAllText(kept)=="old"&&Leftovers(locked)==0,"content unchanged without permission");
   Chmod("555",revs);var ro=new StaticRevisionIndex(revs,"id");var far=new ChunkCoordinate(5000,5000);try{Throws<UnauthorizedAccessException>(()=>ro.Changed(far,true),"revision without permission");Check(ro.Revision(far)==1,"memory does not run ahead of the disk");}finally{Chmod("755",revs);}Check(ro.Changed(far,true)==2,"change can be repeated");
  }
 }
 static void Chmod(string mode,string path){using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("chmod",mode+" \""+path+"\""){UseShellExecute=false}))p.WaitForExit();}
 static void Database()
 {
  string file=Path.Combine(Dir("db"),"world.sqlite");var config=Config();var generator=new Generator();Func<string,Func<DbConnection>> connect=extra=>()=>new SqliteConnection("Data Source="+file+";Pooling=False"+extra);
  var one=new RegionCoordinate(1,1);var health=new ServerHealth((l,e)=>{},ServerHealth.ProcessClock);ServerHealth.Install(health);health.BeginWorld("w","p","s");
  using(var store=new SqliteWorldPersistence(connect(""),config,generator.Version)){store.SaveAsync(generator.GenerateAsync(one,42).Result).Wait();Check(store.LoadAsync(one).Result!=null&&store.LoadAsync(new RegionCoordinate(5,5)).Result==null,"save, load and missing row");}
  // Disk full: SQLite itself refuses further pages.
  DbConnection limited=null;using(var store=new SqliteWorldPersistence(()=>limited=new SqliteConnection("Data Source="+file+";Pooling=False"),config,generator.Version))
  {
   using(var c=limited.CreateCommand()){c.CommandText="PRAGMA page_count";long pages=Convert.ToInt64(c.ExecuteScalar());c.CommandText="PRAGMA max_page_count="+(pages+4);c.ExecuteScalar();}
   var big=new WorldRegion(new RegionCoordinate(2,2),42,generator.Version,new byte[900000]);var full=Throws<PersistenceFault>(()=>store.SaveAsync(big).Wait(),"disk full is reported");Check(full!=null&&!full.Critical&&FaultPolicy.Classify(full)==FaultScope.Recoverable,"and can be repeated");
   Check(store.LoadAsync(big.Coordinate).Result==null&&store.LoadAsync(one).Result!=null,"rolled back, older rows intact");Check(health.Inspect().PersistenceErrors>0&&health.Inspect().State!=HealthState.Healthy,"visible in the server state");
   using(var c=limited.CreateCommand()){c.CommandText="PRAGMA max_page_count=1000000";c.ExecuteScalar();}store.SaveAsync(big).Wait();Check(store.LoadAsync(big.Coordinate).Result!=null&&health.Inspect().PersistenceFailuresInRow==0,"saved once there is room");
  }
  // Second writer holds the database.
  using(var store=new SqliteWorldPersistence(connect(";Default Timeout=1"),config,generator.Version))using(var other=new SqliteConnection("Data Source="+file+";Pooling=False;Journal Mode=WAL"))
  {
   other.Open();using(var c=other.CreateCommand()){c.CommandText="BEGIN IMMEDIATE";c.ExecuteNonQuery();var region=generator.GenerateAsync(new RegionCoordinate(3,3),42).Result;var busy=Throws<PersistenceFault>(()=>store.SaveAsync(region).Wait(),"locked database is reported");Check(busy!=null&&!busy.Critical,"locked is not damaged");c.CommandText="ROLLBACK";c.ExecuteNonQuery();store.SaveAsync(region).Wait();Check(store.LoadAsync(region.Coordinate).Result!=null,"saved after the lock is gone");}
  }
  // Damaged file: critical, no further write, file left as it is.
  SqliteConnection.ClearAllPools();var bytes=Bytes(file);for(int i=4096;i<bytes.Length;i++)bytes[i]=(byte)(i*31);File.WriteAllBytes(file,bytes);var hurt=Bytes(file);
  // Either the start is refused by the integrity check, or the first access fails critically and all writes stop.
  Exception damage=null;try{using(var store=new SqliteWorldPersistence(connect(""),config,generator.Version)){try{store.LoadAsync(one).Wait();}catch(AggregateException e){var f=FaultPolicy.Root(e)as PersistenceFault;Check(f!=null&&f.Critical,"damaged table is critical");Throws<PersistenceFault>(()=>store.SaveAsync(generator.GenerateAsync(one,42).Result).Wait(),"writes stop after damage");throw;}}}catch(Exception e){damage=e;}
  Check(damage!=null,"damaged database is reported");var after=Bytes(file);var differ=Enumerable.Range(0,Math.Min(after.Length,hurt.Length)).Where(i=>after[i]!=hurt[i]).ToArray();Check(after.Length==hurt.Length&&differ.All(i=>i<100),"nothing is repaired or replaced by defaults; the provider itself only switches the journal flag in the file header: "+string.Join(",",differ.Take(20)));Console.WriteLine("  damaged database: "+(damage==null?"none":FaultPolicy.Root(damage).Message));
  File.WriteAllText(file,"somebody's file "+new string('.',500));hurt=Bytes(file);Exception foreign=null;try{new SqliteWorldPersistence(connect(""),config,generator.Version).Dispose();}catch(Exception e){foreign=e;}Check(foreign!=null&&Bytes(file).SequenceEqual(hurt),"foreign file is refused and unchanged");
  // Shutdown while a save is running, and with a failing one.
  foreach(bool fail in new[]{false,true})
  {
   var slow=new Store{Delay=120,BadSave=c=>false};var log=new Log();var lines=new List<string>();var session=new ServerWorldSession(config,()=>slow,log,l=>{lock(lines)lines.Add(l);});session.StartAsync().Wait();slow.BadSave=c=>fail;var work=session.SubmitNativeSnapshot(Snap(1,new ChunkCoordinate(500,500)));var stop=session.StopAsync();bool ended;try{ended=Wait(Task.WhenAll(work,stop));}catch(AggregateException){ended=stop.IsCompleted;}
   Check(ended&&stop.IsFaulted==fail,"shutdown during a save ends, failing="+fail);Check(lines.Any(l=>l.StartsWith("SESSION_SAVED"))!=fail,"success is only reported when it is true, failing="+fail);
  }
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]private static void Fill(SharedTemplates<byte[]> t,int from,int to,System.Collections.Generic.List<byte[]> users){for(int i=from;i<to;i++){var b=t.Add("p"+i,new byte[65536]);if(users!=null)users.Add(b);}}
 /// <summary>All pool threads wait for a result whose planning is split up. The planner must finish without them, as the running server showed.</summary>
 private static void SharedPlanning()
 {
  int most,io,min,mio;System.Threading.ThreadPool.GetMaxThreads(out most,out io);System.Threading.ThreadPool.GetMinThreads(out min,out mio);int size=Math.Max(min,Environment.ProcessorCount);Check(System.Threading.ThreadPool.SetMaxThreads(size,io),"pool limited");
  try
  {
   using(var full=new System.Threading.CountdownEvent(size))using(var done=new System.Threading.ManualResetEvent(false))
   {
    int waiting=size;for(int i=0;i<size;i++)System.Threading.ThreadPool.QueueUserWorkItem(_=>{full.Signal();done.WaitOne();System.Threading.Interlocked.Decrement(ref waiting);});Check(full.Wait(30000),"every pool thread is waiting");
    var hits=new int[200];var planner=new System.Threading.Thread(()=>PlanWork.For(200,4,i=>System.Threading.Interlocked.Increment(ref hits[i]))){IsBackground=true};planner.Start();bool finished=planner.Join(10000);done.Set();
    Check(finished,"planning finishes although no pool thread is free");Check(hits.All(h=>h==1),"every part runs exactly once");var end=DateTime.UtcNow.AddSeconds(30);while(System.Threading.Thread.VolatileRead(ref waiting)>0&&DateTime.UtcNow<end)System.Threading.Thread.Sleep(5);
   }
  }
  finally{System.Threading.ThreadPool.SetMaxThreads(most,io);}
  for(int round=0;round<300;round++){var hits=new int[37];PlanWork.For(37,6,i=>{if(i%9==0)System.Threading.Thread.Yield();System.Threading.Interlocked.Increment(ref hits[i]);});Check(hits.All(h=>h==1),"parts with free helpers");}
  Exception seen=null;try{PlanWork.For(50,4,i=>{if(i==7)throw new InvalidOperationException("part 7");});}catch(InvalidOperationException e){seen=e;}Check(seen!=null&&seen.Message=="part 7","the failure of a part reaches the caller");PlanWork.For(0,4,i=>{throw new Exception();});
 }
 private static void Templates()
 {
  var t=new SharedTemplates<byte[]>(4);var users=new System.Collections.Generic.List<byte[]>();Fill(t,0,40,users);GC.Collect();byte[] found;
  Check(Enumerable.Range(0,40).All(i=>t.TryGet("p"+i,out found)&&ReferenceEquals(found,users[i])),"a template in use is found again and never loaded twice");
  Check(ReferenceEquals(t.Add("p3",new byte[1]),users[3]),"the first loaded template is used by all");GC.KeepAlive(users);users=null;
  var free=new SharedTemplates<byte[]>(4);Fill(free,0,400,null);GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Check(free.Count<200&&free.TryGet("p399",out found)&&free.TryGet("p396",out found),"unused templates are released, the last ones stay");free.Clear();Check(free.Count==0&&!free.TryGet("p399",out found),"nothing is left after a world");
 }
 /// <summary>Start, stop and shared limits of the server, without the game.</summary>
 static void Runtime()
 {
  // The same mod twice.
  var table=new Dictionary<string,string>();var start=new StartGuard(table);Check(start.Enter("Server","/mods/A/")&&!start.Enter("Server","/mods/A")&&start.Enter("Client","/mods/B"),"a repeated start from the same folder is ignored");
  var twice=Throws<InvalidOperationException>(()=>new StartGuard(table).Enter("Server","/mods/copy"),"a second copy is refused");Check(twice!=null&&twice.Message.Contains("/mods/A")&&twice.Message.Contains("/mods/copy"),"and both folders are named");
  int first=0;var many=new StartGuard();Parallel.For(0,200,i=>{if(many.Enter("x","/m"))Interlocked.Increment(ref first);});Check(first==1,"one start among 200 concurrent ones");Check(StartGuard.Process.Enter("test","/a")&&!StartGuard.Process.Enter("test","/a"),"one table per process");
  // A start that finishes late.
  var gate=new SessionGate();object one=new object(),two=new object();Check(!gate.TryReady(one)&&gate.Phase==SessionPhase.Stopped,"nothing is ready without a start");gate.Starting(one);gate.Stop();Check(!gate.TryReady(one),"an ended world cannot become ready");gate.Starting(one);gate.Starting(two);Check(!gate.TryReady(one)&&gate.TryReady(two)&&gate.Phase==SessionPhase.Ready,"only the newest start counts");gate.Fail();Check(!gate.TryReady(two)&&gate.Phase==SessionPhase.Failed,"a failure is final");gate.Stop();gate.Fail();Check(gate.Phase==SessionPhase.Stopped,"the end is not a failure");gate.Starting(one);gate.Fail();Check(!gate.TryReady(one),"failed before ready");
  for(int round=0;round<500;round++){var g=new SessionGate();var s=new object();g.Starting(s);var race=new Barrier(2);bool ready=false;var a=Task.Run(()=>{race.SignalAndWait();ready=g.TryReady(s);});race.SignalAndWait();if(round%2==0)g.Stop();else g.Fail();a.Wait();if(g.Phase==SessionPhase.Ready){Check(false,"ready after the end, round "+round+" "+ready);break;}}
  var clock=new Clock();var health=new ServerHealth((l,e)=>{},clock.Read);health.BeginWorld("w","p","1");long world=health.Epoch;health.EndWorld();health.WorldReady(world);health.Gauge("late",()=>1,world);health.Track("late",new WorkLedger<int>(new RetryPolicy()),world);Check(!health.IsReady&&health.Inspect().Gauges.Length==0,"late registration of an ended world");health.BeginWorld("w","p","2");health.WorldReady(world);Check(!health.IsReady,"or of the previous one");health.WorldReady(health.Epoch);Check(health.IsReady,"the current one counts");
  // Reading and writing fail independently.
  for(int i=0;i<3;i++)health.PersistenceFailed();health.PersistenceSucceeded(true);Check(health.Inspect().Reason=="persistence-failing","a successful load does not hide failing saves");health.PersistenceSucceeded();for(int i=0;i<3;i++)health.PersistenceFailed(true);health.PersistenceSucceeded();Check(health.Inspect().Reason=="persistence-failing","nor the other way round");health.PersistenceSucceeded(true);Check(health.Inspect().PersistenceFailuresInRow==0,"loads recover by themselves");
  // One sender cannot take the room or the time of the others.
  var box=new PeerInbox<string,int>(64,8,20);int taken=0;for(int i=0;i<10000;i++)if(box.Enqueue("flood",i))taken++;Check(taken==8&&box.Dropped==9992,"limit per sender "+taken);for(int p=0;p<7;p++)for(int i=0;i<2;i++)Check(box.Enqueue("p"+p,i),"room for others");
  var turns=new List<string>();string peer;int item;while(box.TryTake(out peer,out item))turns.Add(peer);Check(turns.Take(8).Distinct().Count()==8&&turns.Count==22&&turns.Skip(16).All(t=>t=="flood"),"served in turn: "+string.Join(",",turns));
  for(int i=0;i<25;i++)box.Enqueue(null,i);Check(box.Count==20,"messages of the server have their own limit");box.Enqueue("gone",1);box.Enqueue("stays",2);Check(box.Forget("gone")==1&&box.Forget("gone")==0&&box.Count==21,"departed sender leaves nothing");box.Clear();Check(!box.TryTake(out peer,out item)&&box.Count==0,"cleared");
  var order=new Dictionary<string,int>();var busy=new PeerInbox<string,int>(4096,64,1);long sent=0,got=0;bool sorted=true;var writers=Enumerable.Range(0,16).Select(w=>Task.Run(()=>{for(int i=0;i<3000;i++)if(busy.Enqueue("w"+w,i))Interlocked.Increment(ref sent);if(w%4==0)busy.Forget("w"+w);})).ToArray();while(!Task.WaitAll(writers,0)||busy.Count>0){if(!busy.TryTake(out peer,out item))continue;got++;int last;if(order.TryGetValue(peer,out last)&&last>=item)sorted=false;order[peer]=item;}Check(sorted&&got<=sent&&busy.Count==0,"concurrent senders keep their order");
  // A table full of failures leaves room for healthy work.
  long now=0;var ledger=new WorkLedger<int>(new RetryPolicy(4,1000,4000,100000,3),64,5000);for(int i=0;i<64;i++){ledger.TryQueue(i,i);ledger.Begin(i,i);ledger.Fail(i,i,"x");}now=100;Check(ledger.TryQueue(1000,now)&&ledger.Begin(1000,now)&&ledger.Complete(1000)&&ledger.Count==64,"new work starts although 64 items have failed");Check(ledger.State(0)==WorkState.None&&ledger.State(63)==WorkState.RetryPending,"the oldest waiting failure made room");
  ledger.Clear();for(int i=0;i<64;i++)for(int k=0;k<4;k++)ledger.Fail(i,i,"x");ledger.Clear();var busyLedger=new WorkLedger<int>(new RetryPolicy(),8,5000);for(int i=0;i<8;i++)busyLedger.TryQueue(i,0);Check(!busyLedger.TryQueue(9,0)&&busyLedger.Fail(9,0,"x")==WorkState.RetryPending&&busyLedger.Count==8,"work in progress is not displaced, but every failure is recorded");
  // Many players in different places. The sixteenth was the last one to be served before.
  var big=new IweInfiniteWorld("w",1,"p");for(int i=0;i<IweInfiniteWorld.MaximumActors;i++)Check(big.ConnectActor("a"+i,new WorldPosition(i*2000-60000,i*1500-40000),"w","p")!=Guid.Empty,"player "+i);Check(big.DesiredCount==IweInfiniteWorld.MaximumDesiredChunks,"every player has the full surroundings "+big.DesiredCount);Throws<InvalidOperationException>(()=>big.ConnectActor("more",new WorldPosition(0,0),"w","p"),"one above the limit");Check(big.DesiredCount==IweInfiniteWorld.MaximumDesiredChunks&&IweInfiniteWorld.Configuration.Contains("maxClients=16"),"refusal changes nothing; the identity of stored worlds is unchanged");
  // The game is asked without our lock: a callback from another thread must not wait for it.
  bool inTime=false;big.NativeAvailability(new WorldPosition(0,0),c=>{var other=Task.Run(()=>big.DesiredCount);inTime=other.Wait(5000);return true;});Check(inTime,"no lock is held while the game is asked");
  Templates();SharedPlanning();
  var recent=new RecencyOrder<int>();for(int i=0;i<4;i++)recent.Touch(i);recent.Touch(0);int oldest;Check(recent.TryOldest(out oldest)&&oldest==1&&recent.Count==4,"used places stay");recent.Remove(1);recent.TryOldest(out oldest);Check(oldest==2,"next one");
  // Regions: unchanged ones leave without a write, also when writing is impossible.
  var store=new Store();var log=new Log();var manager=new WorldManager(Config(),new Generator(),store,new WorldEvents(log),log);var clean=manager.AcquireAsync(new RegionCoordinate(1,1)).Result;int saves=store.Saves;clean.Dispose();store.BadSave=c=>true;Check(manager.TryUnloadAsync(clean.Coordinate).Result&&store.Saves==saves,"no write for unchanged data");
  store.BadSave=c=>false;var dirty=manager.AcquireAsync(new RegionCoordinate(1,1)).Result;manager.UpdatePayload(dirty,new byte[]{7});dirty.Dispose();store.BadSave=c=>true;Throws<IOException>(()=>manager.TryUnloadAsync(dirty.Coordinate).Wait(),"changed data is not dropped");store.BadSave=c=>false;Check(manager.TryUnloadAsync(dirty.Coordinate).Result&&store.Rows[dirty.Coordinate].GetPayload()[0]==7,"and saved later");
  // A start that fails: the stop reports no second, misleading error and commits nothing.
  var lines=new List<string>();var failing=new ServerWorldSession(Config(),()=>{throw new IOException("no database");},log,l=>{lock(lines)lines.Add(l);});Throws<IOException>(()=>failing.StartAsync().Wait(),"cause of the failed start");Check(Wait(failing.StopAsync())&&lines.Any(l=>l.StartsWith("SESSION_CLOSED committed=false"))&&!lines.Any(l=>l.StartsWith("SESSION_SAVED")),"stop after a failed start");
  // Registering a known place again costs no write; the cache directory is not listed for every entry.
  var pois=new PoiSpatialIndex(Dir("again"),"id");Func<GlobalPoiRecord> record=()=>new GlobalPoiRecord{Id="p",Prefab="house",Tags="a",X=5,Z=5,Y=60,Width=10,Height=10,Depth=10,NativeId=1};pois.Put(record());string file=Path.Combine(temp,"again","0_0.pois");File.SetLastWriteTimeUtc(file,new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc));pois.Put(record());Check(File.GetLastWriteTimeUtc(file).Year==2020,"identical record is not written again");File.Delete(file);pois.Put(record());Check(File.Exists(file),"but a missing file is");var tier=record();tier.Tier=3;pois.Put(tier);Check(new PoiSpatialIndex(Path.Combine(temp,"again"),"id").Find("p",5,5).Tier==3,"changed metadata is written");
  var random=new Random(1);string snapDir=Dir("listing");var snaps=new StaticSnapshotStore(snapDir,"w","id",2097152);Func<int,StaticBlockSnapshot> shot=i=>{var v=new StaticVoxel[65536];for(int k=0;k<v.Length;k+=12)v[k].Raw=(uint)random.Next();return new StaticBlockSnapshot(new ChunkCoordinate(i,0),v,new byte[256],1,"native-server");};
  // About fifteen entries fit, as with the packed files of the builds before.
  for(int i=0;i<60;i++)snaps.Write(shot(i));long bytes=new DirectoryInfo(snapDir).GetFiles().Sum(f=>f.Length);Check(bytes<=2097152&&snaps.Read(new ChunkCoordinate(59,0),1)!=null&&snaps.Read(new ChunkCoordinate(0,0),1)==null,"cache stays within its limit, newest kept: "+bytes);Check(snaps.Listings<55,"directory listed "+snaps.Listings+" times for 60 entries");
 }
 // The form of the builds before for the network, written out voxel by voxel. Client and server of one release must keep to it.
 static byte[] OldEncode(StaticVoxel[] blocks,byte[] biomes,ChunkCoordinate c,long revision,string source,string identity)
 {
  using(var output=new MemoryStream()){using(var zip=new System.IO.Compression.GZipStream(output,System.IO.Compression.CompressionMode.Compress,true))using(var w=new BinaryWriter(zip)){w.Write("IWE-STATIC-BLOCKS-2");w.Write(identity);w.Write(c.X);w.Write(c.Z);w.Write(revision);w.Write(source);w.Write(biomes);for(int i=0;i<65536;){int end=i+1;while(end<65536&&end-i<65535&&blocks[end].Equals(blocks[i]))end++;var v=blocks[i];w.Write((ushort)(end-i));w.Write(v.Raw);w.Write(v.Damage);w.Write(v.Density);w.Write(v.Textures);w.Write(v.WaterMass);i=end;}}return output.ToArray();}
 }
 static StaticVoxel[] Voxels(int kind,Random random)
 {
  var v=new StaticVoxel[65536];if(kind==0)return v;if(kind==1){for(int i=0;i<v.Length;i++)v[i]=new StaticVoxel{Raw=7,Density=-128};return v;}
  for(int c=0;c<256;c++){int ground=kind==2?60:20+random.Next(180);for(int y=0;y<256;y++)v[c*256+y]=y<ground?new StaticVoxel{Raw=(uint)(1+y/20),Density=-128}:y==ground?new StaticVoxel{Raw=9,Density=(sbyte)-random.Next(128)}:new StaticVoxel{Density=127};}
  if(kind>=4)for(int i=0;i<3000;i++)v[random.Next(65536)]=new StaticVoxel{Raw=(uint)random.Next(),Damage=random.Next(500),Density=(sbyte)random.Next(-128,128),Textures=((long)random.Next()<<32)|(uint)random.Next(),WaterMass=(ushort)random.Next(65536)};
  if(kind==5)for(int i=0;i<v.Length;i++)v[i].Raw=(uint)i;return v;
 }
 /// <summary>The caches behind the first distant levels: same contents in every form, damage found, limits kept, many workers at once.</summary>
 static void Caches()
 {
  var random=new Random(20261231);string root=Dir("caches");
  for(int kind=0;kind<6;kind++)
  {
   var v=Voxels(kind,random);var biomes=new byte[256];random.NextBytes(biomes);var c=new ChunkCoordinate(-7+kind,long.MaxValue/64-kind);var s=new StaticBlockSnapshot(c,v,biomes,3,"native-server");Check(s.Blocks.SequenceEqual(v),"every voxel is kept, kind "+kind);bool all=true;for(int i=0;i<4000;i++){int x=random.Next(16),y=random.Next(256),z=random.Next(16);all&=s.At(x,y,z).Equals(v[StaticBlockSnapshot.Index(x,y,z)])&&s.Voxel(s.Kind(x,y,z)).Equals(s.At(x,y,z));}Check(all,"single places, kind "+kind);
   Check(s.Encode("w/id").SequenceEqual(OldEncode(v,biomes,c,3,"native-server","w/id")),"network bytes unchanged, kind "+kind);var far=StaticBlockSnapshot.Decode(s.Encode("w/id"),"w/id");var disk=StaticBlockSnapshot.Unpack(s.Pack("w/id"),"w/id");
   foreach(var other in new[]{far,disk})Check(other.Blocks.SequenceEqual(v)&&other.Biomes.SequenceEqual(biomes)&&other.Revision==3&&other.Source=="native-server"&&other.Chunk.Equals(c)&&other.ContentHash()==s.ContentHash(),"network and disk return the same chunk, kind "+kind);
   var renamed=s.As(9,"x");Check(renamed.Revision==9&&renamed.Source=="x"&&renamed.ContentHash()==s.ContentHash(),"another revision, same blocks");int at=random.Next(65536);v[at].Damage++;Check(s.At(at/256%16,at%256,at/4096).Damage==v[at].Damage-1,"a snapshot is not changed from outside");Check(new StaticBlockSnapshot(c,v,biomes,3,"native-server").ContentHash()!=s.ContentHash(),"one changed block changes the hash");
   if(kind==4){var packed=s.Pack("w/id");int found=0;for(int i=0;i<300;i++){var hurt=(byte[])packed.Clone();hurt[random.Next(hurt.Length)]^=(byte)(1<<random.Next(8));try{StaticBlockSnapshot.Unpack(hurt,"w/id");}catch(InvalidDataException){found++;}}Check(found==300,"every changed bit is found: "+found);foreach(int n in new[]{0,5,12,300,packed.Length-1})Throws<InvalidDataException>(()=>StaticBlockSnapshot.Unpack(packed.Take(n).ToArray(),"w/id"),"cut off after "+n);Throws<InvalidDataException>(()=>StaticBlockSnapshot.Unpack(packed,"other"),"another world");}
  }
  // Files of the builds before are read and replaced by the next write.
  var place=new ChunkCoordinate(4,-4);var hills=Voxels(4,random);var shot=new StaticBlockSnapshot(place,hills,new byte[256],5,"native-server");string folder=Path.Combine(root,"old");var store=new StaticSnapshotStore(folder,"w","id");string before=Path.Combine(folder,"4_-4.blocks1");File.WriteAllBytes(before,OldEncode(hills,new byte[256],place,5,"native-server",store.Identity));var got=store.Read(place,5);Check(got!=null&&got.ContentHash()==shot.ContentHash(),"file of an older build is used");Check(store.Read(place,6)==null&&store.RevisionMismatches==1,"but not for a newer revision");
  store.Write(shot.As(6,"native-server"));Check(!File.Exists(before)&&store.Read(place,6)!=null&&store.Read(place,5)==null,"the next write replaces it");Check(new StaticSnapshotStore(folder,"other","id").Read(place,6)==null,"another world does not get it");
  // Memory is limited by size, the longest unused goes first.
  var memory=new SnapshotMemory(shot.Bytes*3+shot.Bytes/2);Func<int,StaticBlockSnapshot> at2=i=>new StaticBlockSnapshot(new ChunkCoordinate(i,0),hills,new byte[256],1,"m");for(int i=0;i<3;i++)memory.Put(at2(i));StaticBlockSnapshot hit;Check(memory.TryGetValue(new ChunkCoordinate(0,0),out hit),"known");memory.Put(at2(3));Check(memory.Count==3&&!memory.TryGetValue(new ChunkCoordinate(1,0),out hit)&&memory.TryGetValue(new ChunkCoordinate(0,0),out hit),"the used one stays, the unused goes");memory.Put(at2(3));Check(memory.Count==3&&memory.Bytes==memory.Count*at2(0).Bytes,"accounts are right after a replacement");memory.Clear();Check(memory.Bytes==0&&memory.Count==0,"empty");
  // Workers read, write and damage one folder at once: a reader gets the right chunk or none.
  var shared=new StaticSnapshotStore(Path.Combine(root,"shared"),"w","id",4194304);var made=Enumerable.Range(0,24).Select(i=>{var v=Voxels(3,random);v[i].Raw=1000u+(uint)i;return new StaticBlockSnapshot(new ChunkCoordinate(i,i),v,new byte[256],1,"m");}).ToArray();Func<StaticBlockSnapshot,StaticBlockSnapshot,bool> same=(a,b)=>a.Top==b.Top&&a.Kinds==b.Kinds&&Enumerable.Range(0,a.Kinds).All(k=>a.Voxel(k).Equals(b.Voxel(k)))&&a.Cells.SequenceEqual(b.Cells);int wrong=0,served=0;
  Wait(Task.WhenAll(Enumerable.Range(0,6).Select(t=>Task.Run(()=>{var r=new Random(t);for(int i=0;i<250;i++){int k=r.Next(24);if(r.Next(3)==0)shared.Write(made[k]);else if(t==0&&r.Next(6)==0){try{File.WriteAllBytes(Path.Combine(root,"shared",k+"_"+k+".blocks3"),new byte[r.Next(400)]);}catch(IOException){}}else{var s=shared.Read(new ChunkCoordinate(k,k),1);if(s==null)continue;Interlocked.Increment(ref served);if(!same(s,made[k]))Interlocked.Increment(ref wrong);}}}))));Check(wrong==0&&served>200,"many workers, one folder: "+served+" served, "+wrong+" wrong");Check(Leftovers(Path.Combine(root,"shared"))==0,"no halves left");
  // Writing behind the work.
  var writer=new BackgroundWriter(4);var hold=new ManualResetEventSlim();var order=new List<int>();writer.Offer(()=>hold.Wait());SpinWait.SpinUntil(()=>writer.Pending==1,2000);Thread.Sleep(20);int taken=0;for(int i=0;i<10;i++){int k=i;if(writer.Offer(()=>{lock(order)order.Add(k);}))taken++;}Check(taken<=4&&taken>=3&&writer.Dropped==10-taken,"a full queue leaves out, it does not wait: "+taken);Check(!writer.Drain(30),"waiting ends in time");hold.Set();Check(writer.Drain(5000)&&writer.Pending==0,"then the queue is free");
  var lively=new BackgroundWriter(100);for(int i=0;i<50;i++){int k=i;lively.Offer(()=>{if(k==10)throw new IOException("disk full");lock(order)order.Add(100+k);});}Check(lively.Drain(5000)&&lively.Written==49&&lively.Failed==1&&order.Where(k=>k>=100).SequenceEqual(Enumerable.Range(100,50).Where(k=>k!=110)),"in order; one failure stops nothing");
  // Texture density of a mesh. The expected numbers are what Unity 2022.3.62 returned for the same triangles.
  var density=new TextureDensity();Func<double[],double[],float> dense=(areas,ratios)=>{density.Mesh(areas.Length);foreach(double v in areas){float side=(float)Math.Sqrt(v);density.World(side,0,0,0,0,side);}density.Ready();float result=0;for(int k=0;k<2;k++){density.Begin();for(int i=0;i<areas.Length;i++)density.Texture((float)(areas[i]*.5/ratios[i]));result=density.End();}return result;};Func<double,double,bool> equal=(x,y)=>Math.Abs(x/y-1)<1e-5;
  Check(equal(dense(new[]{0.196114,0.876716,0.735522,0.003454,0.000672,0.000789,0.003008,0.000814,0.465908,0.000913,0.001868,0.010552,0.004728,0.001321,0.006615,0.024632},new[]{36.584,67.512,55.799,52.645,56.671,1.729,35.059,29.404,34.171,33.102,37.934,58.728,78.357,17.474,59.012,10.739}),64.57043),"texture density, few large and many small triangles");
  Check(equal(dense(new[]{0.002601,0.010505,2.614984,0.001023,0.186205,0.194788,0.004997,0.002632,0.001328,0.020818,0.324807,0.001459,0.010709,0.000535,0.209697,0.597634,0.188842,0.013795},new[]{29.155,15.868,52.509,87.827,65.891,46.151,68.041,21.532,73.098,62.253,60.67,71.111,78.872,60.974,65.886,81.158,6.51,23.4}),70.32808),"texture density, eighteen triangles");
  Check(equal(dense(new[]{8.068,2.377,5.37,5.63,8.96,1.609,4.73,2.947,3.415,3.627},new[]{65.57,72.332,40.516,60.222,3.581,41.673,46.113,77.728,16.904,32.83}),56.2012329),"texture density, far below the usual size does not count");
  density.Mesh(2);density.World(.8f,0,0,.8f,0,.0505f);density.World(.5f,0,0,0,0,.5f);density.Ready();density.Begin();density.Texture(.1f);density.Texture(0);Check(density.End()==TextureDensity.None,"a corner below five degrees and a triangle without texture do not count");density.Begin();density.Texture(.1f);density.Texture(.25f);Check(equal(density.End(),.5),"the other triangle counts");density.Mesh(0);density.Ready();density.Begin();Check(density.End()==TextureDensity.None,"no triangles");
  // Meshes per picture follow the measured time.
  var pacer=new UploadPacer();Func<long,double> cost=b=>.1+b/1024.0*.01;Func<double,long,int> picture=(budget,size)=>{pacer.Begin(budget);int n=0;while(n<500&&pacer.Next(size)){pacer.Done(size,cost(size));n++;}return n;};for(int i=0;i<40;i++)picture(2,1024*(1+i%7*20));
  Check(Math.Abs(pacer.Expected(51200)-cost(51200))<.02,"cost is learnt: "+pacer.Expected(51200));int small=picture(2,10240),large=picture(2,102400);Check(small==10&&large==1,"as many as fit: "+small+" small, "+large+" large");Check(picture(0,1024000)==1,"one always passes");pacer.Begin(1);pacer.Also(5);Check(pacer.Next(1),"even after other work");pacer.Done(1,.1);Check(!pacer.Next(1),"but no second one");for(int i=0;i<400;i++){pacer.Begin(1);pacer.Next(1024);pacer.Done(1024,.5);}Check(Math.Abs(pacer.Expected(1024)-.5)<.05,"a slower computer is noticed");
  // One survey of a column against the three single questions.
  var source=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141,-512,-512,512,512,"natural-v1",24,new WorldgenOptions(""))),true);int differ=0;for(int i=0;i<1500;i++){long x=random.Next(-1500,2500),z=random.Next(-2500,1500);var one=SurfaceSurvey.At(source,x,z);if(!one.Ground.Equals(source.Sample(x,z))||source.Hydrology!=null&&!one.Water.Equals(source.Hydrology.Sample(x,z))||source.Hydrology!=null&&!one.Road.Equals(source.RegionalRoads.Sample(x,z)))differ++;}Check(differ==0,"one survey equals three: "+differ+" differ");
 }
 static WorldStoreDecision Look(string dir,string world="stability",bool saved=false,bool broken=false){return WorldStoreGuard.Inspect(dir,world,new[]{new KeyValuePair<string,Func<bool>>("saved-chunks",()=>{if(broken)throw new IOException("unreadable");return saved;})});}
 static SqliteWorldPersistence OpenStore(WorldStoreDecision d,Action afterCreate=null){return WorldStoreGuard.Open(d,create=>{var s=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+d.Database+";Pooling=False;FailIfMissing="+!create),Config(),"stability-1",create);if(afterCreate!=null)try{afterCreate();}catch{s.Dispose();throw;}return s;});}
 static string[] Names(string dir){return Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(n=>n,StringComparer.Ordinal).ToArray();}
 /// <summary>A lost database is never replaced silently.</summary>
 static void WorldFiles()
 {
  var row=new WorldRegion(new RegionCoordinate(1,1),42,"stability-1",new byte[]{1,2,3});Action<string> save=d=>{using(var s=OpenStore(Look(d)))s.SaveAsync(row).Wait();};Func<string,bool> has=d=>{using(var s=OpenStore(Look(d)))return s.LoadAsync(row.Coordinate).Result!=null;};
  // New world without a database, then an ordinary restart.
  string dir=Dir("store-new");var d0=Look(dir);Check(d0.State==WorldStoreState.New&&d0.MayCreate&&Names(dir).Length==0,"new world; looking changes nothing");save(dir);Check(Look(dir).State==WorldStoreState.Existing&&!Look(dir).MayCreate&&has(dir),"existing world with its database");
  // The database is gone: refused every time, nothing appears, nothing changes.
  string backup=Path.Combine(temp,"backup.sqlite"),database=Path.Combine(dir,"world.sqlite");SqliteConnection.ClearAllPools();File.Move(database,backup);var before=Names(dir);string journal=File.ReadAllText(Path.Combine(dir,"world.state"));
  for(int i=0;i<3;i++){var d=Look(dir);Check(d.State==WorldStoreState.Missing&&!d.MayOpen,"missing database is recognised, start "+i);var e=Throws<WorldStoreException>(()=>OpenStore(d),"and refused");Check(e!=null&&e.Message.Contains("stability")&&e.Message.Contains(WorldStoreGuard.Order("stability"))&&e.Message.Contains("backup"),"message names the world, the backup and the order");Check(Names(dir).SequenceEqual(before)&&File.ReadAllText(Path.Combine(dir,"world.state"))==journal,"files unchanged");}
  // A server start with it: the session fails, the health state is critical, IWE writes nothing more.
  var health=new ServerHealth((l,e)=>{},ServerHealth.ProcessClock);ServerHealth.Install(health);health.BeginWorld("stability","p","s");var lost=Look(dir);var session=new ServerWorldSession(Config(),()=>OpenStore(lost),new Log(),l=>{});try{session.StartAsync().Wait();Check(false,"session must not start");}catch(AggregateException e){health.Report(FaultScope.Critical,new FaultContext("SESSION_START_FAILED"),e);}Wait(session.StopAsync());
  Check(!health.WritesAllowed&&!File.Exists(database),"writes blocked, no replacement");var pois=new PoiSpatialIndex(Dir("store-pois"),"id");Throws<PersistenceFault>(()=>pois.Put(new GlobalPoiRecord{Id="p",Prefab="h",X=1,Z=1,Y=60,Width=5,Height=5,Depth=5}),"place records blocked");Throws<PersistenceFault>(()=>new StaticRevisionIndex(Dir("store-rev"),"id").Changed(new ChunkCoordinate(1,1),true),"revisions blocked");health.BeginWorld("stability","p","s2");
  // Backup restored.
  File.Copy(backup,database);Check(has(dir),"restored backup opens with its data");
  // Order of the operator: exact text only, used once, and not while leftovers of the lost database lie there.
  File.Delete(database);string order=Path.Combine(dir,WorldStoreGuard.OrderName);File.WriteAllText(order,WorldStoreGuard.Order("another"));Check(!Look(dir).MayOpen,"order for another world");File.WriteAllText(order,WorldStoreGuard.Order("stability")+"\n");File.WriteAllText(database+"-wal","x");Check(!Look(dir).MayOpen,"leftover log must be moved away first");File.Delete(database+"-wal");
  var ordered=Look(dir);Check(ordered.Authorized&&ordered.State==WorldStoreState.Missing,"written order");using(OpenStore(ordered)){}Check(!File.Exists(order)&&Names(dir).Any(n=>n.StartsWith(WorldStoreGuard.OrderName+".used-"))&&!has(dir),"order used up, empty database");SqliteConnection.ClearAllPools();File.Delete(database);Check(!Look(dir).MayOpen,"it does not act a second time");
  // Worlds from before the journal.
  dir=Dir("store-legacy");database=Path.Combine(dir,"world.sqlite");using(var s=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+database+";Pooling=False"),Config(),"stability-1"))s.SaveAsync(row).Wait();WorldRuntimeHistory.Note(Path.Combine(dir,"game-versions.log"),"3.4.0 b10","aa","x");Check(Look(dir,saved:true).State==WorldStoreState.Existing&&has(dir)&&File.ReadAllText(Path.Combine(dir,"world.state")).Contains("\nready\n"),"opens as before and gets its journal");
  dir=Dir("store-legacy-lost");WorldRuntimeHistory.Note(Path.Combine(dir,"game-versions.log"),"3.4.0 b10","aa","x");Check(Look(dir).State==WorldStoreState.Missing,"run history without database");dir=Dir("store-legacy-chunks");Check(Look(dir,saved:true).State==WorldStoreState.Missing,"saved chunks without database");
  // Not decidable is not new.
  dir=Dir("store-unclear");Check(Look(dir,broken:true).State==WorldStoreState.Unclear&&!Look(dir,broken:true).MayOpen,"unreadable place");File.WriteAllText(Path.Combine(dir,"world.state"),"IWE-WORLD-STATE-1\nrea");Check(Look(dir).State==WorldStoreState.Unclear,"damaged journal");File.WriteAllText(Path.Combine(dir,"world.state"),"IWE-WORLD-STATE-1\nready\nanother\nx\n");Check(Look(dir).State==WorldStoreState.Unclear,"journal of another world");File.Delete(Path.Combine(dir,"world.state"));File.WriteAllText(Path.Combine(dir,"game-versions.log"),"half a li");Check(Look(dir).State==WorldStoreState.Unclear,"damaged history");
  dir=Dir("store-blank");File.WriteAllText(Path.Combine(dir,"world.sqlite"),"");Check(Look(dir).State==WorldStoreState.Unclear,"empty file of unknown origin");Check(Look(dir,saved:true).State==WorldStoreState.Missing,"empty file in a known world");
  // A database without the world, in a world that exists: refused before anything is written.
  dir=Dir("store-tables");database=Path.Combine(dir,"world.sqlite");using(var c=new SqliteConnection("Data Source="+database+";Pooling=False")){c.Open();using(var q=c.CreateCommand()){q.CommandText="CREATE TABLE other (a)";q.ExecuteNonQuery();}}SqliteConnection.ClearAllPools();var bytes=Bytes(database);Throws<PersistenceFault>(()=>OpenStore(Look(dir)),"database without a world identity");Throws<PersistenceFault>(()=>SqliteWorldPersistence.Verify(()=>new SqliteConnection("Data Source="+database+";Pooling=False;FailIfMissing=True")),"found by the check before the world opens");Check(Bytes(database).SequenceEqual(bytes)&&!File.Exists(Path.Combine(dir,"world.state")),"left as it is");
  bytes=new byte[8192];new Random(5).NextBytes(bytes);File.WriteAllBytes(database,bytes);Throws<Exception>(()=>SqliteWorldPersistence.Verify(()=>new SqliteConnection("Data Source="+database+";Pooling=False;FailIfMissing=True")),"damaged file");Throws<Exception>(()=>OpenStore(Look(dir)),"damaged database is not opened");Check(Bytes(database).SequenceEqual(bytes),"and not replaced");
  // First start interrupted at each step; the native game may already have saved chunks.
  dir=Dir("store-abort");WorldStoreGuard.Begin(Look(dir));Check(Look(dir,saved:true).State==WorldStoreState.Creating,"journal written, database not yet");File.WriteAllText(Path.Combine(dir,"world.sqlite"),"");Check(Look(dir,saved:true).State==WorldStoreState.Creating,"empty file of the interrupted start");Throws<IOException>(()=>OpenStore(Look(dir),()=>{throw new IOException("injected");}),"first start fails after the tables");Check(Look(dir,saved:true).State==WorldStoreState.Creating,"still incomplete");for(int i=0;i<3;i++)Throws<IOException>(()=>OpenStore(Look(dir),()=>{throw new IOException("injected");}),"repeated failing start");save(dir);Check(has(dir)&&Look(dir).State==WorldStoreState.Existing,"completed by a later start");
  // The process dies between transaction and checkpoint: SQLite completes from its log, also through the early check.
  dir=Dir("store-wal");save(dir);database=Path.Combine(dir,"world.sqlite");string copy=Dir("store-wal-copy");using(var s=OpenStore(Look(dir))){s.SaveAsync(new WorldRegion(new RegionCoordinate(7,7),42,"stability-1",new byte[]{9})).Wait();foreach(string f in Directory.GetFiles(dir))File.Copy(f,Path.Combine(copy,Path.GetFileName(f)));}
  Check(File.Exists(Path.Combine(copy,"world.sqlite-wal"))&&new FileInfo(Path.Combine(copy,"world.sqlite-wal")).Length>0,"log present");SqliteWorldPersistence.Verify(()=>new SqliteConnection("Data Source="+Path.Combine(copy,"world.sqlite")+";Pooling=False;FailIfMissing=True"));using(var s=OpenStore(Look(copy)))Check(s.LoadAsync(new RegionCoordinate(7,7)).Result!=null&&s.LoadAsync(row.Coordinate).Result!=null,"committed data from the log is there");
  dir=Dir("store-wal-only");File.Copy(Path.Combine(copy,"world.sqlite"),Path.Combine(dir,"world.sqlite-wal"));Check(Look(dir).State==WorldStoreState.Missing&&!Look(dir).MayOpen,"log without its database");
 }
 /// <summary>The engine as IWE sees it: it holds a lock of its own, calls back and takes its time.</summary>
 sealed class Engine
 {
  public readonly object Lock=new object();public readonly Dictionary<string,int> Added=new Dictionary<string,int>();public int Delay,Overlap,PeakOverlap;public Action<string> Callback;public Func<string,bool> Bad=id=>false;
  public PlaceEntry<object,string> Add(string id){int n=Interlocked.Increment(ref Overlap);lock(Added)PeakOverlap=Math.Max(PeakOverlap,n);try{if(Delay>0)Thread.Sleep(Delay);var c=Callback;if(c!=null)c(id);lock(Lock){if(Bad(id))throw new InvalidDataException("prefab "+id);int k;Added.TryGetValue(id,out k);Added[id]=k+1;}return new PlaceEntry<object,string>(new object(),id);}finally{Interlocked.Decrement(ref Overlap);}}
  public void Remove(object o){}
 }
 static void NativeCalls()
 {
  var faults=new List<string>();var engine=new Engine();var lane=new NativeLane(400);var places=new PlaceRegistry<object,string>(lane,64,(e,id)=>{lock(faults)faults.Add(id);});int world=places.Open();
  // Eight generator threads ask for the same places.
  engine.Delay=1;var tasks=Enumerable.Range(0,8).Select(t=>Task.Run(()=>{var r=new Random(t);for(int i=0;i<200;i++){string id="p"+r.Next(40);object o=null;for(int k=0;k<20&&o==null;k++)try{o=places.Register(world,id,()=>engine.Add(id),engine.Remove);}catch(TimeoutException){}Check(o!=null&&ReferenceEquals(o,places.Find(id)),"same object for everybody");places.View();}})).ToArray();Check(Task.WaitAll(tasks,60000),"no deadlock");
  Check(places.Count==40&&engine.Added.Values.All(n=>n==1)&&engine.PeakOverlap==1,"each place entered once, one native change at a time");Check(places.View().Distinct().Count()==40,"public list without duplicates");
  // The game calls back into IWE during the call: reading works, also from another thread, and a second change is refused.
  engine.Delay=0;bool read=false,other=false,refused=false;engine.Callback=id=>{read=places.Find("p1")!=null&&places.View().Length==40;other=Task.Run(()=>places.Find("p2")!=null&&places.Known("p3")).Wait(2000);try{places.Register(world,"inner",()=>engine.Add("inner"),engine.Remove);}catch(TimeoutException){refused=true;}};places.Register(world,"outer",()=>engine.Add("outer"),engine.Remove);engine.Callback=null;Check(read&&other&&refused&&places.Find("outer")!=null&&places.Find("inner")==null,"callback reads, does not nest");
  // Opposite order: one thread holds the game's lock and wants a place, the other registers and needs that lock.
  var inside=new ManualResetEventSlim();engine.Callback=id=>{if(id=="a"){inside.Set();Thread.Sleep(50);}};var clock=System.Diagnostics.Stopwatch.StartNew();int gaveUp=0;object got=null;
  var holder=Task.Run(()=>{lock(engine.Lock){inside.Wait();for(int i=0;i<1;i++)try{places.Register(world,"b",()=>engine.Add("b"),engine.Remove);}catch(TimeoutException){gaveUp++;}}for(int i=0;i<20&&got==null;i++)try{got=places.Register(world,"b",()=>engine.Add("b"),engine.Remove);}catch(TimeoutException){}});var registrar=Task.Run(()=>places.Register(world,"a",()=>engine.Add("a"),engine.Remove));
  Check(Task.WaitAll(new[]{holder,registrar},10000),"opposite lock order ends");Check(gaveUp==1&&got!=null&&registrar.Result!=null&&places.Find("a")!=null&&engine.Added["a"]==1&&engine.Added["b"]==1,"both places exist afterwards, after "+clock.ElapsedMilliseconds+" ms");engine.Callback=null;
  // One faulty place.
  engine.Bad=id=>id=="bad";foreach(string id in new[]{"x","bad","y"})try{places.Register(world,id,()=>engine.Add(id),engine.Remove);}catch(InvalidDataException){lock(faults)faults.Add("caught-"+id);}Check(places.Find("x")!=null&&places.Find("y")!=null&&places.Find("bad")==null&&faults.SequenceEqual(new[]{"caught-bad"}),"others are registered");engine.Bad=id=>false;Check(places.Register(world,"bad",()=>engine.Add("bad"),engine.Remove)!=null,"and it can be repeated");
  // Full table: the longest unused place goes; a failing removal is reported and loses nothing else.
  for(int i=0;i<100;i++){string id="n"+i;places.Register(world,id,()=>engine.Add(id),o=>{throw new InvalidOperationException("injected");});}Check(places.Count==64&&places.Find("n99")!=null&&places.Find("p1")==null&&faults.Count>1,"bounded");
  // Places a quest may point to stay, however many others follow; the table is bounded all the same.
  {var gone=new HashSet<string>();var names=new Dictionary<object,string>();var table=new PlaceRegistry<object,string>(new NativeLane(400),64,(e,id)=>{},32);int w=table.Open();Action<string> add=id=>table.Register(w,id,()=>{var o=new object();names[o]=id;return new PlaceEntry<object,string>(o,id);},o=>gone.Add(names[o]));
   Check(!table.Hold("q0"),"unknown place cannot be held");for(int i=0;i<20;i++){add("q"+i);Check(table.Hold("q"+i),"held");}for(int i=0;i<5000;i++)add("r"+i);Check(Enumerable.Range(0,20).All(i=>table.Find("q"+i)!=null)&&!gone.Any(g=>g[0]=='q')&&table.Count==84&&table.Held==20&&table.Released==0,"quest places outlive 5000 others: "+table.Count);
   for(int i=20;i<200;i++){add("q"+i);table.Hold("q"+i);table.Known("q3");}Check(table.Held==32&&table.Count<=96&&table.Released==168&&table.Find("q3")!=null&&table.Find("q199")!=null,"hold limit releases the longest unused: held="+table.Held+" count="+table.Count+" released="+table.Released);for(int i=0;i<100;i++)add("s"+i);Check(table.Count<=96&&table.Find("q3")!=null&&table.Find("q21")==null,"released places are ordinary ones");table.Open();Check(table.Count==0&&table.Held==0,"new world without holds");}
  {var a=new RecentTraders("p1");Check(a.Near(5,-7)&&!a.Near(5,-7),"known trader is not written again");for(int i=0;i<40;i++)a.Near(i*4096L,i);a.Near(39*4096L-4096,38);var b=new RecentTraders("p1");Check(b.Read(a.Text())&&b.Rows.Length==RecentTraders.Limit&&b.Rows.SequenceEqual(a.Rows)&&b.Rows[0].Value==38,"newest first after a restart");Check(!new RecentTraders("p2").Read(a.Text()),"other world");foreach(string bad in new[]{"","x",a.Text().Substring(0,a.Text().Length-1),a.Text()+"1\n","IWE-QUEST-TRADERS-1\np1\n1,b\n"})Check(!b.Read(bad)&&b.Rows.Length==RecentTraders.Limit,"damaged list changes nothing");}
  // The world ends, or changes, while the engine works.
  var hold=new ManualResetEventSlim();var started=new ManualResetEventSlim();engine.Callback=id=>{started.Set();hold.Wait();};var late=Task.Run(()=>places.Register(world,"late",()=>engine.Add("late"),engine.Remove));started.Wait();clock.Restart();places.Close();int next=places.Open();Check(clock.ElapsedMilliseconds<200,"end of a world does not wait for the engine");hold.Set();Check(late.Result==null&&places.Count==0&&places.Stale==1,"late result of the old world is dropped");engine.Callback=null;Check(places.Register(world,"old",()=>engine.Add("old"),engine.Remove)==null&&places.Register(next,"late",()=>engine.Add("late"),engine.Remove)!=null&&places.Count==1,"old number has no effect, new world works");
  // Reading an object the engine may replace.
  object current=new object();int reads=0;string text;Check(SnapshotRead.Try(()=>current,o=>{if(reads++==0)current=new object();return "ok";},out text)&&reads==2,"replaced once: read again");reads=0;Check(!SnapshotRead.Try(()=>current,o=>{reads++;current=new object();return "ok";},out text)&&text==null&&reads==2,"always replaced: no result");Check(!SnapshotRead.Try(()=>(object)null,o=>"x",out text),"nothing there");reads=0;Check(SnapshotRead.Try(()=>current,o=>{if(reads++==0){current=new object();throw new NullReferenceException();}return "ok";},out text),"failure of a recycled object is not an error");Throws<InvalidDataException>(()=>SnapshotRead.Try<object,string>(()=>current,o=>{throw new InvalidDataException();},out text),"failure of the valid one is");
  long revision=1;Check(SnapshotRead.Versioned(()=>revision,r=>{if(r==1)revision=2;return "r"+r;})=="r2"&&SnapshotRead.Versioned(()=>revision,r=>{revision++;return "x";})==null,"result of an older revision is not published");
  // Reads and saves of chunks in parallel: writer changes data and counts, readers never combine an old copy with a new number.
  var chunk=new int[]{0};revision=0;object store=new object();bool stop=false;int accepted=0,mixed=0;var writer=Task.Run(()=>{for(int i=1;i<=3000;i++){lock(store)chunk=new[]{i};Interlocked.Increment(ref revision);if(i%50==0)Thread.Yield();}Volatile.Write(ref stop,true);});
  var readers=Enumerable.Range(0,4).Select(_=>Task.Run(()=>{do{long number=-1;var value=SnapshotRead.Versioned(()=>Interlocked.Read(ref revision),r=>{number=r;int[] copy;return SnapshotRead.Try(()=>{lock(store)return chunk;},c=>new[]{c[0]},out copy)?copy:null;});if(value!=null){Interlocked.Increment(ref accepted);if(value[0]<number||value[0]>number+1)Interlocked.Increment(ref mixed);}}while(!Volatile.Read(ref stop));})).ToArray();Check(Task.WaitAll(readers.Concat(new[]{writer}).ToArray(),30000)&&accepted>0&&mixed==0,"consistent copies: accepted="+accepted+" mixed="+mixed);
 }
 /// <summary>The process dies while it writes. What it had confirmed must still be there.</summary>
 static void Kill()
 {
  string dir=Dir("kill");var random=new Random(11);string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;int rounds=0;long confirmed=0;
  for(int round=0;round<8;round++)
  {
   var info=new System.Diagnostics.ProcessStartInfo("mono","\""+exe+"\" victim \""+dir+"\""){UseShellExecute=false,RedirectStandardOutput=true};long last=0;
   using(var p=System.Diagnostics.Process.Start(info)){var reader=Task.Run(()=>{string line;long n;while((line=p.StandardOutput.ReadLine())!=null)if(line.EndsWith(".")&&long.TryParse(line.TrimEnd('.'),out n))Interlocked.Exchange(ref last,n);});var wait=System.Diagnostics.Stopwatch.StartNew();while(Interlocked.Read(ref last)==0&&wait.ElapsedMilliseconds<30000&&!p.HasExited)Thread.Sleep(5);Thread.Sleep(random.Next(20,400));Check(!p.HasExited,"writer still running");p.Kill();p.WaitForExit();reader.Wait(5000);}
   Check(last>confirmed,"progress in round "+round+": "+last);confirmed=Math.Max(confirmed,last);rounds++;
   using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+Path.Combine(dir,"world.sqlite")+";Pooling=False"),Config(),"stability-1")){long stored=BitConverter.ToInt64(store.LoadAsync(new RegionCoordinate(0,0)).Result.GetPayload(),0);Check(stored>=confirmed&&stored<=confirmed+1,"database has "+stored+", confirmed "+confirmed);}
   long revision=new StaticRevisionIndex(Path.Combine(dir,"revisions"),"id").Revision(new ChunkCoordinate(1,1));Check(revision>=confirmed,"revision "+revision+", confirmed "+confirmed);var atomic=Bytes(Path.Combine(dir,"atomic.bin"));Check(atomic.Length==200000&&atomic.All(b=>b==atomic[0]),"file is never a mixture");Check(new PoiSpatialIndex(Path.Combine(dir,"pois"),"id").Verify()>0,"place identities readable");
  }
  AtomicFile.RemoveLeftovers(dir,TimeSpan.Zero);AtomicFile.RemoveLeftovers(Path.Combine(dir,"revisions"),TimeSpan.Zero);AtomicFile.RemoveLeftovers(Path.Combine(dir,"pois"),TimeSpan.Zero);Check(Leftovers(dir)==0,"remains of killed writes can be removed");Console.WriteLine("  killed "+rounds+" times, "+confirmed+" confirmed steps kept");
 }
 static int Victim(string dir)
 {
  using(var store=new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+Path.Combine(dir,"world.sqlite")+";Pooling=False"),Config(),"stability-1"))
  {
   var revisions=new StaticRevisionIndex(Path.Combine(dir,"revisions"),"id");var pois=new PoiSpatialIndex(Path.Combine(dir,"pois"),"id");var at=new RegionCoordinate(0,0);var row=store.LoadAsync(at).Result;long n=row==null?0:BitConverter.ToInt64(row.GetPayload(),0);
   while(true){n++;store.SaveAsync(new WorldRegion(at,42,"stability-1",BitConverter.GetBytes(n).Concat(new byte[100000]).ToArray())).Wait();while(revisions.Revision(new ChunkCoordinate(1,1))<n)revisions.Changed(new ChunkCoordinate(1,1),true);AtomicFile.Write(Path.Combine(dir,"atomic.bin"),Enumerable.Repeat((byte)n,200000).ToArray());pois.Put(new GlobalPoiRecord{Id="p"+n%500,Prefab="house",X=n%500,Z=5,Y=60,Width=10,Height=10,Depth=10,NativeId=(int)(n%500),Tier=(byte)(n/500%8)});Console.Out.Write(n+".\n");Console.Out.Flush();}
  }
 }
 static void Network()
 {
  var id=new CompatibilityIdentity(CompatibilityIdentity.TargetGameVersion,CompatibilityIdentity.CurrentModVersion,1,"natural-v1","world");byte[] good;using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,Encoding.UTF8,true))HandshakeCodec.Write(w,id,true);good=ms.ToArray();}
  Func<byte[],bool> read=b=>{bool response;using(var r=new BinaryReader(new MemoryStream(b)))try{HandshakeCodec.Read(r,out response);return true;}catch(EndOfStreamException){return false;}catch(InvalidDataException){return false;}catch(ArgumentException){return false;}};
  Check(read(good),"valid hello");for(int n=0;n<good.Length;n++)Check(!read(good.Take(n).ToArray()),"hello cut at "+n);var random=new Random(3);for(int i=0;i<5000;i++){var b=(byte[])good.Clone();for(int k=0;k<3;k++)b[random.Next(b.Length)]=(byte)random.Next(256);read(b);}checks++;
  var frame=new PlayableControlFrame(2,Guid.NewGuid(),1,1,3125,-3125,true);byte[] control;using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,Encoding.UTF8,true))frame.Write(w);control=ms.ToArray();}
  Func<byte[],bool> readControl=b=>{using(var r=new BinaryReader(new MemoryStream(b)))try{PlayableControlFrame.Read(r);return true;}catch(EndOfStreamException){return false;}catch(InvalidDataException){return false;}catch(ArgumentException){return false;}};
  Check(readControl(control),"valid control frame");for(int n=0;n<control.Length;n++)Check(!readControl(control.Take(n).ToArray()),"control frame cut at "+n);foreach(byte kind in new byte[]{0,77,255}){var b=(byte[])control.Clone();b[1]=kind;if(kind!=0)Check(!readControl(b),"unknown kind "+kind);b[0]=9;Check(!readControl(b),"unknown protocol");}for(int i=0;i<5000;i++){var b=(byte[])control.Clone();b[random.Next(b.Length)]=(byte)random.Next(256);readControl(b);}checks++;
  Throws<InvalidDataException>(()=>StaticBlockSnapshot.Decode(new byte[3*1024*1024],"id"),"oversized snapshot is refused before unpacking");
  var inbox=new HandshakeInbox(8);int accepted=0;for(int i=0;i<100;i++)if(inbox.Enqueue(id,false,i))accepted++;Check(accepted==8,"inbox bounded");Check(inbox.Drain((a,b,c)=>{},100)==8&&inbox.Enqueue(id,false,0),"usable afterwards");
  var lease=new InfiniteClientLease();var token=Guid.NewGuid();lease.Offer(token,1);int s=lease.RequestReady(1,1,1000);Check(!lease.Grant(Guid.NewGuid(),1,s,1,1,1100)&&!lease.Grant(token,2,s,1,1,1100)&&!lease.Grant(token,1,s+5,1,1,1100),"stale session, epoch or unknown request grants nothing");Check(lease.Grant(token,1,s,1,1,1100)&&!lease.Grant(token,1,s,1,1,1100),"valid answer counts once");lease.Clear();Check(!lease.Allows(16,16,1200),"nothing survives a world change");
  var registry=new GeneratorIdentityRegistry();registry.RegisterWorld("w","natural-v1");Throws<InvalidOperationException>(()=>registry.ResolveRequired("other"),"unknown world has no generator");
 }
 static AdvancedWorldGenerator World(){var o=new WorldgenOptions("cityDensity:0,villageFrequency:0,ruralDensity:0,wildernessDensity:0,roadConnectivity:0");return new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(7,-512,-512,512,512,"natural-v1",24,o)),true,o["cityDensity"],o.Regional());}
 static void Lod()
 {
  var world=World();string root=Dir("lod");var settings=new LodGraphicsSettings{Radius=1024,TileBudget=64};var store=new LodTileStore(root,"id",1L<<28);int bad=1;double now=0;int faults=0;
  Func<ProceduralTile,LodEditSet> edits=k=>{if(Volatile.Read(ref bad)!=0&&k.X==0&&k.Z==0){Interlocked.Increment(ref faults);throw new InvalidDataException("injected");}return LodEditSet.None;};
  // Game time passes only when the workers have delivered or have nothing to do. A slow or busy computer therefore changes how long the test
  // takes, not its result. A worker that delivers nothing for two minutes is the failure this test is looking for.
  Func<LodStreamer,long> delivered=s=>s.Stats.Previews+s.Stats.Completed+s.Stats.Meshed+s.Stats.Failed+s.Stats.EditRetries+s.Stats.Discarded+s.Stats.Cancelled;
  Action<LodStreamer,long,long,int> run=(s,x,z,frames)=>
  {
   var quiet=System.Diagnostics.Stopwatch.StartNew();
   for(int i=0;i<frames;)
   {
    long before=delivered(s);int jobs=s.Jobs;s.Update(x,z,now,3,1080,65);ProceduralTile key;LodTileMeshes m;while(s.TryUpload(out key,out m))s.Uploaded(key);s.DrainRemoved();
    if(delivered(s)!=before||s.Jobs!=jobs||s.Jobs==0||frames<10){quiet.Restart();now+=.05;i++;}else if(quiet.ElapsedMilliseconds>120000)throw new TimeoutException("no tile job has ended for two minutes");
    if(s.Settled)return;Thread.Sleep(s.Jobs==0?0:1);
   }
  };
  using(var streamer=new LodStreamer(world,store,settings,edits))
  {
   run(streamer,0,0,1200);int planned=streamer.Planned,shown=streamer.Shown.Count();Check(streamer.Stats.Failed>0&&streamer.Stats.LastFailure.Contains("InvalidDataException"),"failing tile is counted and named");Check(shown>=planned-2&&shown<planned+1&&faults<40,"the others are shown, retries are delayed: shown="+shown+"/"+planned+" faults="+faults);
   bad=0;now+=60;run(streamer,0,0,1200);Check(streamer.Settled,"complete after the cause is gone");
   for(int i=0;i<30;i++)run(streamer,(i%2==0?1:-1)*100000L,i*7000L,2);Check(streamer.Jobs<=5&&streamer.Stats.PeakJobs<=5,"workers bounded during teleports");Check(streamer.Stats.Cancelled+streamer.Stats.Discarded>0,"left places are cancelled");
   run(streamer,0,0,1500);Check(streamer.Settled&&streamer.Stats.MemoryHits+streamer.Stats.DiskHits>0,"works again at the start, from the cache");
  }
  var files=Directory.GetFiles(root,"*.lod10");Check(files.Length>0,"tiles on disk");foreach(string f in files.Take(3))Corrupt(f);var reopened=new LodTileStore(root,"id",1L<<28);using(var streamer=new LodStreamer(world,reopened,settings,k=>LodEditSet.None)){run(streamer,0,0,1500);Check(streamer.Settled,"damaged tiles are computed again");}
  var other=new LodTileStore(root,"another generator",1L<<28);var tile=LodTileBuilder.Build(world,new ProceduralTile(0,0,1),LodTileStage.Complete,16,1,CancellationToken.None);Check(other.Read(tile.Key,tile.Cells,tile.Forest.Share)==null,"tiles of another generator are not used");tile.Heights[5]=float.NaN;Check(!other.Write(tile)&&other.WriteFailures==1,"invalid heights are never stored");
  using(var cancel=new CancellationTokenSource()){cancel.Cancel();Throws<OperationCanceledException>(()=>LodTileBuilder.Build(world,new ProceduralTile(3,3,2),LodTileStage.Complete,32,1,cancel.Token),"cancelled job stops");}
 }
 static void DiskLimit()
 {
  // Run with a file size limit: the kernel refuses the write in the middle, as a full disk does.
  string dir=Dir("limit"),file=Path.Combine(dir,"a.bin");AtomicFile.Write(file,new byte[]{1,2,3});Throws<IOException>(()=>AtomicFile.Write(file,new byte[4*1024*1024]),"kernel refuses the write");Check(Bytes(file).Length==3&&Leftovers(dir)==0,"previous content survives");AtomicFile.Write(file,new byte[]{4});Check(Bytes(file).Length==1,"later writes work");
 }
 static void ClassicSystem()
 {
  const string id="0f0e0d0c-1111-2222-3333-444455556666";string root=Dir("equipment"),mode=Path.Combine(root,WorldEquipment.ModeFile),closed=Path.Combine(root,WorldEquipment.MaintenanceFile);
  Check(WorldEquipment.Read(root,id)==EquipmentMode.Modern&&WorldEquipment.StartProblem(root,id)==null,"world without a choice is modern");File.WriteAllText(mode,WorldEquipment.Text(id,EquipmentMode.Modern));Check(WorldEquipment.StartProblem(root,id)==null,"modern world starts");
  File.WriteAllText(closed,"{");Check(WorldEquipment.StartProblem(root,id)!=null,"maintenance keeps the world closed");File.Delete(closed);string good=WorldEquipment.Text(id,EquipmentMode.Classic,"2026-01-01T00:00:00Z");File.WriteAllText(mode,good);Check(WorldEquipment.Read(root,id)==EquipmentMode.Classic&&WorldEquipment.StartProblem(root,id)!=null,"classic world is refused without a module");
  string module=Path.Combine(root,"runtime/Mods",WorldEquipment.Module),settings=Path.Combine(module,"Config/items.xml"),seal=Path.Combine(module,WorldEquipment.SealFile);Directory.CreateDirectory(Path.GetDirectoryName(settings));File.WriteAllText(settings,"<iwe/>");Check(WorldEquipment.StartProblem(root,id)!=null,"module without a seal");File.WriteAllText(seal,WorldEquipment.Seal(module));Check(WorldEquipment.StartProblem(root,id)==null,"classic world with its module starts");
  File.WriteAllText(settings,"<iwe> </iwe>");Check(WorldEquipment.StartProblem(root,id)!=null,"changed module");File.WriteAllText(settings,"<iwe/>");File.WriteAllText(Path.Combine(module,"extra.xml"),"");Check(WorldEquipment.StartProblem(root,id)!=null,"added file");File.Delete(Path.Combine(module,"extra.xml"));
  File.WriteAllText(mode,WorldEquipment.Text(id,EquipmentMode.Modern));Check(WorldEquipment.StartProblem(root,id)!=null,"modern world with the classic module");Directory.Delete(module,true);Check(WorldEquipment.StartProblem(root,id)==null,"modern world without it");
  // The dashboard writes this file in Python. Both must agree byte for byte.
  Check(good.EndsWith("sha256=72809c7d6876d6081ea738269da78b2c28c318d01626ce6528541391fbfe1a33\n"),"same file as the dashboard writes");foreach(string bad in new[]{"",good.Replace("classic\n","modern\n"),good.Replace(id,"other"),good+" "}){File.WriteAllText(mode,bad);Throws<InvalidDataException>(()=>WorldEquipment.Read(root,id),"damaged choice is not guessed");Check(WorldEquipment.StartProblem(root,id)!=null,"damaged choice keeps the world closed");}
  var items=ClassicCatalogue.Items;Check(items.Count==37&&items.Values.Count(i=>i.Weight!=ClassicWeight.None)==30&&items.Keys.All(k=>k.StartsWith("iweClassic")),"six sets of five and seven clothes");var iron=items["iweClassicIronHelmet"];Check(Math.Abs(iron.At(1).Armor-7.3)<1e-9&&Math.Abs(iron.At(6).Armor-14)<1e-9&&iron.At(6).Durability==400&&iron.Needs("forgedIron",6)==52&&iron.Needs("sewingKit",4)==1&&iron.Needs("gold",1)==0,"values of the source at both ends");
  foreach(var i in items.Values)for(int q=2;q<=6;q++)Check(i.At(q).Armor>=i.At(q-1).Armor&&i.At(q).Durability>=i.At(q-1).Durability,"better quality is never worse");
  var body=new ClassicLoadout();ClassicPiece? old;string why;foreach(string k in new[]{"SteelHelmet","SteelChest","SteelGloves","SteelLegs","SteelBoots","PufferCoat","SkiGoggles","PlantFiberShirt"}){var p=new ClassicPiece("iweClassic"+k,6,0);Check(body.Wear(p.Item.Slot,p,false,out old,out why)&&old==null,"armour and clothing together: "+k);}var t=body.Total();Check(Math.Abs(t.Armor-80)<1e-9&&Math.Abs(t.Mobility+30)<1e-9&&Math.Abs(t.Cold-28.5)<1e-9&&t.Waterproof<=1,"sum of a full set");
  var hat=new ClassicPiece("iweClassicCowboyHat",3,0);Check(!body.Wear(ClassicSlot.Feet,hat,true,out old,out why)&&why=="wrong-slot","wrong place");Check(!body.Wear(ClassicSlot.Head,hat,false,out old,out why)&&why=="no-room"&&body[ClassicSlot.Head].Value.Id=="iweClassicSteelHelmet","full backpack loses nothing");Check(body.Wear(ClassicSlot.Head,hat,true,out old,out why)&&old.Value.Id=="iweClassicSteelHelmet","exchange returns the old piece");
  Check(!body.TakeOff(ClassicSlot.Head,false,out old)&&body[ClassicSlot.Head]!=null&&body.TakeOff(ClassicSlot.Head,true,out old)&&!body.TakeOff(ClassicSlot.Head,true,out old),"taken off once");foreach(var p in new[]{new ClassicPiece("armorSteelHelmet",1,0),new ClassicPiece("iweClassicIronBoots",7,0),new ClassicPiece("iweClassicIronBoots",1,201),new ClassicPiece(null,1,0)})Check(!body.Wear(ClassicSlot.Feet,p,true,out old,out why)&&why=="unknown-or-damaged","invalid piece");
  var worn=new ClassicLoadout();worn.Wear(ClassicSlot.Feet,new ClassicPiece("iweClassicIronBoots",1,200),true,out old,out why);Check(worn.Total().Armor==0&&worn.Total().Noise==20,"worn-out piece does not protect");
 }
 static int Main(string[] a)
 {
  if(a[0]=="victim")return Victim(a[1]);temp=Path.Combine(Path.GetTempPath(),"iwe-stability-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);int unobserved=0;TaskScheduler.UnobservedTaskException+=(s,e)=>Interlocked.Increment(ref unobserved);
  var parts=new Dictionary<string,Action>{{"faults",Faults},{"ledger",Ledger},{"teleport",Teleport},{"regions",Regions},{"files",Files},{"database",Database},{"network",Network},{"lod",Lod},{"equipment",ClassicSystem},{"disklimit",DiskLimit},{"runtime",Runtime},{"kill",Kill},{"store",WorldFiles},{"native",NativeCalls},{"caches",Caches}};
  try{parts[a[0]]();GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Check(unobserved==0,"unobserved task errors: "+unobserved);}
  catch(Exception e){failures++;Console.WriteLine("  FAIL "+a[0]+" aborted: "+e);}
  finally{Directory.Delete(temp,true);}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" stability "+a[0]+" checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
