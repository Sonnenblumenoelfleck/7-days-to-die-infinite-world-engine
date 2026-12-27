using System;using System.Reflection;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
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
   try{string n=animal.GetType().Name.ToLowerInvariant();var kind=n.Contains("snake")?AnimalKind.Reptile:n.Contains("rabbit")||n.Contains("chicken")?AnimalKind.Small:n.Contains("wolf")||n.Contains("bear")||n.Contains("lion")||n.Contains("coyote")||n.Contains("vulture")?AnimalKind.Predator:AnimalKind.Grazer;var p=Place(animal.position,world.worldTime);
    return SeasonClimate.Appears(SeasonClimate.Activity(c.Record,p.Biome,kind,p.Hour),AdvancedWorldAdapter.Source.Terrain.Profile.Seed,(long)Math.Floor((double)animal.position.x),(long)Math.Floor((double)animal.position.z),world.worldTime);}
   catch(Exception e)when(FaultPolicy.Handleable(e)){c.Fault("animals",e);return true;}
  }
#endif
 }
#if IWE_TERRAIN_CLIENT
 /// <summary>
 /// Weather of the game around the local player. The game has override values for its weather console command. They are used only if they exist
 /// under the expected name and type and hold the expected idle value; every part is checked on its own and reported as not connected otherwise.
 /// If somebody else uses an override, for example the console command, it is left alone. Release puts the idle values back.
 /// </summary>
 internal sealed class NativeWeather
 {
  private sealed class Channel
  {
   public readonly string Name;private readonly FieldInfo field;private readonly MethodInfo read;private readonly float idle;private bool own;private float written;public readonly bool Connected;public bool Foreign;
   public Channel(Type weather,string name,string field,float idle,string getter)
   {
    Name=name;this.idle=idle;if(weather==null)return;const BindingFlags all=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;this.field=weather.GetField(field,all);if(this.field==null||!this.field.IsStatic||this.field.FieldType!=typeof(float)||this.field.IsInitOnly||this.field.IsLiteral||Math.Abs((float)this.field.GetValue(null)-idle)>.0001f)return;
    if(getter!=null){read=weather.GetMethod(getter,all,null,Type.EmptyTypes,null);if(read==null||read.ReturnType!=typeof(float))return;}Connected=true;
   }
   /// <summary>Value of the game without the override. False if the override belongs to somebody else.</summary>
   public bool Normal(object manager,out float value)
   {
    value=0;if(!Connected)return false;float now=(float)field.GetValue(null);if(now!=(own?written:idle)){own=false;Foreign=Math.Abs(now-idle)>.0001f;if(Foreign)return false;}Foreign=false;field.SetValue(null,idle);
    try{value=read==null?0:(float)read.Invoke(read.IsStatic?null:manager,null);}finally{if(own)field.SetValue(null,written);}return !float.IsNaN(value)&&!float.IsInfinity(value);
   }
   public void Write(float v){if(!Connected||Foreign)return;written=v;own=true;field.SetValue(null,v);}
   public void Release(){if(!own)return;own=false;if((float)field.GetValue(null)==written)field.SetValue(null,idle);}
  }
  private readonly Channel temperature,rain,snowfall,snow;private readonly Channel[] all;private readonly MemberInfo instance;public readonly string Status;
  public NativeWeather()
  {
   var t=typeof(GameManager).Assembly.GetType("WeatherManager",false);temperature=new Channel(t,"temperature","forceTemperature",-100,"GetCurrentTemperatureValue");rain=new Channel(t,"rain","forceRain",-1,"GetCurrentRainfallValue");snowfall=new Channel(t,"snowfall","forceSnowfall",-1,"GetCurrentSnowfallValue");snow=new Channel(t,"snow-cover","forceSnow",-1,null);all=new[]{temperature,rain,snowfall,snow};
   if(t!=null)instance=(MemberInfo)t.GetField("Instance",BindingFlags.Public|BindingFlags.Static)??t.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static);string s="";foreach(var c in all)s+=" "+c.Name+"="+(c.Connected?"connected":"unavailable");Status=s.Trim()+" fog=unavailable foliage=unavailable";
  }
  private object Manager(){var f=instance as FieldInfo;return f!=null?f.GetValue(null):instance==null?null:((PropertyInfo)instance).GetValue(null,null);}
  public void Apply(SeasonRecord s,SeasonPlace place)
  {
   var manager=Manager();if(manager==null)return;float f;double celsius=double.NaN;
   // The game counts in degrees Fahrenheit.
   if(temperature.Normal(manager,out f)&&f>-99&&f<200){celsius=SeasonClimate.Temperature(s,place,(f-32)/1.8);temperature.Write((float)(celsius*1.8+32));}
   float r,w;if(!double.IsNaN(celsius)&&rain.Normal(manager,out r)&&snowfall.Normal(manager,out w)){double a=Math.Max(0,Math.Min(1,r)),b=Math.Max(0,Math.Min(1,w));SeasonClimate.Fall(s,place.Biome,celsius,ref a,ref b);rain.Write((float)a);snowfall.Write((float)b);}
   // Snow country has its own snow. Elsewhere the cover is a picture only and disappears with the seasons.
   if(snow.Normal(manager,out f)){double cover=place.Biome==SeasonBiome.Snow?0:SeasonClimate.SnowCover(s,place);if(cover>0)snow.Write((float)cover);else snow.Release();}
  }
  public void Release(){foreach(var c in all)try{c.Release();}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEASONS_RELEASE",e);}}
 }
 /// <summary>Follows the server once a second. Off, disconnected or faulted: overrides released, then nothing more to do.</summary>
 public sealed class SeasonView:MonoBehaviour
 {
  private static SeasonView shared;private NativeWeather weather;private bool applied,failed;private float next;private Season last;
  public static string Status{get{var world=GameManager.Instance==null?null:GameManager.Instance.World;var s=world==null?null:Seasons.Now(world.worldTime);return "Seasons "+(s==null?"off":s.Season+" day "+s.DayOfCycle+"/"+s.CycleDays)+(shared!=null&&shared.failed?" faulted":"")+(shared==null||shared.weather==null?"":" | "+shared.weather.Status);}}
  public static void Install(){if(shared!=null)return;var go=new GameObject("IWE Seasons");DontDestroyOnLoad(go);shared=go.AddComponent<SeasonView>();}
  public static void Reset(){if(shared==null)return;shared.Release();shared.failed=false;}
  private void Release(){if(!applied)return;applied=false;weather.Release();GameLog.Info("IWE_SEASONS_RELEASED normal climate");}
  private void Update()
  {
   if(Time.realtimeSinceStartup<next)return;next=Time.realtimeSinceStartup+1;
   try
   {
    if(!Seasons.Client.Active&&!applied)return;var world=GameManager.Instance==null?null:GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();var s=world==null||failed?null:Seasons.Now(world.worldTime);if(s==null||player==null||!AdvancedWorldAdapter.Enabled){Release();return;}
    if(weather==null){weather=new NativeWeather();GameLog.Info("IWE_SEASONS_WEATHER "+weather.Status);}if(!applied||s.Season!=last){last=s.Season;GameLog.Info("IWE_SEASON "+s.Season+" day="+s.DayOfCycle+"/"+s.CycleDays);}applied=true;weather.Apply(s,NativeSeasons.Place(player.position,world.worldTime));
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEASONS_DISABLED",e);failed=true;Release();}
  }
  private void OnDestroy(){if(weather!=null)weather.Release();if(object.ReferenceEquals(shared,this))shared=null;}
 }
#endif
}
