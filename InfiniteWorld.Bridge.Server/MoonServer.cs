using System;using System.IO;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge.Server
{
 /// <summary>Plan of the blood moon on the server: start and end of the world, nights that took place, settings from the dashboard.</summary>
 internal static class MoonServer
 {
  private static bool running;
  private static void Report(string where,Exception e){if(e==null)Log.Warning("[IWE] "+where);else ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("bloodmoon",where,"schedule-of-the-game"),e);}
  private static AIDirectorBloodMoonComponent Native(World w){return w==null||w.aiDirector==null?null:w.aiDirector.BloodMoonComponent;}
  public static void Start(string folder,World world)
  {
   Stop();var c=Native(world);if(!RuntimeGuard.Enabled(GameCapability.BloodMoon)||!Moon.Connected||c==null)return;var p=new MoonPlan(new MoonFile(Path.Combine(folder,"bloodmoon.txt")),Report);p.Start((ulong)(uint)world.Seed,Moon.Day(world),c.bmDayLast);running=false;Moon.Plan=p;
   // What the game stored or chose before the plan was there does not count, except for a night that is taking place.
   if(p.Managed&&!p.Record.Waiting&&!c.IsBloodMoonTime(world.worldTime)){p.Advance(Moon.Day(world),Moon.Open(world),false);c.SetDay(p.Record.Next);}Update(world);
   var r=p.Record;GameLog.Info("IWE_BLOODMOON_STARTED mode="+r.Rules.Mode+" next="+r.Next+" held="+r.Held+" gameDay="+c.bmDay+" revision="+r.Revision);
  }
  /// <summary>Every update of the server. The usual case compares three numbers.</summary>
  public static void Update(World world)
  {
   var p=Moon.Plan;var c=Native(world);if(p==null||c==null)return;int today=Moon.Day(world);
   if(c.isBloodMoon){if(!running){running=true;if(p.Began(c.bmDay))GameLog.Info("IWE_BLOODMOON_BEGAN day="+c.bmDay+" planned="+(p.Managed&&p.Record.Next==c.bmDay));}return;}
   if(running){running=false;GameLog.Info("IWE_BLOODMOON_ENDED day="+today);}if(!p.Managed||c.IsBloodMoonTime(world.worldTime))return;
   if(p.Advance(today,Moon.Open(world),false))GameLog.Info("IWE_BLOODMOON_PLANNED next="+p.Record.Next+" today="+today);
   // A blood moon that somebody has set for today takes place. Every other foreign day is replaced, otherwise two plans would compete.
   int next=p.Record.Next;if(c.bmDay!=next&&c.bmDay!=today){GameLog.Info("IWE_BLOODMOON_SET day="+next+" before="+c.bmDay);c.SetDay(next);}
  }
  public static string Configure(MoonRules rules,long? revision)
  {
   var p=Moon.Plan;var world=GameManager.Instance.World;var c=Native(world);if(p==null||c==null)throw new InvalidOperationException("Der Blutmond-Planer ist auf diesem Server nicht verfügbar.");if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");
   int today=Moon.Day(world);bool now=c.isBloodMoon||c.IsBloodMoonTime(world.worldTime);p.Configure(rules,revision.Value,today,Moon.Open(world),now);var r=p.Record;if(!now){if(p.Managed)c.SetDay(r.Next);else c.CalcNextDay(false);}
   GameLog.Info("ADMIN_ACTION actor=admin action=moon_configure mode="+rules.Mode+" interval="+rules.Interval+" minimum="+rules.Minimum+" maximum="+rules.Maximum+" break="+rules.Break+" next="+r.Next+" waiting="+r.Waiting+" revision="+r.Revision);
   return "Gespeichert. "+rules.Explanation+(now?" Die laufende Blutmondnacht geht normal zu Ende; danach gelten die neuen Werte.":r.Next>0?" Nächste: Tag "+r.Next+".":"");
  }
  public static void Stop(){var p=Moon.Plan;Moon.Plan=null;running=false;if(p!=null)GameLog.Info("IWE_BLOODMOON_STOPPED next="+p.Record.Next+" revision="+p.Record.Revision);}
 }
}
