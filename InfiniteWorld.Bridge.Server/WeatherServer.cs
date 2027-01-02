using System;using System.Globalization;using System.IO;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge.Server
{
 /// <summary>
 /// Extreme weather on the server: start and end of the world, the base weather of the game for an event, settings from the dashboard. Players get it through
 /// the weather package of the game like any other weather, so all of them see the same.
 /// </summary>
 internal static class WeatherServer
 {
  private sealed class Country:IExtremeWorld
  {
   public SeasonRecord Season{get{var s=Seasons.Server;return s!=null&&s.Active?s.Record:null;}}
   // The quiet first day of the game and a blood moon stay as they are.
   public bool Busy(SeasonBiome b){if(WeatherManager.inWeatherGracePeriod||Red)return true;var w=Of(b);return w==null||w.stormState!=0;}
  }
  /// <summary>Biomes whose base weather this class has chosen, with the group it set.</summary>
  private static readonly string[] chosen=new string[5];private static ulong next;
  private static void Report(string where,Exception e){if(e==null)Log.Warning("[IWE] "+where);else ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("weather",where,"weather-of-the-game"),e);}
  private static bool Red{get{var d=GameManager.Instance.World==null?null:GameManager.Instance.World.aiDirector;return d!=null&&d.BloodMoonComponent!=null&&d.BloodMoonComponent.BloodMoonActive;}}
  private static WeatherManager.BiomeWeather Of(SeasonBiome b){var m=WeatherManager.Instance;if(m==null||m.biomeWeather==null)return null;foreach(var w in m.biomeWeather){SeasonBiome k;if(w!=null&&w.biomeDefinition!=null&&Seasons.BiomeOf!=null&&Seasons.BiomeOf(w.biomeDefinition.m_BiomeType,out k)&&k==b)return w;}return null;}
  public static void Start(string folder,World world)
  {
   Stop();var s=Seasons.Server;if(s==null||world==null||Seasons.BiomeOf==null)return;Array.Clear(chosen,0,5);next=0;var w=new ExtremeWeather(new ExtremeFile(Path.Combine(folder,"weather.txt")),new Country(),Report);w.Changed+=Happened;w.Start((ulong)(uint)world.Seed,world.worldTime);Seasons.Weather=w;s.Weather=w;
   var r=w.Record;GameLog.Info("IWE_WEATHER_STARTED active="+w.Active+" enabled="+r.Rules.Count(x=>x!=null&&x.Enabled)+" running="+string.Join("+",r.Running.Select(e=>e.Kind.ToString()).ToArray())+" revision="+r.Revision);
  }
  private static void Happened(ExtremeEvent e,bool began)
  {
   next=0;GameLog.Info("IWE_WEATHER_"+(began?"BEGAN":"ENDED")+" event="+e.Kind+" biomes="+e.Biomes+" begin="+e.Begin+" end="+e.End+" admin="+e.ByAdmin);if(!began||!e.Storm)return;
   // One storm of the game with its own warning, length, damage and shelter. Nothing of that is changed or made longer.
   var m=WeatherManager.Instance;int day=GamePrefs.GetInt(EnumGamePrefs.DayNightLength);if(m==null||day<=0)return;float f=60f/day;for(int i=0;i<5;i++){var b=(SeasonBiome)i;var w=e.Hits(b)?Of(b):null;if(w==null||w.stormWorldTime==int.MaxValue||w.stormState!=0)continue;var d=w.biomeDefinition;int build=(int)(d.WeatherGetDuration("stormbuild")*f),storm=(int)(d.WeatherGetDuration("storm")*f);if(storm<=0)continue;w.stormDuration=build+storm;w.stormWorldTime=(int)GameManager.Instance.World.worldTime;GameLog.Info("IWE_WEATHER_STORM biome="+b+" length="+w.stormDuration);}
  }
  public static void Update(World world)
  {
   var e=Seasons.Weather;if(e==null||world==null)return;e.Advance(world.worldTime);ulong now=world.worldTime;if(now<next&&next-now<1000)return;next=now+20;bool active=e.Active,red=Red;
   for(int i=0;i<5;i++)
   {
    var b=(SeasonBiome)i;var sky=active&&!red?e.Sky(b,now):new ExtremeSky();if(!sky.Any&&chosen[i]==null)continue;var w=Of(b);if(w==null)continue;
    if(!sky.Any){chosen[i]=null;if(!red&&w.stormState==0)w.nextRandWorldTime=0;continue;}
    // A storm of the game that is due now, for example the one this event has just ordered, is left to the game.
    if(w.stormState!=0||now<int.MaxValue&&w.stormWorldTime<=(int)now)continue;
    var type=ExtremeType.Of(sky.Main);string group=null;foreach(string g in type.Groups)if(Fits(w.biomeDefinition,g)){group=g;break;}
    string here=w.biomeDefinition.currentWeatherGroup==null?null:w.biomeDefinition.currentWeatherGroup.name;if(group!=null&&here!=group)w.SetWeather(group);chosen[i]=group??here??"";
    // The game neither draws other weather nor begins a storm of its own before the event is over.
    int end=(int)Math.Min(int.MaxValue-1,sky.End);if(w.nextRandWorldTime<end)w.nextRandWorldTime=end;if(w.stormWorldTime<end)w.stormWorldTime=end;
   }
  }
  /// <summary>Groups with an effect on players belong to the storms of the game; an event of IWE never uses them as a mere picture.</summary>
  private static bool Fits(BiomeDefinition d,string name){foreach(var g in d.weatherGroups)if(g.name==name)return string.IsNullOrEmpty(g.buffName);return false;}
  private static ExtremeWeather Ready(){var w=Seasons.Weather;if(w==null||GameManager.Instance.World==null)throw new InvalidOperationException("Extremwetter ist auf diesem Server nicht verfügbar.");return w;}
  public static string Configure(ExtremeKind kind,ExtremeRule rule,long? revision)
  {
   var w=Ready();if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");w.Configure(kind,rule,revision.Value);GameLog.Info("ADMIN_ACTION actor=admin action=weather_configure event="+kind+" enabled="+rule.Enabled+" every="+rule.Every+" hours="+rule.Shortest+"-"+rule.Longest+" pause="+rule.Pause+" intensity="+rule.Intensity+" seasons="+rule.Seasons+" biomes="+rule.Biomes+" revision="+w.Record.Revision);
   string name=WeatherText.Name((int)kind);return "Gespeichert: "+name+(rule.Enabled?w.Active?" eingeschaltet."+(w.Record.Running.Any(e=>e.Kind==kind)?" Das laufende Ereignis behält seine Werte; die neuen gelten ab dem nächsten.":""):" vorgemerkt; es wirkt, sobald die Jahreszeiten eingeschaltet sind.":" ausgeschaltet."+(w.Record.Running.Any(e=>e.Kind==kind)?" Das laufende Ereignis geht noch zu Ende.":""));
  }
  public static string Begin(ExtremeKind kind,int biomes,int hours)
  {
   var w=Ready();var e=w.StartNow(kind,biomes,hours);GameLog.Info("ADMIN_ACTION actor=admin action=weather_start event="+kind+" biomes="+e.Biomes+" hours="+(e.End-e.Begin)/1000);return WeatherText.Name((int)kind)+" beginnt jetzt: "+WeatherText.Biomes(e.Biomes)+", "+(e.End-e.Begin)/1000+" Spielstunden. Es wird allmählich stärker.";
  }
  public static string End(ExtremeKind kind)
  {
   var w=Ready();var e=w.EndNow(kind);GameLog.Info("ADMIN_ACTION actor=admin action=weather_end event="+kind+" end="+e.End);return WeatherText.Name((int)kind)+" klingt ab und ist in "+((e.End-GameManager.Instance.World.worldTime)/1000.0).ToString("0.#",CultureInfo.GetCultureInfo("de-DE"))+" Spielstunden vorbei.";
  }
  public static void Stop(){var w=Seasons.Weather;Seasons.Weather=null;if(Seasons.Server!=null)Seasons.Server.Weather=null;if(w!=null){w.Stop();GameLog.Info("IWE_WEATHER_STOPPED running="+w.Record.Running.Length+" revision="+w.Record.Revision);}}
 }
}
