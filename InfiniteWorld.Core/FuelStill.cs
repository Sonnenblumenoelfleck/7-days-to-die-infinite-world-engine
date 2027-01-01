using System;using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>One entry of the queue of a fuel still, in the order of work.</summary>
 public struct StillBatch
 {
  public double Left,Each;public int Count,Item,Output,Max;
  /// <summary>left: seconds of the batch in work, below 0 when it is finished and waits for a place. each: seconds of every further one. max: stack size of the product.</summary>
  public StillBatch(double left,double each,int count,int item,int output,int max){Left=left;Each=each;Count=count;Item=item;Output=output;Max=max;}
 }
 public struct StillSlot{public int Item,Count;public StillSlot(int item,int count){Item=item;Count=count;}}
 /// <summary>What the modules of a still change. 1 changes nothing.</summary>
 public struct StillEffect
 {
  /// <summary>Fuel per second of work.</summary>
  public readonly double Fuel;
  public StillEffect(double fuel){if(!(fuel>0&&fuel<=100))throw new ArgumentOutOfRangeException("fuel");Fuel=fuel;}
  public static readonly StillEffect None=new StillEffect(1);
 }
 /// <summary>
 /// The three module slots of a fuel still store items, and nothing else so far: no module is registered, so every content has no effect.
 /// A later module is one call of Register at the start of the mod; the still asks Of before it burns.
 /// </summary>
 public static class StillModules
 {
  public const int Slots=3;private static readonly Dictionary<string,StillEffect> known=new Dictionary<string,StillEffect>(StringComparer.Ordinal);
  public static int Known{get{return known.Count;}}
  public static void Register(string item,StillEffect effect){if(string.IsNullOrEmpty(item))throw new ArgumentException("item");known.Add(item,effect);}
  public static StillEffect Of(IEnumerable<string> items){if(known.Count==0||items==null)return StillEffect.None;double fuel=1;int n=0;foreach(string i in items){StillEffect e;if(i!=null&&known.TryGetValue(i,out e)&&n++<Slots)fuel*=e.Fuel;}return new StillEffect(Math.Max(.01,Math.Min(100,fuel)));}
 }
 public static class FuelStill
 {
  public const string Block="IWE_fuelStill";
  /// <summary>The game finishes a batch only once its time is below 0.</summary>
  private const double Finish=.05;
  /// <summary>
  /// Seconds the fire is needed for, at most "limit": the work of the queue that still finds a place among the products. 0 with an empty queue or a full output.
  /// The game puts a whole batch into the first stack with room for it, otherwise into an empty slot. "output" is used up by the calculation.
  /// </summary>
  public static double Needed(IList<StillBatch> queue,StillSlot[] output,double limit)
  {
   if(queue==null||output==null||!(limit>0))return 0;double sum=0;
   for(int q=0;q<queue.Count;q++)
   {
    var b=queue[q];if(b.Count<=0)continue;if(b.Output<=0||b.Output>b.Max)return Math.Min(limit,sum);
    for(int n=0;n<b.Count;n++)
    {
     int at=-1;for(int i=0;i<output.Length&&at<0;i++)if(output[i].Count>0&&output[i].Item==b.Item&&output[i].Count<=b.Max-b.Output)at=i;for(int i=0;i<output.Length&&at<0;i++)if(output[i].Count<=0)at=i;
     if(at<0)return Math.Min(limit,sum);output[at]=new StillSlot(b.Item,Math.Max(0,output[at].Count)+b.Output);
     sum+=Math.Max(0,n==0&&q==First(queue)?b.Left:b.Each)+Finish;if(sum>=limit)return limit;
    }
   }
   return Math.Min(limit,sum);
  }
  private static int First(IList<StillBatch> queue){for(int i=0;i<queue.Count;i++)if(queue[i].Count>0)return i;return -1;}
  /// <summary>Stacks for "count" pieces of one material.</summary>
  public static IEnumerable<int> Stacks(long count,int max){if(max<1)max=1;for(;count>0;count-=max)yield return (int)Math.Min(max,count);}
 }
}
