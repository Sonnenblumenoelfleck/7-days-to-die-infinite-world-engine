using System;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Generation;
class TestPreview11 {
 static void Check(bool condition,string text){if(!condition)throw new Exception(text);}
 static void Main(){int available=0;for(int frame=0;frame<12;frame++)if(!LodWorkBudget.ReserveObjectSlot(1,frame,true,0))available++;Check(available==8,"single worker terrain fairness");Check(!LodWorkBudget.ReserveObjectSlot(8,0,true,2),"inflight object already owns a slot");var settings=new LodGraphicsSettings();var budget=new LodWorkBudget(24);
 for(int i=0;i<20;i++)budget.Update(i,8,settings,256,0,true,1700000000);
 Check(budget.Workers>2&&budget.Workers<=11,"adaptive multicore expansion");int previous=budget.Workers;
 for(int i=20;i<50;i++)budget.Update(i,90,settings,256,40,false,1000000);
 Check(budget.Workers<previous,"frame/upload backpressure");
 var loading=new LodWorkBudget(24);for(int i=0;i<40;i++)loading.Update(i,26,settings,98,0,true,1700000000);Check(loading.Workers==1,"loading does not override gameplay frame pressure");var fastSettings=new LodGraphicsSettings{GenerationPerformance=2};var maxSettings=new LodGraphicsSettings{GenerationPerformance=3};var fast=new LodWorkBudget(24);var maximum=new LodWorkBudget(24);fast.Update(0,8,fastSettings,256,0,true,1000);maximum.Update(0,8,maxSettings,256,0,true,1000);Check(fast.Ceiling<maximum.Ceiling,"Fast and Maximum are distinct");var small=new LodWorkBudget(2);for(int i=0;i<20;i++)small.Update(i,8,settings,256,0,true,1000);Check(small.Workers==1,"small CPU reserve");
 settings.AutoWorkers=false;settings.Workers=24;settings.GenerationPerformance=3;var round=LodGraphicsSettings.Parse(settings.Canonical);Check(!round.AutoWorkers&&round.Workers==24,"manual settings persistence");
 Check(LodGraphicsSettings.Parse("IWE-LOD-1\nworkers=2\n").AutoWorkers,"legacy settings load with Auto");
 var oracle=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141)));var samples=new LodSurfaceSamples(oracle);foreach(long x in new long[]{-16384,-10001,0,10544,32768})foreach(long z in new long[]{-10000,0,5255}){Check(samples.Material(x,z)==(byte)oracle.Column(x,z).Surface,"lazy material oracle");Check(samples.Height(x,z)==oracle.Sample(x,z).Height,"lazy height oracle");Check(samples.Biome(x,z)==(byte)oracle.Biome(x,z),"lazy biome oracle");}
 var timings=new LodStageTimings();var tasks=new Task<int>[8];for(int i=0;i<tasks.Length;i++)tasks[i]=timings.Run("test",()=>42,CancellationToken.None);Task.WaitAll(tasks);Check(timings.Summary.Contains("count=8"),"timing completion accounting");
 var tracker=new LodRebuildTracker<int>();tracker.Begin(new[]{1,2,3});tracker.Complete(1);tracker.Retain(new System.Collections.Generic.HashSet<int>{1,2});Check(tracker.Completed==1&&tracker.Retired==1&&tracker.Pending==1,"retired is not completed");Console.WriteLine("PASS PP11 adaptive budgeting, backpressure, settings, timing, rebuild accounting");}
}
