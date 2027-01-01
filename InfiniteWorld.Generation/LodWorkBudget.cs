using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
namespace InfiniteWorld.Generation
{
 // Main-thread policy; a cap is admission control, never a request to spawn OS threads.
 public sealed class LodWorkBudget
 {
  public static bool ReserveObjectSlot(int workers,int frame,bool wants,int pending){return wants&&pending<Math.Max(1,Math.Min(2,workers/3))&&(workers>1||frame%3==0);}
  public readonly int LogicalCpus;public int Workers{get;private set;}public int Ceiling{get;private set;}
  public double FrameMilliseconds{get;private set;}public double UploadMilliseconds{get;private set;}
  public bool BackgroundAllowed{get;private set;}=true;
  /// <summary>Why the number of workers is what it is, for the log.</summary>
  public string Reason{get;private set;}="start";
  private double nextAdjustment,nextFairAdmission,calmAfter,trialEnds,trialFrame,nextTrial,lidEnds,lastShort=-100,lidSeconds=15;private int trialStep,lid;public LodWorkBudget(int logicalCpus){LogicalCpus=Math.Max(1,logicalCpus);Workers=1;}
  /// <summary>
  /// frameLimit: pictures per second that the screen (VSync) or the frame limiter lets through, 0 without a limit. A target above it can never be
  /// reached and must not count as pressure. managedLimit: managed memory in bytes above which the background steps back.
  /// load: what the processor did. Without it the frame time alone decides, and a game that is slow for any reason leaves one worker.
  /// </summary>
  public void Update(double now,double frameMs,LodGraphicsSettings settings,int backlog,int pendingUploads,bool recovery,long managedBytes,double frameLimit=0,long managedLimit=4294967296L,CpuLoad load=null)
  {
   if(double.IsNaN(frameMs)||frameMs<=0)return;
   FrameMilliseconds=FrameMilliseconds==0?frameMs:FrameMilliseconds*.95+Math.Min(frameMs,250)*.05;
   int reserve=LogicalCpus<=4?1:2;int available=Math.Max(1,LogicalCpus-reserve);
   int divisor=settings.GenerationPerformance==0?4:settings.GenerationPerformance==1?2:1;Ceiling=settings.AutoWorkers?Math.Min(16,Math.Max(1,(settings.GenerationPerformance==2?available*2/3:available/divisor))):Math.Min(24,Math.Min(available,settings.Workers));
   double target=1000.0/(frameLimit>=20?Math.Min(settings.TargetFps,frameLimit):settings.TargetFps);
   // Loading does not override the gameplay frame-time target. Rare admission
   // windows prevent optional refinement starvation without a recovery worker floor.
   bool slow=FrameMilliseconds>target*1.06,full=pendingUploads>Math.Max(4,Workers*2)||managedBytes>managedLimit,known=load!=null&&load.Known,crowded=known&&load.Crowded;
   // Slow, but no core is missing: the graphics card or the game itself needs the time, and fewer workers would not give any of it back.
   bool elsewhere=slow&&known&&!crowded&&!full,pressure=full||slow&&!elsewhere||crowded&&FrameMilliseconds>target*.97;
   BackgroundAllowed=!pressure||now>=nextFairAdmission;
   if(pressure&&BackgroundAllowed)nextFairAdmission=now+(settings.GenerationPerformance==0?2:settings.GenerationPerformance==1?1:settings.GenerationPerformance==2?.4:.2);
   // With VSync or a frame limit the frame time stands at the target however little there is to do, so holding the target is all that can be seen.
   bool holds=FrameMilliseconds<=target*1.03;if(pressure)calmAfter=now+5;bool calm=holds&&now>=calmAfter;
   // A main thread that waits for the graphics card anyway has a little time; a busy one gives what does not show in a long picture.
   UploadMilliseconds=Math.Max(calm?1:elsewhere?load.Idle?1:Math.Max(.25,Math.Min(.6,FrameMilliseconds*.015)):.25,Math.Min(3,(target-FrameMilliseconds)*.3+.5));
   if(now<nextAdjustment)return;nextAdjustment=now+1;
   // Where the cores got short once, they do so again. That number is left alone for a while, longer each time, instead of swinging around it.
   if(crowded){if(now-lastShort>3&&Workers>1){lidSeconds=now-lidEnds<5&&lid==Workers?Math.Min(60,lidSeconds*2):15;lid=Workers;lidEnds=now+lidSeconds;}lastShort=now;}
   int most=now<lidEnds?Math.Min(Ceiling,Math.Max(1,lid-1)):Ceiling;
   if(Workers>Ceiling||pressure){trialEnds=0;Reason=Workers>Ceiling?"limit":full?"meshes or memory waiting":crowded?"cores needed by the game":"slow";Workers=Math.Max(1,Math.Min(Ceiling,Workers-(FrameMilliseconds>target*1.5&&!crowded?2:1)));}
   else if(elsewhere)Try(now,backlog,most);
   // Clear reserve and a lot to do: a computer with many cores does not have to climb one by one.
   else if(crowded){trialEnds=0;Reason="cores are short";}
   else if(backlog>Workers*4&&FrameMilliseconds<target*.8){trialEnds=0;Reason="reserve";Workers=Math.Max(Workers,Math.Min(most,Workers+Math.Max(1,Ceiling/4)));}
   else if(backlog>Workers&&(FrameMilliseconds<target*.95||calm)){trialEnds=0;Reason="reserve";Workers=Math.Max(Workers,Math.Min(most,Workers+1));}
  }
  // Nobody can say beforehand what one more worker costs: memory, caches and the collector count as well. So one is added, and it goes again if the
  // pictures became longer. After a failure the next attempt waits, so that the number does not swing.
  private void Try(double now,int backlog,int most)
  {
   if(trialEnds>0)
   {
    if(now<trialEnds)return;trialEnds=0;if(FrameMilliseconds>trialFrame*1.05){Workers=Math.Max(1,Workers-trialStep);nextTrial=now+20;Reason="more workers made pictures longer";return;}
    Reason="limited elsewhere, workers cost nothing";
   }
   if(now<nextTrial||backlog<=Workers||Workers>=most)return;trialFrame=FrameMilliseconds;trialStep=Math.Min(most-Workers,Math.Max(1,Ceiling/6));Workers+=trialStep;trialEnds=now+3;Reason="trying more workers";
  }
 }
 public sealed class LodStageTimings
 {
  [Serializable]public sealed class Measurement{public string name;public long completed,failed,running,peakRunning;public double queueMilliseconds,workerWallMilliseconds,p95Milliseconds;}
  public Measurement[] Snapshot(){lock(gate)return stages.OrderBy(p=>p.Key).Select(p=>{var s=p.Value;return new Measurement{name=p.Key,completed=s.Count,failed=s.Failures,running=s.Running,peakRunning=s.Maximum,queueMilliseconds=s.QueueMs,workerWallMilliseconds=s.CpuMs,p95Milliseconds=s.P95()};}).ToArray();}

