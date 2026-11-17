using System;
namespace InfiniteWorld.Generation
{
 // Reviewed b10 RequestToSpawn caps at 12; RequestToSpawnPlayer independently
 // clamps to the advertised server limit and 4..12. No authority bypass.
 public static class NativeViewPolicy
 {
  public const int Minimum=4,Maximum=12;
  public static int Validate(int value){if(value<Minimum||value>Maximum)throw new ArgumentOutOfRangeException("value");return value;}
  public static int Effective(int requested,int serverLimit){return Math.Min(Validate(requested),Math.Max(Minimum,Math.Min(Maximum,serverLimit)));}
  public static int ObserverSquareUpperBound(int value){int width=(Validate(value)+1)*2+1;return width*width;}
 }
}
