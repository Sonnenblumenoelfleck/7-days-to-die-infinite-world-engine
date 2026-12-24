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
  Action<LodStreamer,long,long,int> run=(s,x,z,frames)=>{for(int i=0;i<frames;i++){s.Update(x,z,now,3,1080,65);ProceduralTile key;LodTileMeshes m;while(s.TryUpload(out key,out m))s.Uploaded(key);s.DrainRemoved();now+=.05;Thread.Sleep(5);if(s.Settled)break;}};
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
 static int Main(string[] a)
 {
  temp=Path.Combine(Path.GetTempPath(),"iwe-stability-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);int unobserved=0;TaskScheduler.UnobservedTaskException+=(s,e)=>Interlocked.Increment(ref unobserved);
  var parts=new Dictionary<string,Action>{{"faults",Faults},{"ledger",Ledger},{"teleport",Teleport},{"regions",Regions},{"files",Files},{"database",Database},{"network",Network},{"lod",Lod},{"disklimit",DiskLimit}};
  try{parts[a[0]]();GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Check(unobserved==0,"unobserved task errors: "+unobserved);}
  catch(Exception e){failures++;Console.WriteLine("  FAIL "+a[0]+" aborted: "+e);}
  finally{Directory.Delete(temp,true);}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" stability "+a[0]+" checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
