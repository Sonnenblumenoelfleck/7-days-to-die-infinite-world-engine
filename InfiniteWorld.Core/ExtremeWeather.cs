using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>The numbers are stored and go over the net.</summary>
 public enum ExtremeKind:byte{None,ColdSnap,Heatwave,Drought,HeavyRain,Blizzard,Thunderstorm,DenseFog,DustStorm,ToxicStorm}
 /// <summary>Settings of one kind of event. Weather values are percent as in the game, -1 leaves them alone. Times are hours of the game.</summary>
 public sealed class ExtremeRule
 {
  public const int MaximumDays=1000,MaximumHours=720,MaximumFog=60,MaximumDegrees=25;
  public readonly bool Enabled,Storm;/// <summary>Average days between the end of the pause and the next event.</summary>
  public readonly int Every;public readonly int Shortest,Longest,Pause,Intensity,Seasons,Biomes,Temperature,Rain,Fog,Wind;
  public ExtremeRule(bool enabled,int every,int shortest,int longest,int pause,int intensity,int seasons,int biomes,int temperature,int rain,int fog,int wind,bool storm)
  {
   if(every<1||every>MaximumDays)throw new ArgumentOutOfRangeException("every","Die Häufigkeit muss 1 bis "+MaximumDays+" Tage sein.");if(shortest<1||longest>MaximumHours||shortest>longest)throw new ArgumentOutOfRangeException("shortest","Die Dauer muss 1 bis "+MaximumHours+" Stunden sein, die kürzeste höchstens so lang wie die längste.");
   if(pause<1||pause>MaximumDays*24)throw new ArgumentOutOfRangeException("pause","Die Pause muss 1 bis "+MaximumDays*24+" Stunden sein.");if(intensity<25||intensity>150)throw new ArgumentOutOfRangeException("intensity","Die Stärke muss 25 bis 150 Prozent sein.");
   if(seasons<1||seasons>15)throw new ArgumentOutOfRangeException("seasons","Mindestens eine Jahreszeit wählen.");if(biomes<1||biomes>31)throw new ArgumentOutOfRangeException("biomes","Mindestens ein Biom wählen.");
   if(temperature<-MaximumDegrees||temperature>MaximumDegrees)throw new ArgumentOutOfRangeException("temperature","Die Temperaturänderung muss -"+MaximumDegrees+" bis "+MaximumDegrees+" Grad sein.");if(rain<-1||rain>100||wind<-1||wind>100||fog<-1||fog>MaximumFog)throw new ArgumentOutOfRangeException("rain","Niederschlag und Wind müssen 0 bis 100 Prozent sein, Nebel 0 bis "+MaximumFog+".");
   Enabled=enabled;Every=every;Shortest=shortest;Longest=longest;Pause=pause;Intensity=intensity;Seasons=seasons;Biomes=biomes;Temperature=temperature;Rain=rain;Fog=fog;Wind=wind;Storm=storm;
  }
  internal int[] Values{get{return new[]{Enabled?1:0,Every,Shortest,Longest,Pause,Intensity,Seasons,Biomes,Temperature,Rain,Fog,Wind,Storm?1:0};}}
  internal static ExtremeRule From(int[] v){if(v.Length!=13||v[0]<0||v[0]>1||v[12]<0||v[12]>1)throw new InvalidDataException("rule");return new ExtremeRule(v[0]==1,v[1],v[2],v[3],v[4],v[5],v[6],v[7],v[8],v[9],v[10],v[11],v[12]==1);}
 }
 /// <summary>What does not change: names, usual values, which events exclude each other, and how far one reaches.</summary>
 public sealed class ExtremeType
 {
  public readonly ExtremeKind Kind;public readonly string Name,Effect;/// <summary>Comes to all its biomes at once, like a change of the large weather. Otherwise one biome is chosen.</summary>
  public readonly bool Wide;/// <summary>The highest decides which weather of the game is the base.</summary>
  public readonly int Priority;public readonly ExtremeRule Usual;private readonly int against;/// <summary>Degrees that the air does not exceed during the event, so that snow stays snow.</summary>
  public readonly double Ceiling=double.MaxValue;/// <summary>Weather groups of the game, best first. None: the current one stays.</summary>
  public readonly string[] Groups;
  public bool CanStorm{get{return Kind==ExtremeKind.Blizzard||Kind==ExtremeKind.DustStorm||Kind==ExtremeKind.ToxicStorm;}}
  private ExtremeType(ExtremeKind kind,string name,string effect,bool wide,int priority,ExtremeRule usual,ExtremeKind[] against,string[] groups,double ceiling=double.MaxValue){Kind=kind;Name=name;Effect=effect;Wide=wide;Priority=priority;Usual=usual;Groups=groups;Ceiling=ceiling;foreach(var a in against)this.against|=1<<(int)a;}
  public bool Excludes(ExtremeKind other){return other==Kind||(against&1<<(int)other)!=0||(Of(other).against&1<<(int)Kind)!=0;}
  private const int Spring=1,Summer=2,Autumn=4,Winter=8,Year=15,Forest=1,Desert=2,Snow=4,Waste=8,Burnt=16;
  private static ExtremeRule Rule(int every,int a,int b,int pause,int seasons,int biomes,int t,int rain,int fog,int wind){return new ExtremeRule(false,every,a,b,pause,100,seasons,biomes,t,rain,fog,wind,false);}
  public static readonly ExtremeType[] All={null,
   new ExtremeType(ExtremeKind.ColdSnap,"Cold Snap","Deutlich kälter: mehr Heizbedarf, Froststress für Pflanzen, Unterkühlung",true,2,Rule(14,12,48,72,Spring|Autumn|Winter,Forest|Snow|Waste|Burnt,-12,-1,-1,-1),new[]{ExtremeKind.Heatwave},new string[0]),
   new ExtremeType(ExtremeKind.Heatwave,"Heatwave","Deutlich heißer: Kühlbedarf, Hitzestress für Pflanzen, Überhitzung, schnelleres Austrocknen",true,2,Rule(14,24,72,72,Spring|Summer,Forest|Desert|Waste|Burnt,10,-1,-1,-1),new[]{ExtremeKind.ColdSnap,ExtremeKind.Blizzard},new string[0]),
   new ExtremeType(ExtremeKind.Drought,"Drought","Kein Regen: Felder fallen nach drei Tagen auf 75, dann 50, dann 25 Prozent Wasser",true,1,Rule(21,96,192,120,Spring|Summer|Autumn,Forest|Desert|Waste|Burnt,2,0,-1,-1),new[]{ExtremeKind.HeavyRain,ExtremeKind.Thunderstorm,ExtremeKind.Blizzard},new[]{"default"}),
   new ExtremeType(ExtremeKind.HeavyRain,"Heavy Rain","Starker Regen: bewässert Felder, füllt Regensammler, durchnässt Spieler",false,3,Rule(7,4,14,36,Year,Forest|Waste|Burnt,-2,85,7,32),new[]{ExtremeKind.Drought,ExtremeKind.Blizzard,ExtremeKind.DustStorm,ExtremeKind.ToxicStorm},new[]{"rainheavy"}),
   new ExtremeType(ExtremeKind.Blizzard,"Blizzard","Dichter Schneefall und Wind: schlechte Sicht, viel Heizbedarf, gefährliche Kälte",false,6,Rule(10,4,12,48,Spring|Autumn|Winter,Forest|Snow,-8,90,28,45),new[]{ExtremeKind.Heatwave,ExtremeKind.Drought,ExtremeKind.HeavyRain,ExtremeKind.Thunderstorm,ExtremeKind.DenseFog,ExtremeKind.DustStorm,ExtremeKind.ToxicStorm},new[]{"snowheavy","rainheavy"},-1),
   new ExtremeType(ExtremeKind.Thunderstorm,"Thunderstorm","Gewitterhimmel, starker Regen und Wind, schlechtere Sicht",false,5,Rule(8,2,6,36,Spring|Summer,Forest|Waste|Burnt,-3,93,12,40),new[]{ExtremeKind.Drought,ExtremeKind.Blizzard,ExtremeKind.DenseFog,ExtremeKind.DustStorm,ExtremeKind.ToxicStorm},new[]{"storm","rainheavy"}),
   new ExtremeType(ExtremeKind.DenseFog,"Dense Fog","Sehr kurze Sicht, in jeder Richtung gleich weit",false,2,Rule(8,3,10,36,Spring|Autumn|Winter,Forest|Snow|Waste|Burnt,-1,-1,45,3),new[]{ExtremeKind.Blizzard,ExtremeKind.Thunderstorm,ExtremeKind.DustStorm,ExtremeKind.ToxicStorm},new[]{"fog"}),
   new ExtremeType(ExtremeKind.DustStorm,"Dust Storm","Starker Wind, Staub und schlechte Sicht: Hitze und Wind belasten Spieler im Freien",false,4,Rule(10,3,8,48,Year,Desert,2,0,30,50),new[]{ExtremeKind.HeavyRain,ExtremeKind.Blizzard,ExtremeKind.Thunderstorm,ExtremeKind.DenseFog,ExtremeKind.ToxicStorm},new[]{"default"}),
   new ExtremeType(ExtremeKind.ToxicStorm,"Toxic Storm","Staub, Wind und schlechte Sicht; gefährlich nur zusammen mit dem Sturm des Spiels",false,4,Rule(14,3,6,72,Year,Waste|Burnt,0,0,32,45),new[]{ExtremeKind.HeavyRain,ExtremeKind.Blizzard,ExtremeKind.Thunderstorm,ExtremeKind.DenseFog,ExtremeKind.DustStorm},new[]{"default"})};
  public static ExtremeType Of(ExtremeKind k){int i=(int)k;if(i<1||i>=All.Length)throw new ArgumentOutOfRangeException("kind","Unbekanntes Wetterereignis.");return All[i];}
  public static IEnumerable<ExtremeKind> Kinds{get{return All.Skip(1).Select(t=>t.Kind);}}
 }
 /// <summary>One event, running or past. It keeps the values it began with; new settings count from the next one.</summary>
 public sealed class ExtremeEvent
 {
  public ExtremeKind Kind;public int Biomes,Temperature,Rain,Fog,Wind,Intensity;public ulong Begin,End;public int FadeIn,FadeOut;public bool Storm,ByAdmin,Cut;
  public bool Hits(SeasonBiome b){return (Biomes&1<<(int)b)!=0;}
  /// <summary>0 to 1: grows at the beginning and fades at the end, so that no value jumps.</summary>
  public double Strength(ulong w){if(w<=Begin||w>=End)return 0;return Math.Min(1,Math.Min((w-Begin)/(double)FadeIn,(End-w)/(double)FadeOut));}
  internal string Text{get{return string.Join(",",new[]{(long)Kind,Biomes,Temperature,Rain,Fog,Wind,Intensity,(long)Begin,(long)End,FadeIn,FadeOut,Storm?1:0,ByAdmin?1:0,Cut?1:0}.Select(v=>v.ToString(CultureInfo.InvariantCulture)));}}
  internal static ExtremeEvent Parse(string text)
  {
   var v=ExtremeRecord.Numbers(text,14);ExtremeRule r;if(v[0]<1||v[0]>=ExtremeType.All.Length||v[7]<0||v[8]<=v[7]||v[8]-v[7]>40L*24000*ExtremeRule.MaximumHours||v[9]<1||v[9]>24000||v[10]<1||v[10]>24000||v.Skip(11).Any(f=>f<0||f>1))throw new InvalidDataException("event");
   try{r=new ExtremeRule(true,1,1,1,1,checked((int)v[6]),15,checked((int)v[1]),checked((int)v[2]),checked((int)v[3]),checked((int)v[4]),checked((int)v[5]),false);}catch(Exception e)when(e is ArgumentException||e is OverflowException){throw new InvalidDataException("event",e);}
   return new ExtremeEvent{Kind=(ExtremeKind)v[0],Biomes=r.Biomes,Temperature=r.Temperature,Rain=r.Rain,Fog=r.Fog,Wind=r.Wind,Intensity=r.Intensity,Begin=(ulong)v[7],End=(ulong)v[8],FadeIn=(int)v[9],FadeOut=(int)v[10],Storm=v[11]==1,ByAdmin=v[12]==1,Cut=v[13]==1};
  }
 }
 /// <summary>Everything that is stored. A change makes a new one, which is stored before it counts.</summary>
 public sealed class ExtremeRecord
 {
  public const int MaximumHistory=100;private const string Header="IWE-WEATHER-1";
  public readonly ExtremeRule[] Rules;public readonly ulong[] Next;public readonly ExtremeEvent[] Running,Past;public readonly ulong WorldTime,Random;public readonly long Revision;
  public ExtremeRecord(ExtremeRule[] rules,ulong[] next,ExtremeEvent[] running,ExtremeEvent[] past,ulong worldTime,ulong random,long revision){Rules=rules;Next=next;Running=running;Past=past.Length>MaximumHistory?past.Skip(past.Length-MaximumHistory).ToArray():past;WorldTime=worldTime;Random=random;Revision=revision;}
  public static ExtremeRecord New(ulong seed){return new ExtremeRecord(ExtremeType.All.Select(t=>t==null?null:t.Usual).ToArray(),new ulong[ExtremeType.All.Length],new ExtremeEvent[0],new ExtremeEvent[0],0,seed^0x57EA7E6EUL,0);}
  internal static long[] Numbers(string text,int count){var p=text.Split(',');var v=new long[p.Length];if(p.Length!=count)throw new InvalidDataException("count");for(int i=0;i<count;i++)if(!long.TryParse(p[i],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v[i]))throw new InvalidDataException("number");return v;}
  public string Text
  {
   get
   {
    var l=new List<KeyValuePair<string,string>>();Action<string,object> add=(k,v)=>l.Add(new KeyValuePair<string,string>(k,Convert.ToString(v,CultureInfo.InvariantCulture)));add("worldTime",WorldTime);add("random",Random);add("revision",Revision);
    foreach(var k in ExtremeType.Kinds){int i=(int)k;add("rule."+k,string.Join(",",Rules[i].Values.Select(v=>v.ToString(CultureInfo.InvariantCulture))));add("next."+k,Next[i]);}add("running",Running.Length);for(int i=0;i<Running.Length;i++)add("running."+i,Running[i].Text);add("past",Past.Length);for(int i=0;i<Past.Length;i++)add("past."+i,Past[i].Text);return StateText.Write(Header,l);
   }
  }
  public static ExtremeRecord Parse(string text)
  {
   var t=StateText.Read(Header,text);int n=ExtremeType.All.Length;var rules=new ExtremeRule[n];var next=new ulong[n];
   foreach(var k in ExtremeType.Kinds){try{rules[(int)k]=ExtremeRule.From(Numbers(t.Text("rule."+k),13).Select(v=>checked((int)v)).ToArray());}catch(Exception e)when(e is ArgumentException||e is OverflowException){throw new InvalidDataException("rule "+k,e);}next[(int)k]=t.Unsigned("next."+k);}
   Func<string,int,ExtremeEvent[]> list=(name,limit)=>Enumerable.Range(0,t.Int(name,0,limit)).Select(i=>ExtremeEvent.Parse(t.Text(name+"."+i))).ToArray();var r=new ExtremeRecord(rules,next,list("running",n),list("past",MaximumHistory),t.Unsigned("worldTime"),t.Unsigned("random"),t.Long("revision",0,long.MaxValue));if(r.Running.Select(e=>e.Kind).Distinct().Count()!=r.Running.Length)throw new InvalidDataException("running twice");t.Finished();return r;
  }
 }
 public interface IExtremeStore{ExtremeRecord Load(out bool recovered);void Save(ExtremeRecord record);}
 public sealed class ExtremeFile:IExtremeStore{private readonly StateFile file;public ExtremeFile(string path){file=new StateFile(path);}public ExtremeRecord Load(out bool recovered){return file.Load(ExtremeRecord.Parse,out recovered);}public void Save(ExtremeRecord r){file.Save(r.Text,ExtremeRecord.Parse);}}
 /// <summary>Values of all events in one biome at one moment. Shares say how far the weather goes from its own value to the other.</summary>
 public struct ExtremeSky
 {
  public ExtremeKind Main;public double Shift,Ceiling,Rain,RainShare,Fog,FogShare,Wind,WindShare;public ulong End;public bool Any{get{return Main!=ExtremeKind.None;}}
  /// <summary>Degrees Celsius.</summary>
  public double Temperature(double t){if(!Any)return t;double v=t+Shift;if(Ceiling<double.MaxValue)v=Math.Min(v,Math.Max(Ceiling,Math.Min(t,Ceiling)));return Math.Max(Math.Min(t,-55),Math.Min(Math.Max(t,60),v));}
  private static double Mix(double own,double other,double share){return own+(other-own)*share;}
  public double Precipitation(double own){return Mix(own,Rain,RainShare);}public double Haze(double own){return FogShare>0?Math.Max(own,Mix(own,Fog,FogShare)):own;}public double Breeze(double own){return Mix(own,Wind,WindShare);}
 }
 /// <summary>What the events must know about the rest of the server. Main thread.</summary>
 public interface IExtremeWorld
 {
  /// <summary>Null while the seasons are off; then no event runs or is planned.</summary>
  SeasonRecord Season{get;}/// <summary>The game itself has a storm or a blood moon there, which goes first.</summary>
  bool Busy(SeasonBiome b);
 }
 /// <summary>
 /// The only source of extreme weather. An event belongs to biomes, as the weather of the game does, so its cost does not depend on the size of the world.
 /// Works with the time of the game. Temperature, rain, fog and wind are functions of the time, nothing is added up from tick to tick.
 /// </summary>
 public sealed class ExtremeWeather
 {
  /// <summary>A larger step is a time set by an administrator, or time without seasons. It moves the plan and does not use it up.</summary>
  public const ulong LargestStep=SeasonRecord.DayTicks/2;private const int Hour=1000;private const ulong Retry=2*Hour;
  private readonly IExtremeStore store;private readonly IExtremeWorld world;private readonly Action<string,Exception> report;private ulong now,check;private const string storing="Der Wetterplan konnte nicht gespeichert werden.";
  public ExtremeRecord Record{get;private set;}public string Problem{get;private set;}public bool Faulted{get;private set;}/// <summary>Another number whenever an event began, ended or was changed.</summary>
  public int Version{get;private set;}/// <summary>An event began (true) or ended.</summary>
  public event Action<ExtremeEvent,bool> Changed;
  public ExtremeWeather(IExtremeStore store,IExtremeWorld world,Action<string,Exception> report){if(store==null||world==null)throw new ArgumentNullException("store");this.store=store;this.world=world;this.report=report??((s,e)=>{});Record=ExtremeRecord.New(0);}
  public bool Active{get{return !Faulted&&world.Season!=null;}}
  public void Start(ulong seed,ulong worldTime)
  {
   now=worldTime;try{bool recovered;var r=store.Load(out recovered);if(recovered){Problem="Der letzte Stand war beschädigt; der vorige wurde übernommen.";report("weather-plan-recovered",null);}Record=r??ExtremeRecord.New(seed);if(r!=null&&r.WorldTime>0)now=r.WorldTime;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Record=ExtremeRecord.New(seed);Faulted=true;Problem="Der gespeicherte Wetterplan ist beschädigt. Es gibt kein Extremwetter, bis hier neu gespeichert wird. Die Datei bleibt erhalten.";report("weather-plan-unreadable",e);}
  }
  private ExtremeRecord With(ExtremeRule[] rules=null,ulong[] next=null,ExtremeEvent[] running=null,ExtremeEvent[] past=null,ulong? random=null,long? revision=null){var r=Record;return new ExtremeRecord(rules??r.Rules,next??r.Next,running??r.Running,past??r.Past,now,random??r.Random,revision??r.Revision);}
  // The plan goes on in memory if the disk refuses; the next change stores it again.
  private void Keep(ExtremeRecord n){Record=n;Version++;try{store.Save(n);if(Problem==storing)Problem=null;}catch(Exception e)when(FaultPolicy.Handleable(e)){Problem=storing;report("weather-plan-not-stored",e);}}
  private void Tell(ExtremeEvent e,bool began){var h=Changed;if(h!=null)h(e,began);}
  private static ulong Moved(ulong t,long by){return by<0?t>(ulong)-by?t-(ulong)-by:1:t+(ulong)by;}
  private static ExtremeEvent Moved(ExtremeEvent e,long by){ulong begin=Moved(e.Begin,by);return new ExtremeEvent{Kind=e.Kind,Biomes=e.Biomes,Temperature=e.Temperature,Rain=e.Rain,Fog=e.Fog,Wind=e.Wind,Intensity=e.Intensity,Begin=begin,End=begin+(e.End-e.Begin),FadeIn=e.FadeIn,FadeOut=e.FadeOut,Storm=e.Storm,ByAdmin=e.ByAdmin,Cut=e.Cut};}
  /// <summary>Called every tick. Usually two comparisons.</summary>
  public void Advance(ulong worldTime)
  {
   if(Faulted||worldTime==now)return;var season=world.Season;if(season==null)return;
   if(worldTime<now||worldTime-now>LargestStep)
   {
    long by=worldTime<now?-(long)(now-worldTime):(long)(worldTime-now);now=worldTime;check=0;var r=Record;if(r.Running.Length==0&&r.Next.All(n=>n==0)&&(by>0||r.Past.Length==0))return;
    Keep(With(next:r.Next.Select(n=>n==0?0:Moved(n,by)).ToArray(),running:r.Running.Select(e=>Moved(e,by)).ToArray(),past:by<0?r.Past.Select(e=>Moved(e,by)).ToArray():null));return;
   }
   now=worldTime;if(now<check)return;Look(season);
  }
  private void Look(SeasonRecord season)
  {
   check=now+Hour/10;var over=Record.Running.Where(e=>now>=e.End).ToArray();
   if(over.Length>0){var random=new SavedRandom(Record.Random);var next=(ulong[])Record.Next.Clone();foreach(var e in over)next[(int)e.Kind]=Plan(Record.Rules[(int)e.Kind],e.End,ref random);Keep(With(next:next,running:Record.Running.Except(over).ToArray(),past:Record.Past.Concat(over).ToArray(),random:random.State));foreach(var e in over)Tell(e,false);}
   foreach(var k in ExtremeType.Kinds)
   {
    int i=(int)k;var rule=Record.Rules[i];if(!rule.Enabled||Record.Running.Any(e=>e.Kind==k))continue;ulong due=Record.Next[i];if(due!=0&&now<due)continue;var random=new SavedRandom(Record.Random);var next=(ulong[])Record.Next.Clone();
    // The wrong season draws a new date, so that not everything begins in the first hour of the next one. Other weather in the way only delays.
    if(due==0||(rule.Seasons&1<<(int)season.Season)==0){next[i]=Plan(rule,due==0?0:now,ref random);Keep(With(next:next,random:random.State));continue;}
    int free=Free(k,rule.Biomes,season);if(free==0){next[i]=now+Retry;Keep(With(next:next));continue;}
    Begin(k,rule,Region(k,free,ref random),random.Range(rule.Shortest,rule.Longest),random,false);
   }
  }
  // From: end of the last one, or 0 for the first after switching on, which needs no pause. Waiting times without memory, at most five times the average.
  private ulong Plan(ExtremeRule rule,ulong from,ref SavedRandom random){double wait=Math.Min(5,-Math.Log(1-random.Unit()))*rule.Every*SeasonRecord.DayTicks;return Math.Max(now+Hour/10,(from==0?now:from+(ulong)rule.Pause*Hour)+(ulong)wait);}
  private static int Region(ExtremeKind k,int free,ref SavedRandom random){if(ExtremeType.Of(k).Wide)return free;int count=0;for(int b=0;b<5;b++)count+=free>>b&1;int pick=random.Range(1,count);for(int b=0;;b++)if((free>>b&1)==1&&--pick==0)return 1<<b;}
  /// <summary>Those of the biomes in which the event could begin now.</summary>
  private int Free(ExtremeKind k,int biomes,SeasonRecord season)
  {
   var type=ExtremeType.Of(k);int free=0;for(int b=0;b<5;b++){var biome=(SeasonBiome)b;if((biomes&1<<b)==0||world.Busy(biome)||Record.Running.Any(e=>e.Hits(biome)&&type.Excludes(e.Kind)))continue;if(k==ExtremeKind.Blizzard&&!Cold(season,biome))continue;free|=1<<b;}return free;
  }
  /// <summary>Snow falls where it freezes anyway or nearly so.</summary>
  private bool Cold(SeasonRecord season,SeasonBiome b){return FarmClimate.Outside(season,b,60,now)+Record.Rules[(int)ExtremeKind.Blizzard].Temperature*Record.Rules[(int)ExtremeKind.Blizzard].Intensity/100.0<=0;}
  private ExtremeEvent Begin(ExtremeKind k,ExtremeRule rule,int biomes,int hours,SavedRandom random,bool admin)
  {
   int length=hours*Hour,fade=Math.Max(100,Math.Min(2*Hour,length/4));var e=new ExtremeEvent{Kind=k,Biomes=biomes,Temperature=rule.Temperature,Rain=rule.Rain,Fog=rule.Fog,Wind=rule.Wind,Intensity=rule.Intensity,Begin=now,End=now+(ulong)length,FadeIn=fade,FadeOut=fade,Storm=rule.Storm&&ExtremeType.Of(k).CanStorm,ByAdmin=admin};
   var next=(ulong[])Record.Next.Clone();next[(int)k]=0;Keep(With(next:next,running:Record.Running.Concat(new[]{e}).ToArray(),random:random.State));Tell(e,true);return e;
  }
  private void Ready(){if(Faulted)throw new InvalidOperationException("Der Wetterplan ist beschädigt. Zuerst die Einstellungen eines Ereignisses neu speichern.");if(world.Season==null)throw new InvalidOperationException("Extremwetter braucht eingeschaltete Jahreszeiten.");}
  public void Configure(ExtremeKind k,ExtremeRule rule,long revision)
  {
   ExtremeType.Of(k);if(rule==null)throw new ArgumentNullException("rule");if(revision!=Record.Revision)throw new InvalidOperationException("Der Wetterplan wurde inzwischen geändert. Anzeige prüfen und erneut speichern.");if(rule.Storm&&!ExtremeType.Of(k).CanStorm)throw new ArgumentException("Zu diesem Ereignis gehört kein Sturm des Spiels.");
   var rules=(ExtremeRule[])Record.Rules.Clone();var next=(ulong[])Record.Next.Clone();var random=new SavedRandom(Record.Random);int i=(int)k;rules[i]=rule;
   if(!rule.Enabled)next[i]=0;else if(!Record.Running.Any(e=>e.Kind==k)){var last=Record.Past.LastOrDefault(e=>e.Kind==k);next[i]=Plan(rule,last==null?0:last.End,ref random);}
   var n=With(rules:rules,next:next,random:random.State,revision:checked(Record.Revision+1));store.Save(n);Record=n;Version++;Faulted=false;Problem=null;check=0;
  }
  /// <summary>Started by an administrator: at once, in any season, but never against another event. biomes 0: as set.</summary>
  public ExtremeEvent StartNow(ExtremeKind k,int biomes,int hours)
  {
   var type=ExtremeType.Of(k);Ready();if(biomes<0||biomes>31||hours<0||hours>ExtremeRule.MaximumHours)throw new ArgumentOutOfRangeException("hours","Ungültige Dauer oder ungültiges Biom.");if(Record.Running.Any(e=>e.Kind==k))throw new InvalidOperationException("Dieses Ereignis läuft schon.");
   var rule=Record.Rules[(int)k];int wanted=biomes==0?rule.Biomes:biomes,free=0;string why="";
   for(int b=0;b<5;b++)if((wanted&1<<b)!=0){var other=Record.Running.FirstOrDefault(e=>e.Hits((SeasonBiome)b)&&type.Excludes(e.Kind));if(other!=null)why="Dort läuft "+WeatherText.Name((int)other.Kind)+"; beides zusammen widerspricht sich.";else if(world.Busy((SeasonBiome)b))why="Dort läuft gerade ein Sturm des Spiels oder ein Blutmond.";else free|=1<<b;}
   if(free==0)throw new InvalidOperationException(why);var random=new SavedRandom(Record.Random);return Begin(k,rule,biomes==0?Region(k,free,ref random):free,hours>0?hours:random.Range(rule.Shortest,rule.Longest),random,true);
  }
  /// <summary>Fades away within the usual time instead of stopping at once.</summary>
  public ExtremeEvent EndNow(ExtremeKind k)
  {
   Ready();var e=Record.Running.FirstOrDefault(r=>r.Kind==k);if(e==null)throw new InvalidOperationException("Dieses Ereignis läuft nicht.");double s=e.Strength(now);ulong end=now+(ulong)Math.Max(1,Math.Ceiling(s*e.FadeOut));if(end>=e.End)return e;var n=Moved(e,0);n.End=end;n.Cut=true;
   // Still growing: from here on the fading side is the smaller one.
   if(s<1)n.FadeIn=(int)Math.Max(1,Math.Min((double)n.FadeIn,(double)(now-n.Begin)));Keep(With(running:Record.Running.Select(r=>r==e?n:r).ToArray()));check=Math.Min(check,n.End);return n;
  }
  /// <summary>All events in a biome at a time, also an earlier one that is still in the history.</summary>
  public ExtremeSky Sky(SeasonBiome b,ulong w)
  {
   var s=new ExtremeSky{Ceiling=double.MaxValue};if(Faulted)return s;var r=Record;int best=-1;foreach(var e in r.Running)Add(e,b,w,ref s,ref best);if(r.Past.Length>0&&w<r.Past[r.Past.Length-1].End+LargestStep)for(int i=r.Past.Length-1;i>=0;i--)Add(r.Past[i],b,w,ref s,ref best);return s;
  }
  private static void Add(ExtremeEvent e,SeasonBiome b,ulong w,ref ExtremeSky s,ref int best)
  {
   if(w<=e.Begin||w>=e.End||!e.Hits(b))return;double k=e.Strength(w),full=e.Intensity/100.0,part=Math.Min(1,full)*k;var type=ExtremeType.Of(e.Kind);if(type.Priority>best){best=type.Priority;s.Main=e.Kind;s.End=e.End;}
   s.Shift+=e.Temperature*full*k;if(type.Ceiling<double.MaxValue&&k>=.5)s.Ceiling=Math.Min(s.Ceiling,type.Ceiling);
   Strongest(e.Rain,full,part,100,ref s.Rain,ref s.RainShare);Strongest(e.Fog,full,part,ExtremeRule.MaximumFog,ref s.Fog,ref s.FogShare);Strongest(e.Wind,full,part,100,ref s.Wind,ref s.WindShare);
  }
  // Of several events the one with the larger effect counts; they are never added.
  private static void Strongest(int value,double full,double part,int most,ref double v,ref double share){if(value<0)return;double x=Math.Min(most,value*Math.Max(1,full));if(share==0||x*part>v*share){v=x;share=part;}}
  /// <summary>For the dashboard: why an event that is switched on does not come, or null.</summary>
  public string Waiting(ExtremeKind k){var season=world.Season;var rule=Record.Rules[(int)k];if(!rule.Enabled||season==null||Record.Running.Any(e=>e.Kind==k))return null;if((rule.Seasons&1<<(int)season.Season)==0)return "nicht in dieser Jahreszeit";return Free(k,rule.Biomes,season)==0?k==ExtremeKind.Blizzard?"wartet auf Frost oder anderes Wetter":"wartet auf anderes Wetter":null;}
  public void Stop(){if(Faulted||Record.Running.Length==0&&Record.Next.All(n=>n==0))return;Keep(With());}
 }
}