  public string Json(){return "["+string.Join(",",Snapshot().Select(m=>"{\"name\":\""+m.name.Replace("\\","\\\\").Replace("\"","\\\"")+"\",\"completed\":"+m.completed+",\"failedAttempts\":"+m.failed+",\"running\":"+m.running+",\"peakRunning\":"+m.peakRunning+",\"queueMilliseconds\":"+m.queueMilliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+",\"workerWallMilliseconds\":"+m.workerWallMilliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+",\"rollingP95Milliseconds\":"+m.p95Milliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"}").ToArray())+"]";}
  private sealed class Stage{public long Count,Failures,Running,Maximum;public double QueueMs,CpuMs;public readonly Queue<double> Samples=new Queue<double>();public double P95(){if(Samples.Count==0)return 0;var sorted=Samples.ToArray();Array.Sort(sorted);return sorted[(sorted.Length-1)*95/100];}}
  private readonly object gate=new object();private readonly Dictionary<string,Stage> stages=new Dictionary<string,Stage>();
  public T Measure<T>(string name,Func<T> body){long start=Stopwatch.GetTimestamp();try{return body();}finally{Observe(name,(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);}}
  public void Observe(string name,double milliseconds){lock(gate){Stage stage;if(!stages.TryGetValue(name,out stage)){stage=new Stage();stages.Add(name,stage);}stage.Count++;stage.CpuMs+=milliseconds;if(stage.Samples.Count==256)stage.Samples.Dequeue();stage.Samples.Enqueue(milliseconds);}}
  public Task<T> Run<T>(string name,Func<T> body,CancellationToken token)
  {
   long queued=Stopwatch.GetTimestamp();return LodWorkers.Shared.Run(()=>{
    long start=Stopwatch.GetTimestamp();Stage stage;lock(gate){if(!stages.TryGetValue(name,out stage)){stage=new Stage();stages.Add(name,stage);}stage.Running++;stage.Maximum=Math.Max(stage.Maximum,stage.Running);stage.QueueMs+=(start-queued)*1000.0/Stopwatch.Frequency;}
    bool failed=false;try{token.ThrowIfCancellationRequested();return body();}catch{failed=true;throw;}finally{
     double elapsed=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;lock(gate){stage.Running--;stage.Count++;if(failed)stage.Failures++;stage.CpuMs+=elapsed;if(stage.Samples.Count==256)stage.Samples.Dequeue();stage.Samples.Enqueue(elapsed);}
    }
   },token);
  }
  public string Summary{get{lock(gate)return string.Join(" | ",stages.OrderBy(p=>p.Key).Select(p=>{var s=p.Value;return p.Key+":count="+s.Count+",running="+s.Running+",peak="+s.Maximum+",queueMs="+s.QueueMs.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",workerWallMs="+s.CpuMs.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",p95Ms="+s.P95().ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",failed="+s.Failures;}).ToArray());}}
 }
}
