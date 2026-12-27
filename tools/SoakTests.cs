using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Hosting;
using InfiniteWorld.Persistence;
using Mono.Data.Sqlite;
/// <summary>
/// Long run of the real IWE server and client classes with simulated players. The game is absent: "loaded" means that the test has computed the
/// chunk's columns with the real generator, and a message is bytes in memory. Results describe IWE's own logic, not the performance of a server.
///   soak SECONDS SEED PLAYERS    actions repeat with the seed; thread timing does not
///   scale SEED                   cost of one server pulse with 2 to 64 players
/// </summary>
static class SoakTests
{
 static int failures;static long checks;static readonly object output=new object();
 static void Check(bool ok,string what){Interlocked.Increment(ref checks);if(ok)return;if(Interlocked.Increment(ref failures)<=40)lock(output)Console.WriteLine("  FAIL "+what);}
 static string N(double v){return v.ToString("0.##",CultureInfo.InvariantCulture);}
 static long Status(string field){foreach(string l in File.ReadAllLines("/proc/self/status"))if(l.StartsWith(field+":",StringComparison.Ordinal))return long.Parse(l.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries)[1],CultureInfo.InvariantCulture);return 0;}
 static int OpenFiles(){return Directory.GetFileSystemEntries("/proc/self/fd").Length;}
 static long Settle(){for(int i=0;i<3;i++){GC.Collect();GC.WaitForPendingFinalizers();}return GC.GetTotalMemory(true);}
 sealed class Log:IWorldLog{public long Errors;public string Last="none";public void Error(string m,Exception e){Interlocked.Increment(ref Errors);Last=m;}}
 /// <summary>The real SQLite store. Now and then the disk "fails".</summary>
 sealed class Shaky:IWorldPersistenceProvider,IDisposable
 {
  private readonly SqliteWorldPersistence inner;private int n;public static volatile bool Storm;public static long Injected;public Shaky(SqliteWorldPersistence s){inner=s;}
  private void Fault(){if(Storm&&Interlocked.Increment(ref n)%5==0){Interlocked.Increment(ref Injected);throw new IOException("injected storage failure");}}
  public Task<WorldRegion> LoadAsync(RegionCoordinate c){Fault();return inner.LoadAsync(c);}public Task SaveAsync(WorldRegion r){Fault();return inner.SaveAsync(r);}public void Dispose(){inner.Dispose();}
 }
 sealed class Client
 {
  public string Id;public Guid Token;public long X,Z;public int Kind,HeadingX,HeadingZ;public bool Online;public readonly InfiniteClientLease Lease=new InfiniteClientLease();public long Admitted,Sent;public int Offline;
 }
 static AdvancedWorldGenerator World(long seed){return new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,"natural-v1",24,new WorldgenOptions(""))),true);}

 static void Soak(int seconds,int seed,int count)
 {
  string root=Path.Combine(Path.GetTempPath(),"iwe-soak-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);var random=new Random(seed);var total=Stopwatch.StartNew();
  try
  {
   var log=new Log();long faults=0;var health=new ServerHealth((l,e)=>Interlocked.Increment(ref faults),ServerHealth.ProcessClock);ServerHealth.Install(health);var source=World(seed);var config=new WorldConfiguration("soak",seed,maxResidentRegions:256);string database=Path.Combine(root,"world.sqlite");
   Func<ServerWorldSession> open=()=>new ServerWorldSession(config,()=>new Shaky(new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+database+";Pooling=False"),config,"fixture-v1")),log,_=>{});
   long now=0;Func<long> clock=()=>Interlocked.Read(ref now);var clients=Enumerable.Range(0,count).Select(i=>new Client{Id="p"+i,Kind=i%4,X=random.Next(-20000,20000),Z=random.Next(-20000,20000)}).ToArray();
   var revisions=new Dictionary<ChunkCoordinate,long>();long chunks=0,edits=0,teleports=0,rejoins=0,restarts=0,messages=0,refused=0,snapshots=0,lost=0,peakQueue=0,peakLedger=0,peakInbox=0,peakRegions=0,quarantined=0;double slowest=0;long ticks=0;
   int filesAtStart=OpenFiles();long heapAtStart=Settle();var heaps=new List<long>();Func<ChunkCoordinate,bool> broken=c=>(unchecked(c.X*31+c.Z*17)%211+211)%211==0;
   LodStreamer lod=new LodStreamer(source,new LodTileStore(Path.Combine(root,"lod"),"soak",1L<<27),new LodGraphicsSettings{Radius=1024,TileBudget=64,CacheTiles=32},k=>LodEditSet.None);
   Console.WriteLine("seconds players chunks queue ledger regions quarantined heapMB rssMB files threads lodTiles faults");
   for(int part=0;part<4;part++)
   {
    // One life of the server.
    health.BeginWorld("soak","natural-v1",part.ToString(CultureInfo.InvariantCulture));var session=open();session.StartAsync().Wait();Check(session.CommittedRunAtStart==part&&session.CurrentRun==part+1,"run "+part+" follows the saved one, found "+session.CommittedRunAtStart);
    var world=new IweInfiniteWorld("soak",seed,"p");var control=new ChunkGenerationControl(clock);health.Track("chunks",control.Ledger,health.Epoch);health.Track("regions",session.NativeRegions.Ledger,health.Epoch);health.WorldReady(health.Epoch);
    var inbox=new PeerInbox<Client,byte[]>(1024,8,64);var index=new StaticRevisionIndex(Path.Combine(root,"revisions"),"soak");var cache=new StaticSnapshotStore(Path.Combine(root,"snapshots"),"soak","id",8388608);var pois=new PoiSpatialIndex(Path.Combine(root,"pois"),"soak");if(part>0)pois.Verify();
    foreach(var r in revisions)if(index.Revision(r.Key)!=r.Value)lost++;Check(lost==0,"changes lost after a restart: "+lost);
    // Native side: a queue, two generator threads, a set of loaded chunks.
    var queue=new BlockingCollection<ChunkCoordinate>();var loaded=new ConcurrentDictionary<ChunkCoordinate,bool>();long failed=0;
    var generators=Enumerable.Range(0,2).Select(w=>{var t=new Thread(()=>
    {
     foreach(var c in queue.GetConsumingEnumerable())
     {
      control.Began(c);
      try{if(broken(c))throw new InvalidDataException("injected chunk failure");long h=0;for(int z=0;z<16;z+=5)for(int x=0;x<16;x+=5){var column=source.Column(c.X*16+x,c.Z*16+z);if(column.Height<1||column.Height>254)throw new InvalidOperationException("height "+column.Height);h+=column.Height;}loaded[c]=true;control.Ended(c);Interlocked.Increment(ref chunks);}
      catch(InvalidDataException e){Interlocked.Increment(ref failed);var state=control.Failed(c,e);health.Report(new FaultContext("chunk-generation","chunk:"+c.X+","+c.Z,state.ToString()),e);}
      catch(Exception e){Check(false,"unexpected generator error "+e);control.Failed(c,e);}
     }
    },16<<20){IsBackground=true};t.Start();return t;}).ToArray();
    Action<Client> join=c=>{c.Token=world.ConnectActor(c.Id,new WorldPosition(c.X,c.Z),"soak","p");c.Lease.Clear();c.Lease.Offer(c.Token,1);c.Online=true;};foreach(var c in clients)join(c);Task tracking=Task.FromResult(0);long sequence=0;Task io=Task.FromResult(0);
    long end=(long)(seconds*1000.0*(part+1)/4);long sample=total.ElapsedMilliseconds;
    while(total.ElapsedMilliseconds<end)
    {
     var tick=Stopwatch.StartNew();Interlocked.Add(ref now,250);ticks++;health.Heartbeat();Shaky.Storm=ticks%400>300;
     foreach(var c in clients)
     {
      if(!c.Online){if(--c.Offline<=0){join(c);rejoins++;}continue;}
      if(c.Kind==3&&random.Next(300)==0){world.RemoveActor(c.Id);inbox.Forget(c);c.Lease.Clear();c.Online=false;c.Offline=random.Next(1,40);continue;}
      if(random.Next(12)==0){c.HeadingX=random.Next(-1,2);c.HeadingZ=random.Next(-1,2);}
      if(c.Kind==2&&random.Next(120)==0){teleports++;switch(random.Next(4)){case 0:c.X=523000;c.Z=random.Next(-1000,1000);break;case 1:c.X=-524000;c.Z=-524000;break;default:c.X=random.Next(-20000,20000);c.Z=random.Next(-20000,20000);break;}}
      else{int speed=c.Kind==1?5:2;c.X=Math.Max(-524288,Math.Min(524287,c.X+c.HeadingX*speed));c.Z=Math.Max(-524288,Math.Min(524287,c.Z+c.HeadingZ*speed));}
      world.SetActor(c.Id,new WorldPosition(c.X,c.Z),c.HeadingX,c.HeadingZ);
      // The client confirms its surroundings; one of them sends far too much, partly rubbish.
      var at=IweInfiniteWorld.ChunkAt(new WorldPosition(c.X,c.Z));int seq=c.Lease.RequestReady((int)at.X,(int)at.Z,clock());byte[] bytes;using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true))new PlayableControlFrame(2,c.Token,1,seq,(int)at.X,(int)at.Z,true).Write(w);bytes=ms.ToArray();}
      if(inbox.Enqueue(c,bytes))c.Sent++;else Check(c==clients[0],"message of a well-behaved client was dropped");
      // In the first two parts the rubbish may raise the sender's own sequence number (bytes 22 to 25), which only locks out the sender itself.
      if(c==clients[0])for(int i=0;i<200;i++){var junk=(byte[])bytes.Clone();int at8=random.Next(junk.Length);if(part>1&&at8>=22&&at8<26)at8=0;junk[at8]=(byte)random.Next(256);inbox.Enqueue(c,junk);}
     }
     peakInbox=Math.Max(peakInbox,inbox.Count);
     // Server pulse, as in the native adapter.
     var desired=world.Desired();var wanted=new HashSet<ChunkCoordinate>(desired);control.Keep(wanted);foreach(var c in loaded.Keys)if(!wanted.Contains(c)){bool gone;loaded.TryRemove(c,out gone);}int dispatched=0;
     foreach(var c in desired){int x,z;if(!world.NativeWindow.TryProject(c,out x,out z))continue;Check(x==c.X&&z==c.Z,"native index");bool ready=loaded.ContainsKey(c);world.Observe(c,ready);control.Observe(c,ready);if(!ready&&dispatched<ChunkGenerationControl.RequestBudget(count)&&queue.Count<128&&control.MayRequest(c)){queue.Add(c);dispatched++;}}
     Client sender;byte[] message;for(int i=0;i<64&&inbox.TryTake(out sender,out message);i++)
     {
      messages++;PlayableControlFrame f;try{using(var r=new BinaryReader(new MemoryStream(message)))f=PlayableControlFrame.Read(r);}catch(Exception e)when(e is InvalidDataException||e is ArgumentException||e is EndOfStreamException){refused++;continue;}
      if(!sender.Online||!world.Confirm(sender.Id,f.Token,f.Revision,f.Sequence,new ChunkCoordinate(f.X,f.Z),f.Ready,clock()))continue;if(sender.Lease.Grant(f.Token,f.Revision,f.Sequence,f.X,f.Z,clock()))sender.Admitted++;
     }
     foreach(var c in clients)if(c.Online){var p=new WorldPosition(c.X,c.Z);var at=IweInfiniteWorld.ChunkAt(p);if(!world.Allows(c.Id,p,clock()))continue;for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)if(!loaded.ContainsKey(new ChunkCoordinate(at.X+x,at.Z+z))){Check(false,"movement granted next to a missing chunk");x=z=2;}}
     if(ticks%8==0&&tracking.IsCompleted){var ignored=tracking.Exception;tracking=session.SubmitNativeSnapshot(new NativeWorldSnapshot(++sequence,loaded.Keys.ToArray(),clients.Where(c=>c.Online).Select((c,i)=>new NativePlayerSample(i,new WorldPosition(c.X,c.Z))).ToArray()));}
     // Player changes: revision first, then the copy, one after another in the background.
     if(ticks%6==0&&io.IsCompleted&&loaded.Count>0)
     {
      if(io.IsFaulted)Check(false,"edit failed "+io.Exception.GetBaseException());var who=clients[random.Next(count)];var c=IweInfiniteWorld.ChunkAt(new WorldPosition(who.X,who.Z));long expected;revisions.TryGetValue(c,out expected);revisions[c]=expected+1;edits++;int id=random.Next(4000);
      io=Task.Run(()=>{long n=index.Changed(c,true);Check(n==expected+1,"revision "+n+" instead of "+(expected+1));var v=new StaticVoxel[65536];for(int i=0;i<v.Length;i+=97)v[i].Raw=(uint)(i+n);cache.Write(new StaticBlockSnapshot(c,v,new byte[256],n,"native-server"));var back=cache.Read(c,n);Check(back!=null&&back.Blocks[97].Raw==97+n,"copy of a change");pois.Put(new GlobalPoiRecord{Id="poi"+id,Prefab="house",X=id*37L,Z=5,Y=60,Width=10,Height=10,Depth=10,NativeId=id});snapshots++;});
     }
     lod.Update(clients[1%count].X,clients[1%count].Z,clock()/1000.0,1,1080,65);ProceduralTile key;LodTileMeshes mesh;if(lod.TryUpload(out key,out mesh))lod.Uploaded(key);lod.DrainRemoved();
     int regions=session.NativeRegions.Statistics.Regions;peakQueue=Math.Max(peakQueue,queue.Count);peakLedger=Math.Max(peakLedger,control.Ledger.Count);peakRegions=Math.Max(peakRegions,regions);quarantined=Math.Max(quarantined,control.Ledger.Tally(WorkState.Quarantined)+control.Ledger.Tally(WorkState.Failed));
     Check(world.DesiredCount<=count*49&&control.Ledger.Count<=8192&&queue.Count<=128&&inbox.Count<=1024&&lod.Jobs<=2,"limits: desired="+world.DesiredCount+" ledger="+control.Ledger.Count+" queue="+queue.Count+" lodJobs="+lod.Jobs);
     slowest=Math.Max(slowest,tick.Elapsed.TotalMilliseconds);if(total.ElapsedMilliseconds-sample>=Math.Max(2000,seconds*1000/16)){sample=total.ElapsedMilliseconds;Console.WriteLine(string.Join(" ",new[]{N(sample/1000.0),clients.Count(c=>c.Online).ToString(),Interlocked.Read(ref chunks).ToString(),queue.Count.ToString(),control.Ledger.Count.ToString(),regions.ToString(),quarantined.ToString(),(GC.GetTotalMemory(false)>>20).ToString(),(Status("VmRSS")>>10).ToString(),OpenFiles().ToString(),Status("Threads").ToString(),lod.Tiles.ToString(),Interlocked.Read(ref faults).ToString()}));}
     Thread.Sleep(Math.Max(1,(int)(20-tick.ElapsedMilliseconds)));
    }
    // Shutdown with work under way, also while the disk fails in the second part.
    Shaky.Storm=false;queue.CompleteAdding();foreach(var t in generators)Check(t.Join(30000),"generator thread ends");Check(io.Wait(30000),"writer ends");
    var stop=session.StopAsync();Check(stop.Wait(60000)&&!stop.IsFaulted,"session stops");Check(session.Manager.ResidentCount==0,"regions left "+session.Manager.ResidentCount);foreach(var c in clients)if(c.Online)world.RemoveActor(c.Id);control.Keep(new HashSet<ChunkCoordinate>());
    Check(world.DesiredCount==0&&control.Ledger.Tally(WorkState.Queued)+control.Ledger.Tally(WorkState.Generating)==0,"blocked jobs "+(control.Ledger.Tally(WorkState.Queued)+control.Ledger.Tally(WorkState.Generating)));world.Stop();health.EndWorld();Check(failed>0||chunks<2000,"injected failures were reached");restarts++;queue.Dispose();if(part<3)heaps.Add(Settle());
   }
   lod.Dispose();lod=null;for(int i=0;i<100&&OpenFiles()>filesAtStart+4;i++)Thread.Sleep(50);int filesAtEnd=OpenFiles();heaps.Add(Settle());Check(filesAtEnd<=filesAtStart+4,"open files "+filesAtStart+" -> "+filesAtEnd);
   // The caches of the generator fill up first. After that a restarted world must not need more than the one before.
   Check(heaps[3]<=heaps[1]*5/4+(32L<<20),"managed memory grows with every world: "+string.Join(",",heaps.Select(h=>(h>>20)+"MB")));Check(clients.All(c=>c.Admitted>0||c.Kind==2),"every client was admitted: "+string.Join(",",clients.Select(c=>c.Admitted)));Check(health.WritesAllowed,"no consistency error");
   GC.KeepAlive(source);
   Console.WriteLine("SOAK seed="+seed+" runtimeSeconds="+N(total.Elapsed.TotalSeconds)+" players="+count+" ticks="+ticks+" chunks="+chunks+" teleports="+teleports+" rejoins="+rejoins+" restarts="+restarts+" edits="+edits+" snapshots="+snapshots+" messages="+messages+" refusedMessages="+refused+" storageFaults="+Shaky.Injected+" loggedFaultLines="+faults+" logErrors="+log.Errors);
   Console.WriteLine("SOAK peakQueue="+peakQueue+" peakLedger="+peakLedger+" peakInbox="+peakInbox+" peakRegions="+peakRegions+" peakQuarantined="+quarantined+" slowestTickMs="+N(slowest)+" heapStartMB="+(heapAtStart>>20)+" heapAfterWorldsMB="+string.Join("/",heaps.Select(h=>(h>>20).ToString()))+" peakRssMB="+(Status("VmHWM")>>10)+" files="+filesAtStart+"->"+filesAtEnd);
  }
  finally{Directory.Delete(root,true);}
 }

 /// <summary>Server pulse only, without generating anything: what the game thread repeats four times per second.</summary>
 static void Scale(int seed)
 {
  Console.WriteLine("players desired standingMs walkingMs walkingP99Ms allocatedKBPerPulse messagesPerSecond");double at16=0;
  foreach(int count in new[]{2,8,16,32,64})
  {
   var random=new Random(seed);long now=0;var world=new IweInfiniteWorld("w",1,"p");var control=new ChunkGenerationControl(()=>now);var clients=Enumerable.Range(0,count).Select(i=>new Client{Id="p"+i,X=random.Next(-200000,200000),Z=random.Next(-200000,200000),HeadingX=1}).ToArray();foreach(var c in clients)c.Token=world.ConnectActor(c.Id,new WorldPosition(c.X,c.Z),"w","p");
   var inbox=new PeerInbox<Client,PlayableControlFrame>(1024,8,64);int sequence=0;Action<int> pulse=step=>
   {
    now+=250;sequence++;foreach(var c in clients){c.X+=step;world.SetActor(c.Id,new WorldPosition(c.X,c.Z),1,0);var a=IweInfiniteWorld.ChunkAt(new WorldPosition(c.X,c.Z));inbox.Enqueue(c,new PlayableControlFrame(2,c.Token,1,sequence,(int)a.X,(int)a.Z,true));}
    var desired=world.Desired();control.Keep(new HashSet<ChunkCoordinate>(desired));foreach(var c in desired){int x,z;if(!world.NativeWindow.TryProject(c,out x,out z))continue;world.Observe(c,true);control.Observe(c,true);}
    Client from;PlayableControlFrame f;while(inbox.TryTake(out from,out f))Check(world.Confirm(from.Id,f.Token,1,f.Sequence,new ChunkCoordinate(f.X,f.Z),true,now),"confirmed");
   };
   Func<int,double[]> measure=step=>{for(int i=0;i<30;i++)pulse(step);var times=new double[200];for(int i=0;i<times.Length;i++){var w=Stopwatch.StartNew();pulse(step);times[i]=w.Elapsed.TotalMilliseconds;}Array.Sort(times);return times;};
   var still=measure(0);GC.Collect();int collections=GC.CollectionCount(0);long before=GC.GetTotalMemory(true);for(int i=0;i<4;i++)pulse(16);long allocated=GC.CollectionCount(0)==collections+1?GC.GetTotalMemory(false)-before:-1;var walk=measure(16);double mean=walk.Average();if(count==16)at16=mean;
   Console.WriteLine(count+" "+world.DesiredCount+" "+N(still.Average())+" "+N(mean)+" "+N(walk[198])+" "+(allocated<0?"-":(allocated/4096).ToString())+" "+count*4);Check(world.DesiredCount==world.ReadyCount,"everything wanted is served with "+count+" players");if(count==64)Check(mean<Math.Max(4,at16*24),"cost grows faster than the square of the players: "+N(at16)+" -> "+N(mean));
  }
 }
 static int Main(string[] a)
 {
  int unobserved=0;TaskScheduler.UnobservedTaskException+=(s,e)=>{Interlocked.Increment(ref unobserved);lock(output)Console.WriteLine("  unobserved "+e.Exception.GetBaseException());};
  try{if(a[0]=="scale")Scale(int.Parse(a[1]));else Soak(int.Parse(a[1]),int.Parse(a[2]),int.Parse(a[3]));Settle();Check(unobserved==0,"unobserved task errors "+unobserved);}catch(Exception e){failures++;Console.WriteLine("  FAIL aborted: "+e);}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" "+string.Join(" ",a)+" checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
