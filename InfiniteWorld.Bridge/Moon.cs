using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>Connects the plan of the blood moon, which the server keeps, with the patch of the game in the terrain module.</summary>
 public static class Moon
 {
  /// <summary>Null on a client and while no world runs; then the game plans as usual.</summary>
  public static volatile MoonPlan Plan;
  /// <summary>Set once the only place where the game chooses a day asks the plan. Without it IWE plans nothing.</summary>
  public static volatile bool Connected;
  public static int Day(World w){return GameUtils.WorldTimeToDays(w.worldTime);}
  /// <summary>Before the warning of the game, or before the evening if there is none.</summary>
  public static bool Open(World w){int hour=GameUtils.WorldTimeToHours(w.worldTime),warning=World.BloodMoonWarningHour;return hour<(warning>=0?warning:18);}
 }
}
