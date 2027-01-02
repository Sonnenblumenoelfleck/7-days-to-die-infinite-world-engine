using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>How a plant reacts to climate. Free plants (wild growth, decoration) keep the rules of the game.</summary>
 public enum PlantKind:byte{Free,Crop,Mushroom,Tree,Arid,Cold}
 public enum GrowthState:byte{Normal,Slow,Stopped,Frost}
 /// <summary>Main reason why a plant does not grow at full speed. The numbers are part of the message to clients.</summary>
 public enum GrowthCause:byte{None,Winter,Cold,Frost,Heat,Biome,FrostDamage,Leaking,NoRoom,NoPower,NoHeating,NoCooling,Waiting,Dark,Night,LampOnly,HeatDamage,/// <summary>Long hard frost has killed the plant. It stays until somebody takes it away.</summary>
  Dead,/// <summary>A lamp hangs above the plant, but it is off or has no power.</summary>
  LampOff,/// <summary>Too long without rain.</summary>
  Dry,/// <summary>Below a roof the soil only gets what somebody brings there.</summary>
  NoWater,/// <summary>Recovers from a drought.</summary>
  DryStress}
 public struct Growth
 {
  /// <summary>1 is the speed of the game without seasons.</summary>
  public double Factor,Temperature;public GrowthCause Cause;/// <summary>The parts of the growth formula. Without the formula Source is Game and the parts have no meaning.</summary>
  public double Warm,Light,Water;public LightSource Source;
  public Growth(double factor,double temperature,GrowthCause cause){Factor=factor;Temperature=temperature;Cause=cause;Warm=Light=Water=0;Source=LightSource.Game;Scorched=Watered=Mild=false;Thirst=0;}
  /// <summary>Frost or heat harms only through the temperature, never because it is dark.</summary>
  public bool Scorched;/// <summary>The rule for water is in force; Water then says how much of it the plant gets.</summary>
  public bool Watered;/// <summary>Drought stress per world hour: above 0 it grows, below 0 the plant recovers.</summary>
  public double Thirst;/// <summary>Under the open sky drought alone does not kill.</summary>
  public bool Mild;public bool Alive{get{return Source==LightSource.Game?Factor>0:Warm>0;}}
  public GrowthState State{get{return Temperature<0&&Factor<=0?GrowthState.Frost:Factor<=0?GrowthState.Stopped:Factor<.95?GrowthState.Slow:GrowthState.Normal;}}
 }
 /// <summary>
 /// What a plant endures. Too cold to grow is not the same as harm: stress begins only below Critical. Hours: world hours just below it until the
 /// plant is dead; deeper frost is faster, warmth undoes the stress. So a cold night costs time and some strength, weeks of hard frost the plant.
 /// </summary>
 public sealed class FrostRule
 {
  public readonly double Critical,Hours;public FrostRule(double critical,double hours){if(!(critical>=-60&&critical<=10&&hours>=1&&hours<=10000))throw new ArgumentException("Frost rule");Critical=critical;Hours=hours;}
  private static readonly FrostRule[] kinds={null,new FrostRule(-4,120),new FrostRule(-4,120),new FrostRule(-15,168),new FrostRule(-3,72),new FrostRule(-25,168)};
  // Part of the block name, hardy plants first where one name contains another.
  private static readonly KeyValuePair<string,FrostRule>[] species={Of("gracecorn",-5,120),Of("corn",-2,72),Of("potato",-4,120),Of("pumpkin",-2,72),Of("coffee",-1,48),Of("cotton",-1,60),Of("blueberr",-8,144),Of("hop",-5,120),Of("goldenrod",-7,144),Of("chrysanthemum",-5,120),Of("aloe",-1,48),Of("yucca",-5,96)};
  private static KeyValuePair<string,FrostRule> Of(string name,double critical,double hours){return new KeyValuePair<string,FrostRule>(name,new FrostRule(critical,hours));}
  /// <summary>tag: value of the optional block property IWE_Frost, "critical,hours". Null for wild plants.</summary>
  public static FrostRule Of(string block,PlantKind kind,string tag=null)
  {
   if(kind==PlantKind.Free)return null;if(!string.IsNullOrEmpty(tag)){var p=tag.Split(',');double c,h;if(p.Length==2&&double.TryParse(p[0].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out c)&&double.TryParse(p[1].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out h))try{return new FrostRule(c,h);}catch(ArgumentException){/* keep the rule of the kind */}}
   if(kind!=PlantKind.Tree&&!string.IsNullOrEmpty(block)){string n=block.ToLowerInvariant();foreach(var s in species)if(n.Contains(s.Key))return s.Value;}return kinds[(int)kind];
  }
  /// <summary>Share of the life of a plant that one hour at a temperature takes. At most four times the rate just below the limit.</summary>
  public double PerHour(double t){return t>=Critical?0:Math.Min(4,1+(Critical-t)/6)/Hours;}
 }
 /// <summary>Settings of an administrator, one small text per saved game. Off until somebody switches them on.</summary>
 public sealed class FarmRules
 {
  private const string Header="IWE-FARMING-2",Before="IWE-FARMING-1";public const int MinimumSpeed=25,MaximumSpeed=400,MinimumUse=10,MaximumUse=500;public const double LeastRain=.1,MostRain=50;
  public readonly bool Enabled,ForestOnly,WinterRest,FrostDamage;public readonly int Speed;public readonly long Revision;/// <summary>Rain and irrigation count. Off in every world until somebody switches it on.</summary>
  public readonly bool Water,Drought;/// <summary>Water use of plants in percent.</summary>
  public readonly int Use;/// <summary>Millimetres that one rain must bring to count.</summary>
  public readonly double Rain;
  public FarmRules(bool enabled=false,bool forestOnly=true,bool winterRest=true,bool frostDamage=true,int speed=100,long revision=0,bool water=false,bool drought=true,int use=100,double rain=RainLog.UsualMinimum)
  {
   if(use<MinimumUse||use>MaximumUse)throw new ArgumentOutOfRangeException("use","Water use is "+MinimumUse+" to "+MaximumUse+" percent");if(!(rain>=LeastRain&&rain<=MostRain))throw new ArgumentOutOfRangeException("rain","Rain that counts is "+LeastRain+" to "+MostRain+" mm");Water=water;Drought=drought;Use=use;Rain=Math.Round(rain,1);
   if(speed<MinimumSpeed||speed>MaximumSpeed)throw new ArgumentOutOfRangeException("speed","Growth speed is "+MinimumSpeed+" to "+MaximumSpeed+" percent");if(revision<0)throw new ArgumentOutOfRangeException("revision");
   Enabled=enabled;ForestOnly=forestOnly;WinterRest=winterRest;FrostDamage=frostDamage;Speed=speed;Revision=revision;
  }
  public string Text{get{string b=string.Format(CultureInfo.InvariantCulture,"{0}\nenabled={1}\nforestOnly={2}\nwinterRest={3}\nfrostDamage={4}\nspeed={5}\nrevision={6}\nwater={7}\ndrought={8}\nuse={9}\nrain={10}\n",Header,Bit(Enabled),Bit(ForestOnly),Bit(WinterRest),Bit(FrostDamage),Speed,Revision,Bit(Water),Bit(Drought),Use,Rain);return b+"check="+Check(b)+"\n";}}
  private static int Bit(bool b){return b?1:0;}private static string Check(string body){byte[] b=Encoding.UTF8.GetBytes(body);return BitConverter.ToString(AtomicFile.Hash(b,0,b.Length),0,16).Replace("-","").ToLowerInvariant();}
  public static FarmRules Parse(string text)
  {
   try
   {
    int at=text==null||text.Length>2048?-1:text.LastIndexOf("check=",StringComparison.Ordinal);bool old=at>=0&&text.StartsWith(Before+"\n",StringComparison.Ordinal);if(at<0||!old&&!text.StartsWith(Header+"\n",StringComparison.Ordinal))throw new InvalidDataException("version");if(text.Substring(at)!="check="+Check(text.Substring(0,at))+"\n")throw new InvalidDataException("checksum");
    var v=text.Substring(0,at).Split('\n').Skip(1).Where(l=>l.Length>0).Select(l=>l.Split('=')).ToDictionary(p=>p[0],p=>p[1]);if(v.Count!=(old?6:10))throw new InvalidDataException("fields");Func<string,bool> bit=k=>{if(v[k]!="0"&&v[k]!="1")throw new InvalidDataException(k);return v[k]=="1";};
    return new FarmRules(bit("enabled"),bit("forestOnly"),bit("winterRest"),bit("frostDamage"),int.Parse(v["speed"],NumberStyles.None,CultureInfo.InvariantCulture),long.Parse(v["revision"],NumberStyles.None,CultureInfo.InvariantCulture),!old&&bit("water"),old||bit("drought"),old?100:int.Parse(v["use"],NumberStyles.None,CultureInfo.InvariantCulture),old?RainLog.UsualMinimum:double.Parse(v["rain"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture));
   }
   catch(Exception e)when(!(e is InvalidDataException)&&!(e is OutOfMemoryException)){throw new InvalidDataException("Farming rules are damaged: "+e.GetType().Name,e);}
  }
 }
 /// <summary>Growth of plants by kind, place and time. Pure functions; seasons that are off give the speed of the game everywhere.</summary>
 public static class FarmClimate
 {
  // Middle of the usual weather of each biome in biomes.xml of V3.4, in degrees Celsius: 78, 100, 30, 75 and 80 Fahrenheit.
  private static readonly double[] native={25.6,37.8,-1.1,23.9,26.7};
  private static readonly string[] arid={"yucca","aloe","cactus"},cold={"snowberry"};
  /// <summary>
  /// Kind of a growing block by its name in the game. tag: value of the optional block property IWE_Plant, which other mods can set.
  /// Only what players plant is governed; wild plants of the biomes stay as the game made them.
  /// </summary>
  public static PlantKind Kind(string block,string tag=null)
  {
   PlantKind k;if(!string.IsNullOrEmpty(tag)&&Enum.TryParse(tag,true,out k)&&Enum.IsDefined(typeof(PlantKind),k))return k;if(string.IsNullOrEmpty(block))return PlantKind.Free;string n=block.ToLowerInvariant();
   if(n.StartsWith("treeplanted",StringComparison.Ordinal))return PlantKind.Tree;if(!n.StartsWith("planted",StringComparison.Ordinal)||n.StartsWith("plantedtree",StringComparison.Ordinal))return PlantKind.Free;
   if(n.Contains("mushroom"))return PlantKind.Mushroom;foreach(var a in arid)if(n.Contains(a))return PlantKind.Arid;foreach(var c in cold)if(n.Contains(c))return PlantKind.Cold;return PlantKind.Crop;
  }
  /// <summary>Share of full speed at a temperature, 0 to 1. Continuous.</summary>
  public static double Warmth(PlantProfile plant,double t){var r=plant.Range;if(r==null)return 1;if(t<=r[0])return 0;if(t<r[1])return (t-r[0])/(r[1]-r[0]);if(t<=r[2])return 1;if(t>=r[3])return r[4];return 1-(1-r[4])*(t-r[2])/(r[3]-r[2]);}
  /// <summary>Range of full speed, and the temperature from which only the remainder is left.</summary>
  public static void Good(PlantProfile plant,out double low,out double high){low=plant.Range[1];high=plant.Range[2];}public static double Hot(PlantProfile plant){return plant.Range[3];}
  /// <summary>Speed by temperature alone; formula: with the gain of the best temperature.</summary>
  private static double Speed(PlantProfile plant,double t,bool formula){return plant.Speed*(formula?GrowthFormula.Temperature(plant,t):Warmth(plant,t));}
  /// <summary>Does the plant grow under the open sky of this biome?</summary>
  public static bool AtHome(PlantProfile plant,SeasonBiome b){return plant.Grows(b);}
  /// <summary>State of the seasons at an earlier or later world time, if they ran all the time.</summary>
  public static SeasonRecord At(SeasonRecord now,ulong world){if(now==null||world==now.WorldTime)return now;long d=world>now.WorldTime?(long)(world-now.WorldTime):-(long)(now.WorldTime-world),p=(now.Position+d)%now.CycleTicks;return new SeasonRecord(now.Enabled,now.CycleDays,p<0?p+now.CycleTicks:p,world,now.Revision){Weather=now.Weather};}
  /// <summary>Temperature outside at this place and time with season and extreme weather, in degrees Celsius.</summary>
  public static double Outside(SeasonRecord s,SeasonBiome b,double altitude,ulong world){double hour=world%24000/1000.0,normal=native[(int)b]-4.2*(1-SeasonClimate.Sun(hour));if(s==null)return normal;double t=SeasonClimate.Temperature(s,new SeasonPlace(b,altitude,hour),SeasonClimate.Annual(b,normal));return s.Weather==null?t:s.Weather.Sky(b,world).Temperature(t);}
  private static GrowthCause Judge(PlantProfile plant,double t){return t<0?GrowthCause.Frost:t<plant.Range[1]?GrowthCause.Cold:t>plant.Range[2]?GrowthCause.Heat:GrowthCause.None;}
  /// <summary>
  /// A plant outside. temperature: outside temperature at the place. covered: below a roof or the ground without being in a greenhouse; only
  /// mushrooms gain from that, because a cellar is never as cold or hot as the open country.
  /// </summary>
  public static Growth Open(SeasonRecord s,FarmRules rules,PlantProfile plant,SeasonBiome b,double temperature,bool covered,bool formula=false)
  {
   var kind=plant.Kind;if(kind==PlantKind.Free||s==null)return new Growth(1,temperature,GrowthCause.None);if(covered&&kind==PlantKind.Mushroom)temperature=12+(temperature-12)*.35;
   if(rules.ForestOnly&&!AtHome(plant,b)&&!(covered&&kind==PlantKind.Mushroom))return new Growth(0,temperature,GrowthCause.Biome);if(rules.WinterRest&&s.Season==Season.Winter&&(kind==PlantKind.Crop||kind==PlantKind.Arid))return new Growth(0,temperature,temperature<0?GrowthCause.Frost:GrowthCause.Winter);
   double f=Speed(plant,temperature,formula);return new Growth(f*rules.Speed/100,temperature,f>=.95*plant.Speed?GrowthCause.None:Judge(plant,temperature));
  }
  /// <summary>Mean growth in the open over the day around a time, and the reason that costs most of it.</summary>
  public static GrowthCause DayMean(SeasonRecord s,FarmRules rules,PlantProfile kind,SeasonBiome b,double altitude,ulong world,out double growth)
  {
   growth=0;var lost=new double[Enum.GetValues(typeof(GrowthCause)).Length];double full=rules.Speed/100.0;ulong start=world/24000*24000;for(int i=0;i<12;i++){ulong w=start+(ulong)(i*2000+1000);var g=Open(s,rules,kind,b,Outside(s,b,altitude,w),false);growth+=g.Factor/12;lost[(int)g.Cause]+=full-g.Factor;}
   int worst=0;for(int i=1;i<lost.Length;i++)if(lost[i]>lost[worst]+1e-9)worst=i;return growth>=.95*full?GrowthCause.None:(GrowthCause)worst;
  }
  /// <summary>A plant in a closed and heated or cooled room. Season and biome act only through the temperature.</summary>
  public static Growth Inside(FarmRules rules,PlantProfile plant,double temperature,bool formula=false){if(plant.Kind==PlantKind.Free)return new Growth(1,temperature,GrowthCause.None);if(!plant.Greenhouse)return new Growth(0,temperature,GrowthCause.Biome);double f=Speed(plant,temperature,formula);return new Growth(f*rules.Speed/100,temperature,f>=.95*plant.Speed?GrowthCause.None:Judge(plant,temperature));}
 }
 /// <summary>Stored progress of one planted block. Lost progress only costs time; the plant itself belongs to the world of the game.</summary>
 public sealed class Plant
 {
  public int X,Y,Z,Block;/// <summary>Ticks of the game (20 a second) at full speed in the present stage.</summary>
  public double Grown;/// <summary>0 to 1. Frost and heat slow a plant until it has recovered; at 1 it is dead.</summary>
  public double Damage;/// <summary>0 to 1. Drought stress. It slows the recovery from everything else; a plant in dry soil below a roof is dead at 1.</summary>
  public double Thirst;public bool Dead{get{return Damage>=1||Thirst>=1;}}public ulong Tick,World;public Growth Last;public Plant Copy(){return (Plant)MemberwiseClone();}
 }
 /// <summary>All plants that grow under the rules. Main thread of the server only, except Snapshot, whose result can be written anywhere.</summary>
 public sealed class PlantLedger
 {
  public const int Limit=200000,RowBytes=56;private const int Magic=0x33465749,Second=0x32465749,Before=0x31465749,OldRow=48;private readonly Dictionary<PlantSpot,Plant> plants=new Dictionary<PlantSpot,Plant>();
  public int Count{get{return plants.Count;}}public IEnumerable<Plant> Plants{get{return plants.Values;}}public long Refused{get;private set;}
  public Plant Find(int x,int y,int z){Plant p;return plants.TryGetValue(new PlantSpot(x,y,z),out p)?p:null;}
  public Plant Put(Plant p){if(plants.Count>=Limit&&Find(p.X,p.Y,p.Z)==null){Refused++;return null;}plants[new PlantSpot(p.X,p.Y,p.Z)]=p;return p;}
  public bool Remove(int x,int y,int z){return plants.Remove(new PlantSpot(x,y,z));}public void Clear(){plants.Clear();}
  public byte[] Snapshot()
  {
   var bytes=new byte[8+plants.Count*RowBytes+32];using(var s=new MemoryStream(bytes))using(var w=new BinaryWriter(s)){w.Write(Magic);w.Write(plants.Count);foreach(var p in plants.Values){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);w.Write(p.Block);w.Write(p.Grown);w.Write(p.Damage);w.Write(p.Thirst);w.Write(p.Tick);w.Write(p.World);}w.Flush();byte[] hash=AtomicFile.Hash(bytes,0,bytes.Length-32);Buffer.BlockCopy(hash,0,bytes,bytes.Length-32,32);}return bytes;
  }
  public static PlantLedger Read(byte[] bytes)
  {
   if(bytes==null||bytes.Length<40||!AtomicFile.Same(AtomicFile.Hash(bytes,0,bytes.Length-32),bytes,bytes.Length-32))throw new InvalidDataException("Plant progress is damaged");
   using(var r=new BinaryReader(new MemoryStream(bytes))){int magic=r.ReadInt32(),count=r.ReadInt32();bool now=magic==Magic;if(!now&&magic!=Second&&magic!=Before||count<0||count>Limit||bytes.Length-40!=(long)count*(now?RowBytes:OldRow))throw new InvalidDataException("Plant progress has an unknown form");
    var l=new PlantLedger();for(int i=0;i<count;i++){var p=new Plant{X=r.ReadInt32(),Y=r.ReadInt32(),Z=r.ReadInt32(),Block=r.ReadInt32(),Grown=r.ReadDouble(),Damage=r.ReadDouble(),Thirst=now?r.ReadDouble():0,Tick=r.ReadUInt64(),World=r.ReadUInt64()};if(!(p.Grown>=0&&p.Grown<1e12)||!(p.Damage>=0&&p.Damage<=1)||!(p.Thirst>=0&&p.Thirst<=1))throw new InvalidDataException("Plant progress has impossible values");/* Until version 1 full damage did not kill. No plant may die of an update. */if(magic==Before)p.Damage=Math.Min(.9,p.Damage);l.Put(p);}return l;}
  }
 }
 public struct PlantSpot:IEquatable<PlantSpot>
 {
  public readonly int X,Y,Z;public PlantSpot(int x,int y,int z){X=x;Y=y;Z=z;}public bool Equals(PlantSpot o){return X==o.X&&Y==o.Y&&Z==o.Z;}public override bool Equals(object o){return o is PlantSpot&&Equals((PlantSpot)o);}
  public override int GetHashCode(){unchecked{uint h=(uint)X*0x9e3779b1u^(uint)Z*0x85ebca77u^(uint)Y*0xc2b2ae3du;return (int)(h^(h>>15));}}
 }
 /// <summary>Climate at one plant over a span of world time: outside, or inside a greenhouse.</summary>
 public interface IPlantClimate{/// <summary>False while the surroundings are not known yet. Nothing is lost then: the time is counted later.</summary>
  bool Ready{get;}Growth At(ulong world);/// <summary>Next moment after this one at which the light changes at once: dawn, dusk, a lamp. MaxValue if there is none.</summary>
  ulong Turn(ulong world);}
 /// <summary>
 /// Growth of one plant over elapsed time. Time is counted in ticks of the game, climate by world time. So a changed world time never makes plants
 /// grow, and time in an unloaded chunk counts with the climate it really had.
 /// </summary>
 public static class PlantGrowth
 {
  public const ulong Hour=1000;/// <summary>Weather is taken as constant within these parts of a day.</summary>
  public const ulong Step=250;private const int Samples=2048;
  /// <summary>World hours of extreme heat until a plant is fully damaged, and of growth until it has recovered. Relief: where it is too cold to grow, but not harmful.</summary>
  public const double DamageHours=96,RecoveryHours=48,ReliefHours=96;/// <summary>Heat slows, but does not kill.</summary>
  private const double HeatLimit=.95;
  /// <summary>Brings a plant up to now. Returns the world time at which it reached its target, or null. doneTick: the same moment in ticks of the game.</summary>
  public static ulong? Advance(Plant p,double target,FarmRules rules,IPlantClimate climate,ulong tick,ulong world,out ulong doneTick,FrostRule frost=null)
  {
   doneTick=tick;ulong first=p.Tick;double reached=1;
   ulong ticks=tick>p.Tick?tick-p.Tick:0,from=p.World,span=world>from?world-from:0;p.Last=Damaged(climate.At(world),Harm(p));if(ticks==0){p.World=world;p.Tick=tick;return p.Grown>=target&&p.Last.Factor>0?world:(ulong?)null;}
   // Steps end at fixed moments of the world, a quarter of an hour apart, so the sum does not depend on how often somebody looks; very long spans use
   // longer steps. Dawn, dusk and lamps going on or off always end a step, so no light is counted that was not there.
   ulong unit=Step;while(span/unit>=Samples)unit*=2;ulong? done=null;ulong start=from;bool more=true;
   while(more)
   {
     ulong edge=Math.Min(world,(start/unit+1)*unit),stop=Math.Min(edge,climate.Turn(start));if(stop<=start)stop=edge;double weight=span==0?1:(stop-start)/(double)span,hours=(stop-start)/(double)Hour,before=span==0?0:(start-from)/(double)span;ulong at=span==0?world:start+(stop-start)/2;var g=climate.At(at);bool dry=rules.Water&&rules.Drought;if(!dry&&p.Thirst>=1)p.Thirst=0;
     if(!dry||!g.Watered)p.Thirst=Math.Max(0,p.Thirst<1?p.Thirst-hours/RecoveryHours:p.Thirst);else if(!p.Dead)p.Thirst=g.Thirst>0?Math.Max(p.Thirst,Math.Min(g.Mild?HeatLimit:1,p.Thirst+hours*g.Thirst)):Math.Max(0,p.Thirst+hours*g.Thirst);
     if(!rules.FrostDamage)p.Damage=0;else if(!p.Dead)
     {double rested=hours*(1-.5*p.Thirst);
      double harm=frost==null?0:frost.PerHour(g.Temperature);if(harm>0)p.Damage=Math.Min(1,p.Damage+hours*harm);else if(g.Source!=LightSource.Game&&g.Scorched)p.Damage=Math.Max(p.Damage,Math.Min(HeatLimit,p.Damage+hours/DamageHours));else if(g.Alive&&p.Damage>0)p.Damage=Math.Max(0,p.Damage-rested/RecoveryHours);else if(p.Damage>0&&!g.Scorched)p.Damage=Math.Max(0,p.Damage-rested/ReliefHours);
     }
     double f=Damaged(g,Harm(p)).Factor;
     if(p.Grown>=target){if(f>0){done=at;reached=before+weight*.5;break;}}
     else{double add=ticks*weight*f;if(add>0&&p.Grown+add>=target){double share=(target-p.Grown)/add;p.Grown=target;reached=before+weight*share;done=from+(ulong)(span*reached);break;}p.Grown+=add;}
     start=stop;more=start<world;
   }
   if(done.HasValue)doneTick=first+(ulong)(ticks*reached);p.World=world;p.Tick=tick;p.Last=Damaged(climate.At(world),Harm(p));return done;
  }
  /// <summary>Death by drought is death; before that drought does not lower the speed any further.</summary>
  internal static double Harm(Plant p){return p.Thirst>=1?1:p.Damage;}
  internal static Growth Damaged(Growth g,double damage){if(damage>=1){g.Factor=0;g.Cause=GrowthCause.Dead;return g;}if(damage<=.05||g.Factor<=0)return g;bool hot=g.Scorched;g.Factor*=1-.75*damage;if(g.Cause==GrowthCause.None)g.Cause=hot?GrowthCause.HeatDamage:GrowthCause.FrostDamage;return g;}
 }
}
