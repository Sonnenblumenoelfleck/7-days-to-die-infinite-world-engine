using System;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Generation;
class TestPreview11 {
 static void Check(bool condition,string text){if(!condition)throw new Exception(text);}
 // A game that shows at most `limit` pictures per second and needs `idle` ms plus `each` ms per worker for one.
 static LodWorkBudget Play(int fps,double limit,double idle,double each,int seconds,long managed=1000,long managedLimit=4294967296L,double told=-1)
 {
  var s=new LodGraphicsSettings{TargetFps=fps};var b=new LodWorkBudget(24);double now=0;while(now<seconds){double ms=Math.Max(limit>0?1000/limit:0,idle+each*b.Workers);now+=ms/1000;b.Update(now,ms,s,500,0,true,managed,told<0?limit:told,managedLimit);}return b;
 }
 static void Capped()
 {
  var vsync=Play(60,60,6,.1,30);Check(vsync.Workers==vsync.Ceiling&&vsync.UploadMilliseconds>=1,"VSync at the target is not a full computer: "+vsync.Workers);
  Check(Play(144,60,6,.1,30).Workers==11,"a target above the screen is not pressure");Check(Play(60,0,6,.1,5).Workers==11,"many cores are in use within five seconds");
  Check(Play(60,60,22,.1,60).Workers==1,"a slow game keeps one worker");
  // Workers that cost time push the frame over the target; the budget has to come back and must not stay there.
  double over=0,all=0;var s=new LodGraphicsSettings();var b=new LodWorkBudget(24);for(double now=0;now<120;){double ms=Math.Max(1000.0/60,12+b.Workers);now+=ms/1000;b.Update(now,ms,s,500,0,true,1000,60);all+=ms;if(ms>1000.0/60*1.06)over+=ms;}
  Check(over/all<.25&&b.Workers>=3&&b.Workers<=7,"balance around the target: "+(over/all).ToString("0.00")+" workers "+b.Workers);
  Check(Play(60,60,6,.1,30,6000000000L).Workers==1&&Play(60,60,6,.1,30,6000000000L,16L<<30).Workers==11,"memory limit follows the computer");
 }
 static void Main(){int available=0;for(int frame=0;frame<12;frame++)if(!LodWorkBudget.ReserveObjectSlot(1,frame,true,0))available++;Check(available==8,"single worker terrain fairness");Check(!LodWorkBudget.ReserveObjectSlot(8,0,true,2),"inflight object already owns a slot");var settings=new LodGraphicsSettings();var budget=new LodWorkBudget(24);
 for(int i=0;i<20;i++)budget.Update(i,8,settings,256,0,true,1700000000);
 Check(budget.Workers>2&&budget.Workers<=11,"adaptive multicore expansion");int previous=budget.Workers;
 for(int i=20;i<50;i++)budget.Update(i,90,settings,256,40,false,1000000);
 Check(budget.Workers<previous,"frame/upload backpressure");
 var loading=new LodWorkBudget(24);for(int i=0;i<40;i++)loading.Update(i,26,settings,98,0,true,1700000000);Check(loading.Workers==1,"loading does not override gameplay frame pressure");var fastSettings=new LodGraphicsSettings{GenerationPerformance=2};var maxSettings=new LodGraphicsSettings{GenerationPerformance=3};var fast=new LodWorkBudget(24);var maximum=new LodWorkBudget(24);fast.Update(0,8,fastSettings,256,0,true,1000);maximum.Update(0,8,maxSettings,256,0,true,1000);Check(fast.Ceiling<maximum.Ceiling,"Fast and Maximum are distinct");var small=new LodWorkBudget(2);for(int i=0;i<20;i++)small.Update(i,8,settings,256,0,true,1000);Check(small.Workers==1,"small CPU reserve");
 Capped();
 settings.AutoWorkers=false;settings.Workers=24;settings.GenerationPerformance=3;var round=LodGraphicsSettings.Parse(settings.Canonical);Check(!round.AutoWorkers&&round.Workers==24,"manual settings persistence");
 Check(LodGraphicsSettings.Parse("IWE-LOD-1\nworkers=2\n").AutoWorkers,"legacy settings load with Auto");
 var oracle=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141)));var samples=new LodSurfaceSamples(oracle);foreach(long x in new long[]{-16384,-10001,0,10544,32768})foreach(long z in new long[]{-10000,0,5255}){Check(samples.Material(x,z)==(byte)oracle.Column(x,z).Surface,"lazy material oracle");Check(samples.Height(x,z)==oracle.Sample(x,z).Height,"lazy height oracle");Check(samples.Biome(x,z)==(byte)oracle.Biome(x,z),"lazy biome oracle");}
 var timings=new LodStageTimings();var tasks=new Task<int>[8];for(int i=0;i<tasks.Length;i++)tasks[i]=timings.Run("test",()=>42,CancellationToken.None);Task.WaitAll(tasks);Check(timings.Summary.Contains("count=8"),"timing completion accounting");
 var tracker=new LodRebuildTracker<int>();tracker.Begin(new[]{1,2,3});tracker.Complete(1);tracker.Retain(new System.Collections.Generic.HashSet<int>{1,2});Check(tracker.Completed==1&&tracker.Retired==1&&tracker.Pending==1,"retired is not completed");Console.WriteLine("PASS PP11 adaptive budgeting, backpressure, settings, timing, rebuild accounting");}
}
