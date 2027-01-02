using System;using System.Reflection;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Effect of the seasons on places and animals. Without active seasons every answer is the normal climate.</summary>
 internal static class NativeSeasons
 {
  internal static SeasonBiome Biome(AdvancedBiome b){return b==AdvancedBiome.Desert?SeasonBiome.Desert:b==AdvancedBiome.Snow?SeasonBiome.Snow:b==AdvancedBiome.Wasteland?SeasonBiome.Wasteland:b==AdvancedBiome.Burnt?SeasonBiome.Burnt:SeasonBiome.Forest;}
  internal static SeasonPlace Place(Vector3 at,ulong time){long x=(long)Math.Floor((double)at.x),z=(long)Math.Floor((double)at.z);return new SeasonPlace(Biome(AdvancedWorldAdapter.Source.Biome(x,z)),at.y,time%24000/1000.0);}
#if IWE_TERRAIN_SERVER
  /// <summary>False if a wild animal stays away at this time of the year. Buildings, quests and enemies are not asked.</summary>
  internal static bool Appears(World world,Entity animal)
  {
   var c=Seasons.Server;if(c==null||!c.Active)return true;
   try{string n=animal.GetType().Name.ToLowerInvariant();var kind=n.Contains("snake")?AnimalKind.Reptile:n.Contains("rabbit")||n.Contains("chicken")?AnimalKind.Small:n.Contains("wolf")||n.Contains("bear")||n.Contains("lion")||n.Contains("coyote")||n.Contains("vulture")?AnimalKind.Predator:AnimalKind.Grazer;
    // The loaded chunk knows its biome. Asking the generator could make the game thread plan the terrain first.
    SeasonBiome here;var known=world.GetBiome((int)Math.Floor((double)animal.position.x),(int)Math.Floor((double)animal.position.z));var p=known!=null&&NativeWeather.Biome(known.m_BiomeType,out here)?new SeasonPlace(here,animal.position.y,world.worldTime%24000/1000.0):Place(animal.position,world.worldTime);
    return SeasonClimate.Appears(SeasonClimate.Activity(c.Record,p.Biome,kind,p.Hour),AdvancedWorldAdapter.Source.Terrain.Profile.Seed,(long)Math.Floor((double)animal.position.x),(long)Math.Floor((double)animal.position.z),world.worldTime);}
   catch(Exception e)when(FaultPolicy.Handleable(e)){c.Fault("animals",e);return true;}
  }
#endif
 }
