// Fuel use, work and module slots of the fuel still without the game.
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
static class FuelStillTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+what);}}
 static bool Near(double a,double b,double d=.11){return Math.Abs(a-b)<=d;}
 const int Gas=7;static StillBatch B(double left,int count,double each=300){return new StillBatch(left,each,count,Gas,2500,10000);}
 static StillSlot[] Out(params int[] counts){return counts.Select(c=>new StillSlot(c<0?99:c==0?0:Gas,Math.Abs(c))).ToArray();}
 static double Need(StillSlot[] o,double limit,params StillBatch[] q){return FuelStill.Needed(q,o,limit);}
 // The queue of the game, as its IL does it (HandleRecipeQueue and AddToItemStackArray), with the limit of the still in front.
 sealed class Still
 {
  public List<StillBatch> Queue=new List<StillBatch>();public StillSlot[] Output=Out(0,0,0,0,0,0);public double Fuel,Burned;public bool Fire=true;public long Made;
  public void Tick(double dt)
  {
   if(!Fire)return;double t=Math.Min(dt,Fuel);double need=FuelStill.Needed(Queue,(StillSlot[])Output.Clone(),t);if(need>0){Fuel-=need;Burned+=need;}
   if(Queue.Count>0)
   {
    var b=Queue[0];if(b.Left>=0){b.Left-=need;Queue[0]=b;}
    while(Queue.Count>0&&Queue[0].Left<0)
    {
     b=Queue[0];int at=Array.FindIndex(Output,s=>s.Count>0&&s.Item==b.Item&&s.Count+b.Output<=b.Max);if(at<0)at=Array.FindIndex(Output,s=>s.Count==0);if(at<0)break;
     Output[at]=new StillSlot(b.Item,Output[at].Count+b.Output);Made+=b.Output;double rest=b.Left;b.Count--;b.Left+=b.Each;if(b.Count==0){Queue.RemoveAt(0);if(Queue.Count>0){var n=Queue[0];n.Left+=Math.Min(0,rest);Queue[0]=n;}}else Queue[0]=b;
    }
   }
   if(Fuel<=0)Fire=false;
  }
 }
 static int Main()
 {
  Check(Need(Out(0,0,0,0,0,0),1000)==0,"idle");Check(Need(Out(0),50,B(300,1))==50,"limit");Check(Near(Need(Out(0),1000,B(300,1)),300),"one batch");Check(Near(Need(Out(0),9999,B(120,3)),720,.2),"three batches, one begun");
  Check(Need(Out(10000,10000),1000,B(300,1))==0&&Need(Out(-5),1000,B(300,1))==0&&Need(Out(7501),1000,B(300,1))==0,"no place");Check(Near(Need(Out(7500),1000,B(300,5)),300),"place for one");Check(Near(Need(Out(5000,-3,0),9999,B(300,20)),300*6,.5),"place for six");
  Check(Need(Out(0),1000,B(-4,1))>0&&Need(Out(0),1000,B(-4,1))<.1,"finished batch takes no fire, but leaves");Check(Need(Out(10000),1000,B(-4,1))==0,"finished batch waits");Check(Near(Need(Out(0,0),9999,B(0,0),B(10,1),B(300,1)),310,.2),"empty entry in the queue");
  Check(Need(null,10,B(1,1))==0&&FuelStill.Needed(null,Out(0),10)==0&&Need(Out(0),double.NaN,B(1,1))==0&&Need(Out(0),-3,B(1,1))==0,"odd input");Check(Need(Out(0),100,new StillBatch(10,10,1,Gas,20000,10000))==0,"product larger than a stack");
  // Whole work in steps of any length: the same product for the same fuel, nothing free, nothing lost.
  foreach(double step in new[]{.05,.5,7,61,299,300,301,5000})
  {
   var s=new Still{Fuel=2000};s.Queue.Add(B(300,4));for(double t=0;t<6000;t+=step){s.Tick(step);}Check(s.Made==10000&&s.Queue.Count==0&&Near(s.Burned,1200,step<1?1201*.06:1),"step "+step+" made "+s.Made+" burned "+s.Burned);Check(s.Fire,"stays lit, without using fuel");double left=s.Fuel;for(int i=0;i<1000;i++)s.Tick(step);Check(s.Fuel==left,"idle is free");
  }
  {var s=new Still{Fuel=450};s.Queue.Add(B(300,3));for(int i=0;i<2000;i++)s.Tick(1);Check(s.Made==2500&&!s.Fire&&s.Queue[0].Count==2&&Near(s.Queue[0].Left,150,1),"out of fuel "+s.Queue[0].Left);s.Fuel=1000;for(int i=0;i<2000;i++)s.Tick(1);Check(s.Made==2500,"no fire, no work");s.Fire=true;for(int i=0;i<2000;i++)s.Tick(1);Check(s.Made==7500&&Near(s.Burned,900,1),"goes on where it was "+s.Burned);}
  {var s=new Still{Fuel=1e6,Output=Out(10000,10000,10000,10000,10000,7500)};s.Queue.Add(B(300,50));s.Tick(900000);Check(s.Made==2500&&Near(s.Burned,300),"full output burned "+s.Burned);s.Output[0]=new StillSlot();s.Tick(.05);Check(s.Made==2500,"no free batches after taking gas");s.Tick(1e6);Check(s.Made==12500&&Near(s.Burned,1500,1),"four more "+s.Burned);}
  // Modules: nothing is registered, so no content changes anything.
  Check(StillModules.Slots==3&&StillModules.Known==0&&StillModules.Of(new[]{"ammoGasCan","modGunScopeSmall",null}).Fuel==1&&StillModules.Of(null).Fuel==1,"modules are neutral");
  StillModules.Register("testModule",new StillEffect(.5));Check(StillModules.Of(new[]{"testModule","other"}).Fuel==.5&&StillModules.Of(new[]{"testModule","testModule","testModule","testModule"}).Fuel==.125,"a later module");foreach(double bad in new[]{0,-1,double.NaN,double.PositiveInfinity}){bool no=false;try{new StillEffect(bad);}catch(ArgumentOutOfRangeException){no=true;}Check(no,"bad effect "+bad);}
  foreach(int n in new[]{0,1,125,126,5000})Check(FuelStill.Stacks(n,125).Sum()==n&&FuelStill.Stacks(n,125).All(c=>c>0&&c<=125),"stacks "+n);
  Console.WriteLine((failures==0?"PASS":"FAIL")+" fuel still checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
