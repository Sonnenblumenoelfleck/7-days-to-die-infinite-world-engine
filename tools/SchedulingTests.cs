using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
// Threads, budget, recycled arrays and the look-ahead of the distant view, without a game. The loads are made up; "frame" below is no picture of a client.
static class SchedulingTests
{
 static int checks;static void Check(bool ok,string text){if(!ok)throw new Exception("FAIL "+text);Interlocked.Increment(ref checks);}
 static void Spin(double ms){long end=Stopwatch.GetTimestamp()+(long)(ms*Stopwatch.Frequency/1000);while(Stopwatch.GetTimestamp()<end){}}
 static void Workers()
 {
  foreach(int most in new[]{1,2,4,24})
  {
   var pool=new LodWorkers(most,"test "+most);int now=0,top=0,ran=0;var jobs=Enumerable.Range(0,200).Select(i=>pool.Run(()=>{int n=Interlocked.Increment(ref now);lock(pool.GetType())top=Math.Max(top,n);Thread.Sleep(1);Interlocked.Decrement(ref now);Interlocked.Increment(ref ran);return i;})).ToArray();
   Check(Task.WaitAll(jobs,20000)&&ran==200&&jobs.Select((t,i)=>t.Result==i).All(v=>v),"every job runs, limit "+most);Check(top<=most&&pool.Threads<=most,"never more threads than allowed: "+top+" of "+most);
  }
  // Every thread is in a job that splits its work and waits for it. No helper can start, and still all of them have to end.
  var full=new LodWorkers(3,"full"){Limit=3};PlanWork.Helper=full.Help;
  try
  {
   var nested=Enumerable.Range(0,40).Select(k=>full.Run(()=>{int sum=0;PlanWork.For(20,8,i=>{PlanWork.For(4,4,j=>Interlocked.Add(ref sum,j));});return sum;})).ToArray();Check(Task.WaitAll(nested,20000)&&nested.All(t=>t.Result==120),"nested work ends when every thread waits");
   var bad=full.Run(()=>PlanWork.For(20,4,i=>{if(i==7)throw new InvalidOperationException("seven");}));try{bad.Wait(20000);Check(false,"failure is lost");}catch(AggregateException e){Check(e.GetBaseException().Message=="seven","failure of a part reaches the owner");}
   Check(full.Run(()=>5).Result==5,"threads survive a failure");
  }
  finally{PlanWork.Helper=null;}
  // Helpers keep out while the budget is used up, and the queue has an end.
  var tight=new LodWorkers(4,"tight"){Limit=1};var go=new ManualResetEventSlim();var hold=tight.Run(()=>go.Wait());while(tight.Busy==0)Thread.Sleep(1);int helped=0;for(int i=0;i<200;i++)tight.Help(()=>Interlocked.Increment(ref helped));Thread.Sleep(100);Check(helped==0,"no helper above the budget");
  Check(tight.Run(()=>1).Wait(5000),"a job does not wait for the budget of the helpers");go.Set();hold.Wait();for(int i=0;i<200&&helped<64;i++)Thread.Sleep(10);Check(helped==64,"helpers run afterwards and their queue has an end: "+helped);Check(tight.Status.Contains("helpersDropped=136"),tight.Status);
  // Raising the limit lets waiting helpers start at once.
  go.Reset();hold=tight.Run(()=>go.Wait());while(tight.Busy==0)Thread.Sleep(1);int late=0;tight.Help(()=>Interlocked.Increment(ref late));Thread.Sleep(50);Check(late==0,"still closed");tight.Limit=2;for(int i=0;i<200&&late==0;i++)Thread.Sleep(10);Check(late==1,"a higher limit wakes a helper");go.Set();hold.Wait();
  tight.Help(()=>{throw new Exception("helper");});Check(tight.Run(()=>2).Wait(5000),"a failing helper costs no thread");
  var stop=new CancellationTokenSource();go.Reset();var one=new LodWorkers(1,"one");hold=one.Run(()=>go.Wait());bool started=false;var never=one.Run(()=>{started=true;},stop.Token);stop.Cancel();go.Set();try{never.Wait(5000);}catch(AggregateException){}Check(never.IsCanceled&&!started&&one.Run(()=>3).Result==3,"cancelled before it began");
  if(System.IO.Directory.Exists("/proc/self/task"))
  {
   Func<int> nice=()=>int.Parse(System.IO.File.ReadAllText("/proc/thread-self/stat").Split(')').Last().Trim().Split(' ')[16]);int mine=nice();Check(one.Run(()=>nice()).Result==mine+LodWorkers.Nice||mine>0,"workers run below the game");Check(nice()==mine,"and the caller keeps its priority");Check(one.Status.Contains("belowGame=True"),one.Status);
  }
  // Threads without work end, and new work finds new ones, also at the very moment one ends.
  var brief=new LodWorkers(4,"brief",5);int made=0;var dice=new Random(3);for(int i=0;i<300;i++){var t=Enumerable.Range(0,3).Select(k=>brief.Run(()=>Interlocked.Increment(ref made))).ToArray();Check(Task.WaitAll(t,5000),"work beside ending threads");Thread.Sleep(dice.Next(0,9));}for(int i=0;i<200&&brief.Threads>0;i++)Thread.Sleep(10);Check(made==900&&brief.Threads==0,"threads end without work: "+brief.Threads);
  LodWorkers.Runtime=true;try{Check(one.Run(()=>Thread.CurrentThread.IsThreadPoolThread).Result,"the former pool as a way back");}finally{LodWorkers.Runtime=false;}
 }
 static void Writer()
 {
  var pool=new LodWorkers(2,"writer");BackgroundWriter.Runner=a=>pool.Run(a);try{var w=new BackgroundWriter(500);var seen=new List<int>();for(int i=0;i<300;i++){int n=i;Check(w.Offer(()=>{if(n==5)throw new System.IO.IOException();seen.Add(n);}),"taken");}Check(w.Drain(10000)&&seen.SequenceEqual(Enumerable.Range(0,300).Where(n=>n!=5))&&w.Failed==1,"in order and complete with own threads");}finally{BackgroundWriter.Runner=null;}
 }
 static void Arrays()
 {
  BytePool.Clear();var random=new Random(7);for(int i=0;i<20000;i++){int n=random.Next(1,12000000),s=BytePool.Step(n);if(s<n||n>=4096&&n<=8388608&&(s>n+n/8+1||BytePool.Step(s)!=s))throw new Exception("FAIL step "+n+" "+s);}checks++;
  var a=BytePool.Rent(100000);Check(a.Length>=100000,"length");BytePool.Return(a);Check(object.ReferenceEquals(a,BytePool.Rent(a.Length-10)),"used again for a similar need");Check(!object.ReferenceEquals(a,BytePool.Rent(100000)),"but only once");
  BytePool.Return(new byte[100001]);BytePool.Return(null);BytePool.Return(new byte[3]);Check(BytePool.Held==0,"foreign arrays stay out");for(int i=0;i<100;i++)BytePool.Return(new byte[BytePool.Step(4000000)]);Check(BytePool.Held<=67108864,"bounded: "+BytePool.Held);BytePool.Clear();Check(BytePool.Held==0&&BytePool.Rent(0).Length==0,"empty");
  // Many threads, and no array twice at the same time.
  var tasks=Enumerable.Range(1,6).Select(k=>Task.Run(()=>{var r=new Random(k);for(int i=0;i<3000;i++){var b=BytePool.Rent(r.Next(4096,60000));b[0]=(byte)k;b[b.Length-1]=(byte)k;Thread.SpinWait(50);if(b[0]!=k||b[b.Length-1]!=k)throw new Exception("shared array");BytePool.Return(b);}})).ToArray();Task.WaitAll(tasks);checks++;BytePool.Clear();
 }
 static void Limits()
 {
  const long M=1048576,G=1024*M;var usual=new CacheLimits(64*G,500*G);Check(usual.Meshes==512*M&&usual.Tiles==256*M&&usual.Blocks==256*M&&usual.TileMemory>=512*300000L,"a large computer keeps the former sizes: "+usual);var unknown=new CacheLimits(0,0);Check(unknown.Meshes==512*M&&unknown.Arrays==64*M&&unknown.TileMemory>=512*300000L,"and so does one that tells nothing");
  var small=new CacheLimits(4*G,2*G);Check(small.Arrays==16*M&&small.TileMemory==128*M&&small.Meshes+small.Tiles+small.Blocks<=G/5+1,"a small one gives less: "+small);Check(new CacheLimits(16*G,0,"4096").Meshes==2048*M,"chosen size");Check(new CacheLimits(16*G,10*G,"999999").Meshes<=G/2,"free space counts more than the choice");
  foreach(var bad in new[]{"","-5","x","1e9","99999999999999999999"})Check(new CacheLimits(0,0,bad).Meshes==512*M,"nonsense is ignored: "+bad);Check(new CacheLimits(1,1).Blocks>=2097152,"never below what the stores need");CacheLimits.Measure(8*G,".");Check(CacheLimits.Current.Arrays==32*M,"measured");CacheLimits.Measure(0,"");
 }
 static CpuLoad Load(double waited,double working,double machine=.5){return new CpuLoad{Waited=waited,Working=working,Machine=machine};}
 // frame(workers) is the time of a picture, load(workers) what the processor shows.
 static LodWorkBudget Play(int cpus,double seconds,Func<int,double> frame,Func<int,CpuLoad> load,out int changes,Action<double,LodWorkBudget> watch=null,int backlog=500)
 {
  var b=new LodWorkBudget(cpus);var s=new LodGraphicsSettings{TargetFps=60};changes=0;for(double now=0;now<seconds;){int before=b.Workers;double ms=frame(before);now+=ms/1000;b.Update(now,ms,s,backlog,0,false,1000,0,4294967296L,load(before));if(b.Workers!=before)changes++;if(b.Workers<1||b.Workers>b.Ceiling)throw new Exception("FAIL bounds");if(watch!=null)watch(now,b);}return b;
 }
 static void Budget()
 {
  foreach(int cpus in new[]{2,4,6,8,12,16,24})
  {
   int changes;var gpu=Play(cpus,90,w=>26,w=>Load(.005,.4),out changes);Check(gpu.Workers==gpu.Ceiling,"the graphics card limits, "+cpus+" threads: workers "+gpu.Workers+" of "+gpu.Ceiling+" "+gpu.Reason);Check(changes<=gpu.Ceiling,"without swinging: "+changes);
   var crowd=Play(cpus,60,w=>26,w=>Load(.2,.8,1),out changes);Check(crowd.Workers==1,"cores are missing, "+cpus+" threads: "+crowd.Workers);
   var unknown=Play(cpus,60,w=>26,w=>new CpuLoad(),out changes);Check(unknown.Workers==1,"without numbers as before");
   var free=Play(cpus,30,w=>8,w=>Load(.005,.6),out changes);Check(free.Workers==free.Ceiling,"clear reserve");
  }
  // Each worker costs two milliseconds although no core is missing (memory, caches, collector): attempts are taken back and are rare.
  int swings;double longer=0,all=0;Play(24,300,w=>26+2*(w-1),w=>Load(.01,.9),out swings,(now,b)=>{if(now>10){all++;if(b.Workers>1)longer++;}});Check(longer/all<.25,"attempts that cost time are rare: "+(longer/all).ToString("F2"));Check(swings<=300/20*2+4,"and do not swing: "+swings);
  // Cores are missing as soon as more than five work.
  double over=0;all=0;Play(12,180,w=>w>3?19:15,w=>Load(w>3?.08:.01,.9),out swings,(now,b)=>{if(now>10){all++;if(b.Workers>3)over++;}});Check(over/all<.1&&swings<40,"comes back when cores get short and does not swing: "+(over/all).ToString("F2")+" changes "+swings);
  // A short shortage must not hold the builders down for long.
  double clock=0,reached=0;Play(12,60,w=>clock>5&&clock<9?19:10,w=>Load(clock>5&&clock<9?.1:.01,.6),out swings,(now,b)=>{clock=now;if(now>9&&reached==0&&b.Workers>=b.Ceiling-1)reached=now;});Check(reached>0&&reached<20,"back to work after a short shortage: "+reached.ToString("F1"));
  var full=new LodWorkBudget(24);var set=new LodGraphicsSettings{TargetFps=60};for(int i=0;i<30;i++)full.Update(i,26,set,500,200,false,1000,0,4294967296L,Load(0,.3));Check(full.Workers==1,"waiting meshes still hold the builders back");
  foreach(int fps in new[]{30,60,120}){var s=new LodGraphicsSettings{TargetFps=fps};var b=new LodWorkBudget(12);for(int i=0;i<60;i++)b.Update(i,1000.0/fps*1.4,s,10,0,false,1000,0,4294967296L,Load(0,.95));Check(b.UploadMilliseconds>=.25&&b.UploadMilliseconds<=.6,"a busy main thread gives little: "+b.UploadMilliseconds);b=new LodWorkBudget(12);for(int i=0;i<60;i++)b.Update(i,1000.0/fps*.5,s,10,0,false,1000,0,4294967296L,Load(0,.5));Check(b.UploadMilliseconds>=1&&b.UploadMilliseconds<=3,"a fast one more: "+b.UploadMilliseconds);}
 }
 static void Processor()
 {
  if(!System.IO.File.Exists("/proc/thread-self/schedstat")){Console.WriteLine("no processor numbers on this system, skipped");return;}
  Func<Action,CpuLoad> watch=body=>{var l=new CpuLoad();var t=Stopwatch.StartNew();while(t.Elapsed.TotalSeconds<1.7){l.Sample(t.Elapsed.TotalSeconds);body();}return l;};
  var busy=watch(()=>Spin(5));Check(busy.Known&&busy.Working+busy.Waited>.9&&!busy.Idle,"a working main thread: "+busy);var idle=watch(()=>{Spin(2);Thread.Sleep(10);});Check(idle.Idle&&idle.Working<.5,"one that waits for the graphics card: "+idle);
  bool end=false;var load=Enumerable.Range(0,Environment.ProcessorCount*2).Select(i=>new Thread(()=>{while(!Volatile.Read(ref end))Thread.SpinWait(100);}){IsBackground=true}).ToArray();foreach(var t in load)t.Start();var crowded=watch(()=>Spin(5));Volatile.Write(ref end,true);foreach(var t in load)t.Join();Check(crowded.Crowded,"every core taken: "+crowded);
 }
 // A "game" that works 5 of 16 ms beside more background jobs than cores. Shows that our threads give way; the times are those of this computer.
 static double[] Beside(LodWorkers pool,bool runtime)
 {
  LodWorkers.Runtime=runtime;bool end=false;var jobs=Enumerable.Range(0,Environment.ProcessorCount+2).Select(i=>pool.Run(()=>{while(!Volatile.Read(ref end))Spin(3);})).ToArray();Thread.Sleep(100);var late=new List<double>();var t=Stopwatch.StartNew();
  for(int f=0;f<300;f++){double due=f*16;while(t.Elapsed.TotalMilliseconds<due)Thread.Sleep(1);double begin=t.Elapsed.TotalMilliseconds;for(int k=0;k<10;k++)Spin2(.5);late.Add(t.Elapsed.TotalMilliseconds-begin);}
  Volatile.Write(ref end,true);Task.WaitAll(jobs);LodWorkers.Runtime=false;late.Sort();return new[]{late[150],late[285],late[297],late[299]};
 }
 static int per;static void Spin2(double ms){if(per==0){var t=Stopwatch.StartNew();Thread.SpinWait(3000000);per=(int)(3000000/t.Elapsed.TotalMilliseconds);}Thread.SpinWait((int)(per*ms));}
 static void Pressure()
 {
  Spin2(1);var pool=new LodWorkers(Environment.ProcessorCount+2,"pressure");var own=Beside(pool,false);var old=Beside(pool,true);Func<double[],string> f=v=>string.Join(" / ",v.Select(x=>x.ToString("F1")).ToArray());Console.WriteLine("made-up main thread work of about 5 ms beside "+(Environment.ProcessorCount+2)+" jobs, p50 / p95 / p99 / longest ms: own threads "+f(own)+", pool of the runtime "+f(old));Check(own[1]<=old[1]*1.25+1,"own threads give way to the main thread");
 }
 static void Early()
 {
  var s=new LodGraphicsSettings();var native=new HashSet<ChunkCoordinate>();for(int z=-8;z<=8;z++)for(int x=-8;x<=8;x++)native.Add(new ChunkCoordinate(x-1000,z+5));var here=new ChunkCoordinate(-1000,5);var ring=new HashSet<ChunkCoordinate>(NearRing.Select(here,8,s,native,new HashSet<ChunkCoordinate>()));
  Check(NearRing.Early(here,here,8,s,native,ring).Count==0,"nothing ahead while standing");
  foreach(var d in new[]{new[]{8,0},new[]{-8,0},new[]{0,8},new[]{5,-6},new[]{900,0},new[]{-3,-900}})
  {
   var e=NearRing.Early(here,new ChunkCoordinate(here.X+d[0],here.Z+d[1]),8,s,native,ring);Check(e.Count>0&&e.Count<=NearRing.EarlyChunks&&e.Distinct().Count()==e.Count&&!e.Any(native.Contains)&&!e.Any(ring.Contains),"bounded, once each, nothing that is there already");Check(e.SequenceEqual(NearRing.Early(here,new ChunkCoordinate(here.X+d[0],here.Z+d[1]),8,s,native,ring)),"same every time");
   int reach=8+NearRing.Width(s);var steps=e.Select(c=>Math.Max(Math.Abs(c.X-here.X),Math.Abs(c.Z-here.Z))-reach).ToArray();Check(steps.All(v=>v<=NearRing.EarlyReach),"not further than the limit");
   var first=new ChunkCoordinate(here.X+Math.Sign(d[0]),here.Z+Math.Sign(d[1]));if(d[0]==0||d[1]==0){var next=NearRing.Select(first,8,s,new HashSet<ChunkCoordinate>(native.Select(c=>new ChunkCoordinate(c.X+first.X-here.X,c.Z+first.Z-here.Z))),ring).Where(c=>!ring.Contains(c)&&!native.Contains(c)).ToArray();Check(next.Length==0||next.Count(e.Contains)*2>=next.Length,"holds what the next step needs: "+next.Count(e.Contains)+" of "+next.Length);}
  }
 }
 static int Main(string[] a)
 {
  var parts=new Dictionary<string,Action>{{"workers",Workers},{"writer",Writer},{"arrays",Arrays},{"limits",Limits},{"budget",Budget},{"early",Early},{"processor",Processor},{"pressure",Pressure}};
  foreach(var p in parts)if(a.Length==0||a.Contains(p.Key)){var t=Stopwatch.StartNew();p.Value();Console.WriteLine("PASS "+p.Key+" "+t.ElapsedMilliseconds+" ms");}Console.WriteLine("PASS scheduling, "+checks+" checks");return 0;
 }
}
