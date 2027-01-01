using System;
namespace InfiniteWorld.Core
{
 public struct SeasonPlace{public SeasonBiome Biome;public double Altitude;/// <summary>0 to 24.</summary>
  public double Hour;public SeasonPlace(SeasonBiome biome,double altitude=60,double hour=12){Biome=biome;Altitude=altitude;Hour=hour;}}
 /// <summary>Animal groups that behave differently over the year.</summary>
 public enum AnimalKind:byte{Grazer,Predator,Small,Reptile}
 /// <summary>
 /// Effects of the seasons as pure functions. A null record means "seasons off" and gives the neutral value everywhere, so that callers need no
 /// second path. All curves are continuous; there is no step at the change of a season or of the cycle.
 /// </summary>
 public static class SeasonClimate
 {
  private static double Wave(double progress,double peak){return Math.Cos(2*Math.PI*(progress-peak));}
  /// <summary>1 in the middle of summer, -1 in the middle of winter.</summary>
  public static double Warmth(SeasonRecord s){return s==null?0:Wave(s.Progress,.375);}
  private static double Day(double hour){return .5+.5*Math.Cos((hour-14)*Math.PI/12);}
  private static double Clamp(double v,double a,double b){return Math.Max(a,Math.Min(b,v));}
  /// <summary>Difference in degrees Celsius to the normal climate of the place.</summary>
  public static double Offset(SeasonRecord s,SeasonPlace p)
  {
   if(s==null)return 0;double w=Warmth(s),amplitude=p.Biome==SeasonBiome.Forest?14:p.Biome==SeasonBiome.Desert?10:p.Biome==SeasonBiome.Snow?6:8;double high=Clamp((p.Altitude-100)/100,0,1);
   double v=amplitude*w*(w>0?1-.35*high:1+.25*high);if(p.Biome==SeasonBiome.Desert)v+=Math.Max(0,w)*4*Day(p.Hour);else v-=Math.Max(0,-w)*3*(1-Day(p.Hour));return v;
  }
  /// <summary>
  /// The game keeps every biome at its summer weather all year (forest 24 to 27 degrees). The seasons swing around the mean of a year, which lies
  /// below that. Without this step the forest would reach 40 degrees in summer and never freeze in winter.
  /// </summary>
  public static double Annual(SeasonBiome b,double native){return native-(b==SeasonBiome.Forest?12.5:b==SeasonBiome.Desert?8:b==SeasonBiome.Snow?3:5);}
  /// <summary>Share of full sunlight at an hour of the day, 0 to 1.</summary>
  public static double Sun(double hour){double h=Math.Abs(hour-13);return h>=9?0:Math.Cos(h*Math.PI/18);}
  /// <summary>
  /// Temperature with season. The deserts stay above freezing by day, snow country stays cold in summer. These limits never make a place warmer
  /// or colder than it is without seasons.
  /// </summary>
  public static double Temperature(SeasonRecord s,SeasonPlace p,double normal)
  {
   if(s==null||double.IsNaN(normal)||double.IsInfinity(normal))return normal;double t=normal+Offset(s,p);
   if(p.Biome==SeasonBiome.Desert){double floor=Math.Min(normal,1+4*Day(p.Hour)-(1-Day(p.Hour))*12);t=Math.Max(t,floor);if(p.Hour>=7&&p.Hour<=20)t=Math.Max(t,Math.Min(normal,.5));}
   if(p.Biome==SeasonBiome.Snow)t=Math.Min(t,Math.Max(normal,2));return Clamp(t,Math.Min(normal,-45),Math.Max(normal,55));
  }
  /// <summary>Factor on the precipitation the weather of the game has at the moment. It never starts rain by itself.</summary>
  public static double Precipitation(SeasonRecord s,SeasonBiome b){if(s==null)return 1;double v=.5*(Math.Cos(4*Math.PI*(s.Progress-.125))),part=b==SeasonBiome.Forest?1:b==SeasonBiome.Desert?.4:b==SeasonBiome.Snow?.5:.7;return 1+part*(.6*v-.12*Warmth(s));}
  public static double Fog(SeasonRecord s,SeasonBiome b){if(s==null)return 1;return 1+(b==SeasonBiome.Desert?.15:.5)*Wave(s.Progress,.625);}
  /// <summary>Share of precipitation that falls as snow, by temperature. Smooth between -1 and 2 degrees.</summary>
  public static double SnowShare(double temperature){double v=Clamp((2-temperature)/3,0,1);return v*v*(3-2*v);}
  /// <summary>Rain and snowfall of the game (0 to 1 each) with season. The total changes by the factor, the kind by the temperature.</summary>
  public static void Fall(SeasonRecord s,SeasonBiome b,double temperature,ref double rain,ref double snow){if(s==null)return;double total=Clamp((rain+snow)*Precipitation(s,b),0,1),share=SnowShare(temperature);rain=total*(1-share);snow=total*share;}
  /// <summary>Snow on the ground as presentation, 0 to 1. Never a block.</summary>
  public static double SnowCover(SeasonRecord s,SeasonPlace p){if(s==null||p.Biome==SeasonBiome.Desert)return 0;double v=Clamp((-Warmth(s)-.45)/.45,0,1);return v*v*(3-2*v)*(p.Biome==SeasonBiome.Forest?.8:p.Biome==SeasonBiome.Snow?1:.45);}
  /// <summary>Share of autumn colour and of missing leaves in deciduous plants, 0 to 1.</summary>
  public static void Foliage(SeasonRecord s,SeasonBiome b,out double autumn,out double bare){autumn=bare=0;if(s==null||b==SeasonBiome.Desert||b==SeasonBiome.Burnt)return;double p=s.Progress;double a=Clamp(1-Math.Abs(p-.66)/.12,0,1),q=Clamp((p-.68)/.10,0,1)*(1-Clamp((p-.96)/.04,0,1));autumn=a*a*(3-2*a);bare=q*q*(3-2*q);}
  /// <summary>
  /// Share of the usual wild animals, .25 to 1. The seasons only make animals rarer; where and when they appear remains a decision of the game.
  /// </summary>
  public static double Activity(SeasonRecord s,SeasonBiome b,AnimalKind kind,double hour)
  {
   if(s==null)return 1;double w=Warmth(s);
   if(b==SeasonBiome.Desert){double heat=Math.Max(0,w)*Day(hour);return Clamp(1-(kind==AnimalKind.Reptile?.25:.6)*heat-(kind==AnimalKind.Reptile?.5*Math.Max(0,-w):0),.25,1);}
   double cold=Math.Max(0,-w)*(b==SeasonBiome.Snow?.5:1);return Clamp(1-cold*(kind==AnimalKind.Reptile?.75:kind==AnimalKind.Small?.55:kind==AnimalKind.Grazer?.45:.15),.25,1);
  }
  /// <summary>Repeatable decision for one animal: same world, place and hour give the same answer.</summary>
  public static bool Appears(double activity,long seed,long x,long z,ulong worldTime){if(activity>=1)return true;unchecked{ulong n=(ulong)(x>>3)*0x9e3779b97f4a7c15UL^(ulong)(z>>3)*0xbf58476d1ce4e5b9UL^(ulong)seed^worldTime/1000*0x94d049bb133111ebUL;n=(n^(n>>30))*0xbf58476d1ce4e5b9UL;n=(n^(n>>27))*0x94d049bb133111ebUL;n^=n>>31;return (n>>11)*(1.0/9007199254740992.0)<activity;}}
 }
 public enum ClimateZone:byte{Temperate,Hot,Cold,Damaged}
 /// <summary>Everything a later farming system needs to know about a place. Neutral if the seasons are off.</summary>
 public struct GrowingConditions
 {
  public bool Seasonal;public Season Season;public SeasonBiome Biome;public ClimateZone Zone;public double Temperature,FrostRisk,Growth;
  /// <summary>normal: temperature in degrees Celsius without seasons.</summary>
  public static GrowingConditions At(SeasonRecord s,SeasonPlace p,double normal)
  {
   var g=new GrowingConditions{Biome=p.Biome,Zone=p.Biome==SeasonBiome.Desert?ClimateZone.Hot:p.Biome==SeasonBiome.Snow?ClimateZone.Cold:p.Biome==SeasonBiome.Forest?ClimateZone.Temperate:ClimateZone.Damaged,Temperature=normal,Growth=1};if(s==null)return g;
   g.Seasonal=true;g.Season=s.Season;g.Temperature=SeasonClimate.Temperature(s,p,normal);g.FrostRisk=Math.Max(0,Math.Min(1,(4-g.Temperature)/8));double t=g.Temperature,warm=Math.Max(0,Math.Min(1,(t-2)/14)),hot=Math.Max(0,Math.Min(1,(t-34)/14));g.Growth=Math.Max(0,Math.Min(1.25,1.25*warm*(1-.7*hot)));return g;
  }
 }
}
