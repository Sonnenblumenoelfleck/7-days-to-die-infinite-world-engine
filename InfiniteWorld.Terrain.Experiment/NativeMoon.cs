using System;using System.Reflection;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// The game chooses the day of its next blood moon in one method. Where IWE keeps the plan, the answer comes from there instead, so two plans never
 /// exist side by side. Dusk, dawn, warning, sky, hordes and their end remain those of the game.
 /// </summary>
 public static class NativeMoon
 {
  private static int failed;
  public static void Install(Harmony harmony)
  {
   Moon.Connected=false;if(!RuntimeGuard.Enabled(GameCapability.BloodMoon))return;var next=typeof(AIDirectorBloodMoonComponent).GetMethod("CalcNextDay",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(bool)},null);
   RuntimeGuard.RequirePatchTarget(next);harmony.Patch(next,prefix:new HarmonyMethod(typeof(NativeMoon).GetMethod("Choose")));Moon.Connected=true;GameLog.Info("IWE_BLOODMOON_ARMED");
  }
  public static bool Choose(AIDirectorBloodMoonComponent __instance)
  {
   var plan=Moon.Plan;if(plan==null||!plan.Managed)return true;
   try{var w=__instance.Director.World;plan.Advance(Moon.Day(w),Moon.Open(w),false);__instance.SetDay(plan.Record.Next);return false;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){if(failed++==0)new GameLog().Error("IWE_BLOODMOON_PLAN",e);return true;}
  }
 }
}
