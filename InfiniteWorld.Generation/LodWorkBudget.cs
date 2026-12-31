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
  private double nextAdjustment,nextFairAdmission,calmAfter;public LodWorkBudget(int logicalCpus){LogicalCpus=Math.Max(1,logicalCpus);Workers=1;}
  /// <summary>
  /// frameLimit: pictures per second that the screen (VSync) or the frame limiter lets through, 0 without a limit. A target above it can never be
  /// reached and must not count as pressure. managedLimit: managed memory in bytes above which the background steps back.
  /// </summary>
  public void Update(double now,double frameMs,LodGraphicsSettings settings,int backlog,int pendingUploads,bool recovery,long managedBytes,double frameLimit=0,long managedLimit=4294967296L)
  {
   if(double.IsNaN(frameMs)||frameMs<=0)return;
   FrameMilliseconds=FrameMilliseconds==0?frameMs:FrameMilliseconds*.95+Math.Min(frameMs,250)*.05;
   int reserve=LogicalCpus<=4?1:2;int available=Math.Max(1,LogicalCpus-reserve);
   int divisor=settings.GenerationPerformance==0?4:settings.GenerationPerformance==1?2:1;Ceiling=settings.AutoWorkers?Math.Min(16,Math.Max(1,(settings.GenerationPerformance==2?available*2/3:available/divisor))):Math.Min(24,Math.Min(available,settings.Workers));
   double target=1000.0/(frameLimit>=20?Math.Min(settings.TargetFps,frameLimit):settings.TargetFps);
   // Loading does not override the gameplay frame-time target. Rare admission
   // windows prevent optional refinement starvation without a recovery worker floor.
   bool pressure=FrameMilliseconds>target*1.06||pendingUploads>Math.Max(4,Workers*2)||managedBytes>managedLimit;
   BackgroundAllowed=!pressure||now>=nextFairAdmission;
   if(pressure&&BackgroundAllowed)nextFairAdmission=now+(settings.GenerationPerformance==0?2:settings.GenerationPerformance==1?1:settings.GenerationPerformance==2?.4:.2);
   // With VSync or a frame limit the frame time stands at the target however little there is to do, so holding the target is all that can be seen.
   bool holds=FrameMilliseconds<=target*1.03;if(pressure)calmAfter=now+5;bool calm=holds&&now>=calmAfter;
   UploadMilliseconds=Math.Max(calm?1:.25,Math.Min(3,(target-FrameMilliseconds)*.3+.5));
   if(now<nextAdjustment)return;nextAdjustment=now+1;
   if(Workers>Ceiling||pressure)Workers=Math.Max(1,Math.Min(Ceiling,Workers-(FrameMilliseconds>target*1.5?2:1)));
   // Clear reserve and a lot to do: a computer with many cores does not have to climb one by one.
   else if(backlog>Workers*4&&FrameMilliseconds<target*.8)Workers=Math.Min(Ceiling,Workers+Math.Max(1,Ceiling/4));
   else if(backlog>Workers&&(FrameMilliseconds<target*.95||calm))Workers=Math.Min(Ceiling,Workers+1);
  }
 }
 public sealed class LodStageTimings
 {
  [Serializable]public sealed class Measurement{public string name;public long completed,failed,running,peakRunning;public double queueMilliseconds,workerWallMilliseconds,p95Milliseconds;}
  public Measurement[] Snapshot(){lock(gate)return stages.OrderBy(p=>p.Key).Select(p=>{var s=p.Value;var sorted=s.Samples.OrderBy(v=>v).ToArray();return new Measurement{name=p.Key,completed=s.Count,failed=s.Failures,running=s.Running,peakRunning=s.Maximum,queueMilliseconds=s.QueueMs,workerWallMilliseconds=s.CpuMs,p95Milliseconds=sorted.Length==0?0:sorted[(sorted.Length-1)*95/100]};}).ToArray();}

  public string Json(){return "["+string.Join(",",Snapshot().Select(m=>"{\"name\":\""+m.name.Replace("\\","\\\\").Replace("\"","\\\"")+"\",\"completed\":"+m.completed+",\"failedAttempts\":"+m.failed+",\"running\":"+m.running+",\"peakRunning\":"+m.peakRunning+",\"queueMilliseconds\":"+m.queueMilliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+",\"workerWallMilliseconds\":"+m.workerWallMilliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+",\"rollingP95Milliseconds\":"+m.p95Milliseconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"}").ToArray())+"]";}
  private sealed class Stage{public long Count,Failures,Running,Maximum;public double QueueMs,CpuMs;public readonly Queue<double> Samples=new Queue<double>();}
  private readonly object gate=new object();private readonly Dictionary<string,Stage> stages=new Dictionary<string,Stage>();
  public T Measure<T>(string name,Func<T> body){long start=Stopwatch.GetTimestamp();try{return body();}finally{Observe(name,(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);}}
  public void Observe(string name,double milliseconds){lock(gate){Stage stage;if(!stages.TryGetValue(name,out stage)){stage=new Stage();stages.Add(name,stage);}stage.Count++;stage.CpuMs+=milliseconds;if(stage.Samples.Count==256)stage.Samples.Dequeue();stage.Samples.Enqueue(milliseconds);}}
  public Task<T> Run<T>(string name,Func<T> body,CancellationToken token)
  {
   long queued=Stopwatch.GetTimestamp();return Task.Run(()=>{
    long start=Stopwatch.GetTimestamp();Stage stage;lock(gate){if(!stages.TryGetValue(name,out stage)){stage=new Stage();stages.Add(name,stage);}stage.Running++;stage.Maximum=Math.Max(stage.Maximum,stage.Running);stage.QueueMs+=(start-queued)*1000.0/Stopwatch.Frequency;}
    bool failed=false;try{token.ThrowIfCancellationRequested();return body();}catch{failed=true;throw;}finally{
     double elapsed=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;lock(gate){stage.Running--;stage.Count++;if(failed)stage.Failures++;stage.CpuMs+=elapsed;if(stage.Samples.Count==256)stage.Samples.Dequeue();stage.Samples.Enqueue(elapsed);}
    }
   },token);
  }
  public string Summary{get{lock(gate)return string.Join(" | ",stages.OrderBy(p=>p.Key).Select(p=>{var s=p.Value;var sorted=s.Samples.OrderBy(v=>v).ToArray();return p.Key+":count="+s.Count+",running="+s.Running+",peak="+s.Maximum+",queueMs="+s.QueueMs.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",workerWallMs="+s.CpuMs.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",p95Ms="+(sorted.Length==0?0:sorted[(sorted.Length-1)*95/100]).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+",failed="+s.Failures;}).ToArray());}}
 }
}
