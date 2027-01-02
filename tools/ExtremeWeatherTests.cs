// Extreme weather without the game: plan, seasons, biomes, conflicts, strength, temperature, storage and cost. What the weather of the game makes of it is
// tested by the probe "extreme" on the real server.
using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using InfiniteWorld.Core;
static class ExtremeWeatherTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<40)Console.WriteLine("  FAIL "+what);}static bool Is(double a,double b,double e=1e-6){return Math.Abs(a-b)<=e;}
 static void Throws<T>(Action a,string what)where T:Exception{try{a();}catch(T){checks++;return;}catch(Exception e){Check(false,what+" gave "+e.GetType().Name);return;}Check(false,what);}
 sealed class Memory:IExtremeStore{public string Text;public bool Full;public int Writes;public ExtremeRecord Load(out bool r){r=false;return Text==null?null:ExtremeRecord.Parse(Text);}public void Save(ExtremeRecord r){if(Full)throw new IOException("full");Writes++;Text=r.Text;ExtremeRecord.Parse(Text);}}
 sealed class Land:IExtremeWorld
 {
  public SeasonRecord Now;public bool On=true;public int Blocked;public SeasonRecord Season{get{return On?Now:null;}}public bool Busy(SeasonBiome b){return (Blocked>>(int)b&1)==1;}
  public Land(double progress,ulong world=2400000){Now=new SeasonRecord(true,28,(long)(progress*28*24000)%(28*24000L),world,1);}
  public void To(ulong world){Now=FarmClimate.At(Now,world);}
 }
 static readonly List<string> reports=new List<string>();
 static ExtremeWeather Plan(Land l,Memory m,ulong seed=7){var w=new ExtremeWeather(m,l,(s,e)=>reports.Add(s));w.Start(seed,l.Now.WorldTime);l.Now.Weather=w;return w;}
 static ulong Pass(ExtremeWeather w,Land l,double hours,int step=100,Action each=null){ulong end=l.Now.WorldTime+(ulong)(hours*1000);while(l.Now.WorldTime<end){l.To(Math.Min(end,l.Now.WorldTime+(ulong)step));l.Now.Weather=w;w.Advance(l.Now.WorldTime);if(each!=null)each();}return l.Now.WorldTime;}
 static ExtremeRule Rule(ExtremeKind k,bool on=true,int every=3,int a=4,int b=8,int pause=12,int strength=100,int seasons=15,int? biomes=null,int? degrees=null,bool storm=false){var u=ExtremeType.Of(k).Usual;return new ExtremeRule(on,every,a,b,pause,strength,seasons,biomes??u.Biomes,degrees??u.Temperature,u.Rain,u.Fog,u.Wind,storm);}
 static double Out(Land l,SeasonBiome b){return FarmClimate.Outside(l.Now,b,60,l.Now.WorldTime);}static double Plain(Land l,SeasonBiome b){var s=new SeasonRecord(true,28,l.Now.Position,l.Now.WorldTime,1);return FarmClimate.Outside(s,b,60,l.Now.WorldTime);}
 static void Types()
 {
  Check(ExtremeType.Kinds.Count()==9,"nine events");foreach(var k in ExtremeType.Kinds){var t=ExtremeType.Of(k);Check(t.Kind==k&&!string.IsNullOrEmpty(WeatherText.Name((int)k))&&t.Effect.Length>10,"described "+k);Check(!t.Usual.Enabled&&!t.Usual.Storm,"off at first "+k);foreach(var o in ExtremeType.Kinds)Check(t.Excludes(o)==ExtremeType.Of(o).Excludes(k),"conflict both ways "+k+" "+o);}
  Check(ExtremeType.Of(ExtremeKind.ColdSnap).Excludes(ExtremeKind.Heatwave),"cold against heat");Check(!ExtremeType.Of(ExtremeKind.HeavyRain).Excludes(ExtremeKind.Thunderstorm),"rain with thunder");Check(!ExtremeType.Of(ExtremeKind.ColdSnap).Excludes(ExtremeKind.Blizzard),"cold with blizzard");
  Check(ExtremeType.Of(ExtremeKind.DustStorm).Usual.Biomes==2,"dust only in the desert");Check((ExtremeType.Of(ExtremeKind.Blizzard).Usual.Biomes&2)==0,"no blizzard in the desert");Check((ExtremeType.Of(ExtremeKind.ToxicStorm).Usual.Biomes&7)==0,"toxic only in damaged country");
  Throws<ArgumentOutOfRangeException>(()=>ExtremeType.Of(ExtremeKind.None),"none");Throws<ArgumentOutOfRangeException>(()=>ExtremeType.Of((ExtremeKind)10),"ten");
  foreach(var bad in new[]{new[]{0,1,2,1,100,15,31,0,0,0,0},new[]{1001,1,2,1,100,15,31,0,0,0,0},new[]{1,0,2,1,100,15,31,0,0,0,0},new[]{1,3,2,1,100,15,31,0,0,0,0},new[]{1,1,721,1,100,15,31,0,0,0,0},new[]{1,1,2,0,100,15,31,0,0,0,0},new[]{1,1,2,1,24,15,31,0,0,0,0},new[]{1,1,2,1,151,15,31,0,0,0,0},new[]{1,1,2,1,100,0,31,0,0,0,0},new[]{1,1,2,1,100,16,31,0,0,0,0},new[]{1,1,2,1,100,15,0,0,0,0,0},new[]{1,1,2,1,100,15,32,0,0,0,0},new[]{1,1,2,1,100,15,31,26,0,0,0},new[]{1,1,2,1,100,15,31,-26,0,0,0},new[]{1,1,2,1,100,15,31,0,101,0,0},new[]{1,1,2,1,100,15,31,0,0,61,0},new[]{1,1,2,1,100,15,31,0,0,0,-2}})Throws<ArgumentOutOfRangeException>(()=>new ExtremeRule(true,bad[0],bad[1],bad[2],bad[3],bad[4],bad[5],bad[6],bad[7],bad[8],bad[9],bad[10],false),string.Join(",",bad));
 }
 /// <summary>Every event for itself: beginning, full strength, end, and what it does to temperature and weather.</summary>
 static void Effects()
 {
  foreach(var k in ExtremeType.Kinds)
  {
   var u=ExtremeType.Of(k).Usual;var l=new Land(k==ExtremeKind.Blizzard?.875:.3);var w=Plan(l,new Memory());var b=(SeasonBiome)Enumerable.Range(0,5).First(i=>(u.Biomes>>i&1)==1);double before=Out(l,b);Check(Is(before,Plain(l,b)),"normal before "+k);
   int begun=0,ended=0;w.Changed+=(e,on)=>{if(on)begun++;else ended++;};var ev=w.StartNow(k,1<<(int)b,10);Check(Is(Out(l,b),before),"no step at the start "+k);Check(ev.FadeIn==2000&&ev.End-ev.Begin==10000,"length "+k);double last=0,most=0;ulong from=l.Now.WorldTime;
   Pass(w,l,11,20,()=>{double d=Out(l,b)-Plain(l,b);if(k!=ExtremeKind.Blizzard){most=Math.Max(most,Math.Abs(d-last));last=d;}});Check(most<.35,"jump of "+most+" degrees in 20 parts "+k);Check(begun==1&&ended==1&&w.Record.Running.Length==0&&w.Record.Past.Length==1,"over "+k);Check(Is(Out(l,b),Plain(l,b)),"normal after "+k);
   ulong mid=from+5000;var s=w.Sky(b,mid);Check(s.Main==k&&Is(s.Shift,u.Temperature),"history "+k);var at=FarmClimate.At(l.Now,mid);double was=FarmClimate.Outside(at,b,60,mid);at.Weather=null;double plain=FarmClimate.Outside(at,b,60,mid);if(k==ExtremeKind.Blizzard)Check(was<=-1,"snow stays snow "+was);else Check(Is(was-plain,u.Temperature),"past temperature "+k+" "+(was-plain));
   Check(u.Rain<0?Is(s.Precipitation(12),12):Is(s.Precipitation(12),u.Rain),"rain "+k);Check(u.Fog<0?Is(s.Haze(3),3):Is(s.Haze(3),Math.Max(3,u.Fog)),"fog "+k);Check(u.Wind<0?Is(s.Breeze(9),9):Is(s.Breeze(9),u.Wind),"wind "+k);
   for(int o=0;o<5;o++)if(o!=(int)b)Check(!w.Sky((SeasonBiome)o,mid).Any,"elsewhere "+k);
  }
  // Strength: half of the way at 50 percent, more at 150, never above what the game can show.
  foreach(int p in new[]{25,50,100,150}){var l=new Land(.3);var w=Plan(l,new Memory());w.Configure(ExtremeKind.Thunderstorm,Rule(ExtremeKind.Thunderstorm,false,strength:p),0);w.StartNow(ExtremeKind.Thunderstorm,1,8);ulong m=l.Now.WorldTime+4000;var s=w.Sky(SeasonBiome.Forest,m);Check(Is(s.Shift,-3*p/100.0),"degrees at "+p);Check(Is(s.Precipitation(0),Math.Min(100,93*p/100.0)),"rain at "+p+" "+s.Precipitation(0));Check(s.Haze(0)<=60&&s.Breeze(0)<=100,"limits at "+p);}
  // The same whatever the number of ticks: nothing is added up.
  foreach(int step in new[]{1,7,333,900}){var l=new Land(.3);var w=Plan(l,new Memory());w.StartNow(ExtremeKind.Heatwave,0,24);Pass(w,l,12,step);for(int i=0;i<50;i++)w.Advance(l.Now.WorldTime);Check(Is(Out(l,SeasonBiome.Forest)-Plain(l,SeasonBiome.Forest),10),"ten degrees with step "+step);}
  {var l=new Land(.3);var w=Plan(l,new Memory());w.StartNow(ExtremeKind.ColdSnap,1,12);w.StartNow(ExtremeKind.HeavyRain,1,12);w.StartNow(ExtremeKind.Thunderstorm,1,12);Pass(w,l,6);var s=w.Sky(SeasonBiome.Forest,l.Now.WorldTime);Check(s.Main==ExtremeKind.Thunderstorm&&Is(s.Shift,-17)&&Is(s.Precipitation(0),93),"three together "+s.Main+" "+s.Shift+" "+s.Precipitation(0));}
 }
 static void Conflicts()
 {
  var l=new Land(.3);var w=Plan(l,new Memory());w.StartNow(ExtremeKind.Heatwave,1+2,24);Throws<InvalidOperationException>(()=>w.StartNow(ExtremeKind.ColdSnap,1,5),"cold in the heat");Throws<InvalidOperationException>(()=>w.StartNow(ExtremeKind.Heatwave,8,5),"twice");var cold=w.StartNow(ExtremeKind.ColdSnap,1+8,5);Check(cold.Biomes==8,"cold only where it is not hot");
  l.Blocked=31;Throws<InvalidOperationException>(()=>w.StartNow(ExtremeKind.DenseFog,0,5),"storm of the game or blood moon");l.Blocked=0;l.On=false;Throws<InvalidOperationException>(()=>w.StartNow(ExtremeKind.DenseFog,0,5),"without seasons");l.On=true;
  Throws<ArgumentOutOfRangeException>(()=>w.StartNow(ExtremeKind.DenseFog,32,5),"biome 6");Throws<ArgumentOutOfRangeException>(()=>w.StartNow(ExtremeKind.DenseFog,1,721),"too long");Throws<ArgumentOutOfRangeException>(()=>w.StartNow((ExtremeKind)77,1,7),"unknown");Throws<InvalidOperationException>(()=>w.EndNow(ExtremeKind.Drought),"not running");
  // Ended by an administrator: fades from the present strength and never rises again.
  foreach(double after in new[]{.3,1.0,3,22.9,23.9}){l=new Land(.3);w=Plan(l,new Memory());w.StartNow(ExtremeKind.Heatwave,1,24);Pass(w,l,after);double s=w.Sky(SeasonBiome.Forest,l.Now.WorldTime).Shift;var e=w.EndNow(ExtremeKind.Heatwave);double n=w.Sky(SeasonBiome.Forest,l.Now.WorldTime).Shift;Check(Math.Abs(s-n)<.1,"end without a step after "+after+": "+s+" > "+n);double high=n;Pass(w,l,2.1,20,()=>{double v=w.Sky(SeasonBiome.Forest,l.Now.WorldTime).Shift;Check(v<=high+.02,"rises again after "+after);high=Math.Min(high,v);});Check(w.Record.Running.Length==0&&w.Record.Past.Single().Cut==(after<22),"ended "+after+" "+e.Cut);}
  // No storm in the desert turns into rain, in no order.
  foreach(var a in ExtremeType.Kinds)foreach(var b in ExtremeType.Kinds){if(a==b)continue;l=new Land(.875);w=Plan(l,new Memory());w.StartNow(a,1,10);bool ok=true;try{w.StartNow(b,1,10);}catch(InvalidOperationException){ok=false;}Check(ok!=ExtremeType.Of(a).Excludes(b),a+" with "+b);}
 }
 /// <summary>Years of the plan: season, biome, pause, length, conflicts, and roughly the wanted number.</summary>
 static void Years()
 {
  var l=new Land(0);var m=new Memory();var w=Plan(l,m);long rev=0;foreach(var k in ExtremeType.Kinds)w.Configure(k,Rule(k,true,every:k==ExtremeKind.Drought?6:3,a:4,b:12,pause:24,seasons:k==ExtremeKind.Blizzard?8:k==ExtremeKind.Heatwave?2:15),rev++);
  var began=new List<KeyValuePair<ExtremeEvent,Season>>();w.Changed+=(e,on)=>{if(on)began.Add(new KeyValuePair<ExtremeEvent,Season>(e,l.Now.Season));};bool clash=false;Pass(w,l,24*28*12,100,()=>{var r=w.Record.Running;for(int i=0;i<r.Length;i++)for(int j=0;j<i;j++)if((r[i].Biomes&r[j].Biomes)!=0&&ExtremeType.Of(r[i].Kind).Excludes(r[j].Kind))clash=true;});Check(!clash,"contradicting events at once");
  foreach(var k in ExtremeType.Kinds)
  {
   var mine=began.Where(b=>b.Key.Kind==k).ToArray();var t=ExtremeType.Of(k);Console.WriteLine("  "+k+": "+mine.Length+" in 12 years of 28 days");Check(mine.Length>(k==ExtremeKind.Blizzard||k==ExtremeKind.Heatwave?6:20),"too rare "+k+" "+mine.Length);Check(mine.Length<336/3,"too often "+k);
   Check(mine.All(e=>(e.Key.Biomes&~t.Usual.Biomes)==0&&e.Key.Biomes!=0),"foreign biome "+k);if(!t.Wide)Check(mine.All(e=>(e.Key.Biomes&e.Key.Biomes-1)==0),"one biome "+k);Check(mine.All(e=>e.Key.End-e.Key.Begin>=4000&&e.Key.End-e.Key.Begin<=12000),"length "+k);for(int i=1;i<mine.Length;i++)Check(mine[i].Key.Begin>=mine[i-1].Key.End+24000,"pause "+k);
   if(k==ExtremeKind.Blizzard)Check(mine.All(e=>e.Value==Season.Winter),"blizzard outside of winter");if(k==ExtremeKind.Heatwave)Check(mine.All(e=>e.Value==Season.Summer),"heat outside of summer");
  }
  Check(w.Record.Past.Length==ExtremeRecord.MaximumHistory,"history limited");Check(m.Text.Length<20000,"file "+m.Text.Length);
  // Switched off: no event of its own.
  l=new Land(0);w=Plan(l,new Memory());Pass(w,l,24*60,500);Check(w.Record.Past.Length==0&&w.Record.Running.Length==0,"nothing without permission");
  // A blizzard in spring waits for frost in the forest and never comes in the summer heat.
  l=new Land(.3);w=Plan(l,new Memory());w.Configure(ExtremeKind.Blizzard,Rule(ExtremeKind.Blizzard,true,every:1,pause:1,biomes:1),0);Pass(w,l,24*3,200);Check(w.Record.Past.Length+w.Record.Running.Length==0,"snow in summer");
 }
 static void Storage()
 {
  // Stopping and starting again every few hours gives the same weather as one long run.
  Func<bool,string> run=restart=>{var l=new Land(0);var m=new Memory();var w=Plan(l,m,99);long rev=0;foreach(var k in ExtremeType.Kinds)w.Configure(k,Rule(k),rev++);string log="";for(int i=0;i<120;i++){Pass(w,l,7,100);if(restart){w.Stop();w=Plan(l,m,1);}log+=string.Join(";",w.Record.Running.Select(e=>e.Kind+" "+e.Biomes+" "+e.Begin+" "+e.End))+"|";}return log;};Check(run(false)==run(true),"restart changes the weather");Check(run(true).Contains("ColdSnap"),"something happened");
  {var l=new Land(.3);var m=new Memory();var w=Plan(l,m);w.StartNow(ExtremeKind.Heatwave,1,24);Pass(w,l,5);double t=Out(l,SeasonBiome.Forest);w=Plan(l,m);Check(Is(t,Out(l,SeasonBiome.Forest)),"temperature after a restart");
   // The world was saved a little earlier than the plan, for example after a crash.
   ulong save=l.Now.WorldTime-1500;l.To(save);l.Now.Weather=w=Plan(l,m);w.Advance(save);Check(w.Record.Running.Length==1,"lost after a crash");Pass(w,l,1);Check(w.Record.Running.Length==1&&w.Sky(SeasonBiome.Forest,l.Now.WorldTime).Any,"goes on after a crash");}
  // Clock set by an administrator: the remaining time stays.
  foreach(long by in new[]{240000L,-240000L,-2390000L}){var l=new Land(.3);var w=Plan(l,new Memory());w.Configure(ExtremeKind.DenseFog,Rule(ExtremeKind.DenseFog),0);w.StartNow(ExtremeKind.Heatwave,1,24);Pass(w,l,5);ulong left=w.Record.Running[0].End-l.Now.WorldTime;long fog=(long)(w.Record.Next[7]-l.Now.WorldTime);l.To((ulong)((long)l.Now.WorldTime+by));l.Now.Weather=w;w.Advance(l.Now.WorldTime);Check(w.Record.Running.Length==1&&w.Record.Running[0].End-l.Now.WorldTime==left,"clock "+by);Check((long)(w.Record.Next[7]-l.Now.WorldTime)==fog,"plan with the clock "+by);}
  // Without seasons no time passes for the plan.
  {var l=new Land(.3);var w=Plan(l,new Memory());w.StartNow(ExtremeKind.Heatwave,1,24);Pass(w,l,5);ulong left=w.Record.Running[0].End-l.Now.WorldTime;l.On=false;Pass(w,l,100);Check(!w.Active,"active without seasons");l.On=true;w.Advance(l.Now.WorldTime+1);Check(w.Record.Running[0].End-l.Now.WorldTime-1==left,"time without seasons");}
  // Wrong revision, damaged file, full disk.
  {var l=new Land(.3);var m=new Memory();var w=Plan(l,m);w.Configure(ExtremeKind.Drought,Rule(ExtremeKind.Drought),0);Throws<InvalidOperationException>(()=>w.Configure(ExtremeKind.Drought,Rule(ExtremeKind.Drought),0),"old revision");Throws<ArgumentException>(()=>w.Configure(ExtremeKind.Drought,Rule(ExtremeKind.Drought,storm:true),1),"storm for a drought");m.Full=true;Throws<IOException>(()=>w.Configure(ExtremeKind.Drought,Rule(ExtremeKind.Drought,false),1),"full disk");Check(w.Record.Rules[3].Enabled&&w.Record.Revision==1,"setting without storage");w.StartNow(ExtremeKind.Heatwave,1,9);Check(w.Problem!=null&&w.Record.Running.Length==1,"event with a full disk");m.Full=false;w.EndNow(ExtremeKind.Heatwave);Check(w.Problem==null,"problem gone");}
  string dir=Path.Combine(Path.GetTempPath(),"iwe-weather-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
  try
  {
   string file=Path.Combine(dir,"weather.txt");var l=new Land(.3);Func<ExtremeWeather> open=()=>{var w=new ExtremeWeather(new ExtremeFile(file),l,(s,e)=>reports.Add(s));w.Start(5,l.Now.WorldTime);return w;};var a=open();a.Configure(ExtremeKind.ColdSnap,Rule(ExtremeKind.ColdSnap),0);a.StartNow(ExtremeKind.Drought,0,50);string good=File.ReadAllText(file);Check(ExtremeRecord.Parse(good).Text==good,"read and written the same");
   foreach(string bad in new[]{"",good.Substring(0,good.Length/2),good.Replace("IWE-WEATHER-1","IWE-WEATHER-2"),good.Replace("rule.ColdSnap=1","rule.ColdSnap=0")}){File.WriteAllText(file,bad);File.Delete(file+".previous");var b=open();Check(b.Faulted&&!b.Active&&File.ReadAllText(file)==bad,"damaged file");b.Advance(l.Now.WorldTime+50);Check(!b.Sky(SeasonBiome.Forest,l.Now.WorldTime+9).Any&&File.ReadAllText(file)==bad,"damaged file untouched");Throws<InvalidOperationException>(()=>b.StartNow(ExtremeKind.Drought,0,5),"start with a damaged plan");}
   File.WriteAllText(file,"x");File.WriteAllText(file+".previous",good);var c=open();Check(!c.Faulted&&c.Problem!=null&&c.Record.Running.Length==1,"previous state");
   var random=new Random(4);for(int i=0;i<3000;i++){var t=good.ToCharArray();t[random.Next(t.Length)]=(char)random.Next(32,126);string s=new string(t);if(s==good)continue;try{ExtremeRecord.Parse(s);Check(false,"changed file accepted");}catch(InvalidDataException){checks++;}}
  }
  finally{Directory.Delete(dir,true);}
 }
 /// <summary>What plants, rooms and rain make of it, with the real rules of farming.</summary>
 static void Farming()
 {
  var rules=new FarmRules(true,true,true,true,100,0,true,true,100,3);var corn=PlantProfile.Of("plantedCorn1",PlantKind.Crop);Func<Land,Growth> grow=l=>FarmClimate.Open(l.Now,rules,corn,SeasonBiome.Forest,Out(l,SeasonBiome.Forest),false,true);
  var s=new Land(.13);var w=Plan(s,new Memory());Pass(w,s,12);w.StartNow(ExtremeKind.ColdSnap,1,36);var before=grow(s);Pass(w,s,24);var cold=grow(s);Console.WriteLine("  spring noon "+before.Factor.ToString("F2")+" > cold snap "+cold.Factor.ToString("F2")+" at "+Out(s,SeasonBiome.Forest).ToString("F1"));Check(cold.Factor<before.Factor&&(cold.Cause==GrowthCause.Cold||cold.Cause==GrowthCause.Frost),"cold snap slows growth");
  s=new Land(.375);w=Plan(s,new Memory());w.Configure(ExtremeKind.Heatwave,Rule(ExtremeKind.Heatwave,false,degrees:18),0);Pass(w,s,13);w.StartNow(ExtremeKind.Heatwave,1,48);before=grow(s);Pass(w,s,24);var hot=grow(s);Console.WriteLine("  summer noon "+before.Factor.ToString("F2")+" > heatwave "+hot.Factor.ToString("F2")+" at "+Out(s,SeasonBiome.Forest).ToString("F1"));Check(hot.Factor<before.Factor&&hot.Cause==GrowthCause.Heat,"heat slows growth");
  // Drought: the usual rain of the game does not fall, and the binding curve follows. Afterwards heavy rain fills the fields again.
  s=new Land(.3);w=Plan(s,new Memory());var log=new RainLog();log.Resume(s.Now.WorldTime);Action<double,double> rain=(hours,own)=>Pass(w,s,hours,100,()=>log.Track(s.Now.WorldTime,b=>RainLog.Rate(w.Sky(b,s.Now.WorldTime).Precipitation(own*100)/100),3));
  rain(6,.8);Check(log.Factor(SeasonBiome.Forest,s.Now.WorldTime)==1,"rain before the drought");w.StartNow(ExtremeKind.Drought,1,24*7);rain(2,.8);string curve="";ulong dry=log.LastWet(SeasonBiome.Forest,s.Now.WorldTime);foreach(var p in new[]{new[]{2.9,1},new[]{3.1,.75},new[]{4.1,.5},new[]{5.1,.25},new[]{6,.25}}){rain((dry+p[0]*24000-s.Now.WorldTime)/1000,.8);double f=log.Factor(SeasonBiome.Forest,s.Now.WorldTime);curve+=f+" ";Check(f==p[1],"drought after "+p[0]+" days: "+f);}Console.WriteLine("  drought with rain of the game all the time: "+curve);Check(log.Factor(SeasonBiome.Wasteland,s.Now.WorldTime)==1,"rain outside of the drought");
  w.EndNow(ExtremeKind.Drought);rain(2.2,0);w.StartNow(ExtremeKind.HeavyRain,1,6);rain(3,0);Check(log.Factor(SeasonBiome.Forest,s.Now.WorldTime)==1&&log.Raining(SeasonBiome.Forest),"heavy rain ends the drought "+log.Factor(SeasonBiome.Forest,s.Now.WorldTime)+" "+log.Raining(SeasonBiome.Forest)+" "+string.Join(" ",log.Spells(SeasonBiome.Forest).Select(x=>x.Amount.ToString("F1")+"@"+(s.Now.WorldTime-x.End))));Check(log.Factor(SeasonBiome.Desert,s.Now.WorldTime)<1||log.Days(SeasonBiome.Desert,s.Now.WorldTime)>0,"rain only where it falls");
 }
 static void Cost()
 {
  var l=new Land(.3);var m=new Memory();var w=Plan(l,m);long rev=0;foreach(var k in ExtremeType.Kinds)w.Configure(k,Rule(k,true,1,2,6,2),rev++);Pass(w,l,24*40);int writes=m.Writes;var clock=Stopwatch.StartNew();int gc=GC.CollectionCount(0);const int ticks=1000000;ulong t=l.Now.WorldTime;double sum=0;
  for(int i=0;i<ticks;i++){if(i%3==0)w.Advance(++t);}double advance=clock.Elapsed.TotalMilliseconds*1e6/ticks;clock.Restart();for(int i=0;i<ticks;i++)sum+=w.Sky((SeasonBiome)(i%5),t).Shift;double ask=clock.Elapsed.TotalMilliseconds*1e6/ticks;clock.Restart();for(int i=0;i<200000;i++)sum+=w.Sky((SeasonBiome)(i%5),t-(ulong)(i%200000)).Shift;double past=clock.Elapsed.TotalMilliseconds*1e6/200000;
  Console.WriteLine("  per tick "+advance.ToString("F0")+" ns, question "+ask.ToString("F0")+" ns, question about the past "+past.ToString("F0")+" ns, "+(GC.CollectionCount(0)-gc)+" collections, "+writes+" writes in 40 days with all events, file "+m.Text.Length+" bytes "+(sum==.123?"":""));Check(advance<20000&&ask<20000&&past<50000,"cost");Check(writes<3000,"writes "+writes);
 }
 static int Main()
 {
  foreach(var t in new Action[]{Types,Effects,Conflicts,Years,Storage,Farming,Cost}){int c=checks,f=failures;try{t();}catch(Exception e){failures++;Console.WriteLine("  FAIL "+t.Method.Name+" "+e);}Console.WriteLine((failures==f?"PASS ":"FAIL ")+t.Method.Name+" "+(checks-c));}Console.WriteLine((failures==0?"PASS":"FAIL")+" extreme weather, "+checks+" checks, "+failures+" failures");return failures==0?0:1;
 }
}