#if IWE_TERRAIN_SERVER
 /// <summary>
 /// Weather with seasons. The server calculates the final weather values of every biome anew in each frame and sends them to all players. Exactly
 /// these values are changed here, after the calculation and before they are sent. Every player therefore gets the same weather through the normal
 /// package of the game, which itself turns rain into snow at the freezing point. Nothing is stored: without seasons the next frame is unchanged.
 /// </summary>
 public static class NativeWeather
 {
  // Order of the values in WeatherManager.BiomeWeather. Temperature in degrees Fahrenheit, the others in percent.
  private const int Temperature=0,Precipitation=1,Clouds=2,Wind=3,Fog=4;private static readonly double[] rain=new double[5],wind=new double[5],liquid=new double[5];
  /// <summary>Weather of a biome at this moment, 0 to 1. Without active seasons nobody asks.</summary>
  public static double RainAt(SeasonBiome b){return rain[(int)b];}/// <summary>The same without snow: below the freezing point of the game nothing waters a field.</summary>
  public static double LiquidAt(SeasonBiome b){return liquid[(int)b];}public static double WindAt(SeasonBiome b){return wind[(int)b];}
  public static bool Installed{get;private set;}
  public static void Install(Harmony harmony)
  {
   Installed=false;Seasons.BiomeOf=null;if(!RuntimeGuard.Enabled(GameCapability.Seasons)||!AdvancedWorldAdapter.Enabled)return;
   var target=typeof(WeatherManager.BiomeWeather).GetMethod("FrameUpdate",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(bool)},null);RuntimeGuard.RequirePatchTarget(target);
   harmony.Patch(target,postfix:new HarmonyMethod(typeof(NativeWeather).GetMethod("Calculated")));Installed=true;Seasons.BiomeOf=Biome;GameLog.Info("IWE_SEASONS_WEATHER_ARMED temperature=true precipitation=true fog=true snowCover=unavailable");
   // Weather and farming stand alone: if one does not fit the game, the other goes on.
   try{NativeFarming.Install(harmony);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_FARMING_UNAVAILABLE",e);}
  }
  public static bool Biome(BiomeDefinition.BiomeType t,out SeasonBiome b)
  {
   b=SeasonBiome.Forest;switch(t){case BiomeDefinition.BiomeType.PineForest:case BiomeDefinition.BiomeType.Forest:return true;case BiomeDefinition.BiomeType.Snow:b=SeasonBiome.Snow;return true;case BiomeDefinition.BiomeType.Desert:b=SeasonBiome.Desert;return true;case BiomeDefinition.BiomeType.Wasteland:b=SeasonBiome.Wasteland;return true;case BiomeDefinition.BiomeType.burnt_forest:b=SeasonBiome.Burnt;return true;default:return false;}
  }
  /// <summary>__0: true where the weather is calculated, false where it was received.</summary>
  public static void Calculated(WeatherManager.BiomeWeather __instance,bool __0)
  {
   var c=Seasons.Server;if(!__0||c==null||!c.Active)return;
   try
   {
    var world=GameManager.Instance.World;var values=__instance.parameterFinals;SeasonBiome biome;if(world==null||values==null||values.Length<=Fog||__instance.biomeDefinition==null||!Biome(__instance.biomeDefinition.m_BiomeType,out biome))return;
    // The console command of the game has priority over the seasons.
    if(WeatherManager.forceTemperature<=WeatherManager.cForceTempDefault)values[Temperature]=(float)(SeasonClimate.Temperature(c.Record,new SeasonPlace(biome,60,world.worldTime%24000/1000.0),SeasonClimate.Annual(biome,(values[Temperature]-32)/1.8))*1.8+32);
    // Storms are announced events of the game and keep their strength.
    if(__instance.stormState==0){values[Precipitation]=Percent(values[Precipitation]*SeasonClimate.Precipitation(c.Record,biome));values[Fog]=Percent(values[Fog]*SeasonClimate.Fog(c.Record,biome));}if(Seasons.Weather!=null)Extreme(Seasons.Weather.Sky(biome,world.worldTime),values,__instance.stormState!=0);rain[(int)biome]=Math.Max(0,Math.Min(1,values[Precipitation]/100));liquid[(int)biome]=values[Temperature]>32?rain[(int)biome]:0;wind[(int)biome]=Math.Max(0,Math.Min(1,values[Wind]/100));
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){c.Fault("weather",e);}
  }
  /// <summary>An event takes the values of the season as its base. During a blood moon or a storm of the game only the temperature acts, because both have a sky of their own.</summary>
  private static void Extreme(ExtremeSky e,float[] values,bool storm)
  {
   if(!e.Any)return;if(WeatherManager.forceTemperature<=WeatherManager.cForceTempDefault)values[Temperature]=(float)(e.Temperature((values[Temperature]-32)/1.8)*1.8+32);if(storm||SkyManager.IsBloodMoonVisible())return;
   values[Precipitation]=Percent(e.Precipitation(values[Precipitation]));values[Fog]=Percent(e.Haze(values[Fog]));values[Wind]=Percent(e.Breeze(values[Wind]));if(e.Rain>values[Clouds]&&e.RainShare>0)values[Clouds]=Percent(values[Clouds]+(e.Rain-values[Clouds])*e.RainShare);
  }
  private static float Percent(double v){return (float)Math.Max(0,Math.Min(100,v));}
 }
#endif
#if IWE_TERRAIN_CLIENT
 /// <summary>The weather comes from the server. The client only shows the season.</summary>
 internal static class SeasonView
 {
  public static string Status{get{var world=GameManager.Instance==null?null:GameManager.Instance.World;var s=world==null?null:Seasons.Now(world.worldTime);return "Seasons "+(s==null?"off":s.Season+" day "+s.DayOfCycle+"/"+s.CycleDays);}}
 }
#endif
}
