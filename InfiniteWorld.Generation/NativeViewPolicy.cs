using System;
namespace InfiniteWorld.Generation
{
 // IWE extends both b10 spawn caps and manager rings; server-configured limit
 // remains authoritative. No additional leases or request queues are created.
 public static class NativeViewPolicy
 {
  public const int Minimum=4,Maximum=64,TotalObserverBudget=90000;
  public static int Validate(int value){if(value<Minimum||value>Maximum)throw new ArgumentOutOfRangeException("value");return value;}
  public static int Effective(int requested,int serverLimit){return Math.Min(Validate(requested),Math.Max(Minimum,Math.Min(Maximum,serverLimit)));}
  public static int Admit(int requested,int limit,int occupied,int reserved){int value=Math.Min(Math.Max(Minimum,Math.Min(Maximum,requested)),Math.Max(Minimum,Math.Min(Maximum,limit)));int available=Math.Max(ObserverSquareUpperBound(Minimum),TotalObserverBudget-Math.Max(0,occupied)-Math.Max(0,reserved));while(value>Minimum&&ObserverSquareUpperBound(value)>available)value--;return value;}
  public static int ObserverSquareUpperBound(int value){int width=(Validate(value)+1)*2+1;return width*width;}
 }
}
