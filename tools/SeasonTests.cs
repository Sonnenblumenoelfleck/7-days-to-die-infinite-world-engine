// Optional seasons without the game: state, storage, switching, messages to clients, climate. The effect in the game needs the in-game test.
using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using InfiniteWorld.Core;
static class SeasonTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<25)Console.WriteLine("  FAIL "+what);}
 static void Throws<T>(Action a,string what)where T:Exception{try{a();}catch(T){checks++;return;}catch(Exception e){Check(false,what+" gave "+e.GetType().Name);return;}Check(false,what);}
 sealed class Memory:ISeasonStore{public SeasonRecord Saved;public int Saves;public Exception FailSave,FailLoad;public SeasonRecord Load(out bool r){r=false;if(FailLoad!=null)throw FailLoad;return Saved;}public void Save(SeasonRecord r){if(FailSave!=null)throw FailSave;Saves++;Saved=SeasonRecord.Parse(r.Text);}}
 static readonly List<string> reports=new List<string>();static SeasonController Controller(ISeasonStore s,ulong time=24000){var c=new SeasonController(s,(w,e)=>reports.Add(w));c.Start(time);return c;}
 static ulong Run(SeasonController c,ulong time,long ticks,int step=50){for(long i=0;i<ticks;i+=step){time+=(ulong)step;c.Advance(time);}return time;}
 static void Record()
 {
  Check(!new SeasonRecord().Enabled&&new SeasonRecord().CycleDays==28,"off, 28 days");
  foreach(int days in new[]{4,14,28,56,112,365,1000}){var counts=new int[4];long cycle=(long)days*24000;long step=Math.Max(1,cycle/4000);for(long p=0;p<cycle;p+=step)counts[(int)new SeasonRecord(true,days,p).Season]++;Check(counts.Max()-counts.Min()<=1,"four equal seasons in "+days+" days: "+string.Join(",",counts));Check(new SeasonRecord(true,days,cycle-1).Season==Season.Winter&&new SeasonRecord(true,days,0).Season==Season.Spring,"order");
   var r=new SeasonRecord(true,days,cycle/3,77,5);Check(SeasonRecord.Parse(r.Text).Text==r.Text,"stored text");foreach(int other in new[]{4,14,28,56,112,999}){var n=r.With(true,other);Check(Math.Abs(n.Progress-r.Progress)<1.0/(other*24000)+1e-12&&n.Season==r.Season&&n.Revision==6,"point in the year is kept "+days+">"+other);}}
  foreach(int bad in new[]{0,-1,3,1001,int.MaxValue})Throws<ArgumentOutOfRangeException>(()=>new SeasonRecord(true,bad),"cycle "+bad);Throws<ArgumentOutOfRangeException>(()=>new SeasonRecord(true,28,28*24000),"position");
  string text=new SeasonRecord(true,28,1000,5,2).Text;for(int i=0;i<text.Length;i++){string t=text.Substring(0,i)+(text[i]=='0'?'1':'0')+text.Substring(i+1);if(t!=text)Throws<InvalidDataException>(()=>SeasonRecord.Parse(t),"changed character "+i);}foreach(string t in new[]{null,"","IWE-SEASONS-2\n",text.Substring(0,40),text+"x",new string('9',5000)})Throws<InvalidDataException>(()=>SeasonRecord.Parse(t),"damaged text");
 }
 static void Storage()
 {
  string folder=Path.Combine(Path.GetTempPath(),"iwe-season-"+Guid.NewGuid().ToString("N"));string file=Path.Combine(folder,"seasons.txt");
  try
  {
   var s=new SeasonFile(file);bool rec;Check(s.Load(out rec)==null&&!rec,"nothing stored yet");s.Save(new SeasonRecord(true,28,100,1,1));s.Save(new SeasonRecord(true,56,200,2,2));Check(s.Load(out rec).CycleDays==56&&!rec,"stored");File.WriteAllText(file,"broken");Check(s.Load(out rec).Revision==1&&rec,"previous state");
   s.Save(new SeasonRecord(false,14,0,3,3));Check(File.ReadAllText(file+".damaged")=="broken"&&s.Load(out rec).Revision==3,"damaged file is kept");File.WriteAllText(file,"broken2");File.WriteAllText(s.Previous,"broken3");Throws<InvalidDataException>(()=>s.Load(out rec),"nothing usable");
   var c=Controller(s);Check(c.State==SeasonModuleState.Faulted&&!c.Frame.Enabled&&File.ReadAllText(file)=="broken2","unreadable state: module off, file unchanged");c.Advance(99999);Check(File.ReadAllText(file)=="broken2","still unchanged");c.Configure(true,28,0,100000);Check(c.Active&&s.Load(out rec).Enabled,"set again by the administrator");
   File.WriteAllText(file+".tmp-"+Guid.NewGuid().ToString("N"),"rest of an interrupted write");Check(s.Load(out rec).Enabled,"interrupted write");
  }finally{foreach(var f in Directory.GetFiles(folder))File.Delete(f);Directory.Delete(folder);}
 }
 static void Control()
 {
  var m=new Memory();var c=Controller(m);int raised=0;c.Changed+=r=>raised++;Check(c.State==SeasonModuleState.Off&&!c.Active,"off without a file");Run(c,24000,48000);Check(c.Steps==0&&m.Saves==0&&raised==0&&c.Record.Position==0,"no work while off");
  c.Configure(true,28,0,72000);Check(c.Active&&m.Saved.Enabled&&raised==1,"on");ulong t=Run(c,72000,168000);Check(c.Record.Season==Season.Summer&&c.Record.Position==168000,"seven days later it is summer: "+c.Record.Position);
  c.Configure(false,28,1,t);long frozen=c.Record.Position;int saves=m.Saves;long steps=c.Steps;t=Run(c,t,500000);Check(c.Record.Position==frozen&&m.Saves==saves&&c.Steps==steps,"frozen while off");c.Configure(true,28,2,t);Check(c.Record.Position==frozen,"goes on where it was");t=Run(c,t,1000);Check(c.Record.Position==frozen+1000,"runs again");
  double p=c.Record.Progress;c.Configure(true,112,3,t);Check(Math.Abs(c.Record.Progress-p)<1e-6,"longer cycle without a jump");
  Throws<InvalidOperationException>(()=>c.Configure(true,28,3,t),"outdated request");Throws<ArgumentOutOfRangeException>(()=>c.Configure(true,2,4,t),"length");Check(c.Record.CycleDays==112&&c.Active,"unchanged after a refused request");
  long at=c.Record.Position;c.Advance(t+800000);Check(c.Record.Position==at&&c.TimeJumps==1,"time set forward is not time passed");c.Advance(10);Check(c.Record.Position==at&&c.TimeJumps==2,"time set back");c.Advance(60);Check(c.Record.Position==at+50,"runs from there");
  c.Synchronise(4,24000*30);Check(c.Record.Position==24000*30,"explicitly from the world time");c.Reset(5,24000*30+5);Check(c.Record.Position==0&&c.Record.Season==Season.Spring,"explicit reset");
  // Storage failure: a setting is refused as a whole, progress goes on and is stored later.
  m.FailSave=new IOException("full");Throws<IOException>(()=>c.Configure(false,28,6,24000*30+10),"not stored, not applied");Check(c.Active&&c.Record.CycleDays==112&&c.Record.Revision==6,"still as before");int before=reports.Count;t=Run(c,24000*30+10,20000);Check(c.Active&&c.Record.Position>=20000&&reports.Count-before<45,"progress continues, reports are limited "+(reports.Count-before));m.FailSave=null;t=Run(c,t,3000);Check(m.Saved.Position>20000,"stored later");
  // Restart, also in the middle.
  c.Shutdown();Check(c.Subscribers==0,"all listeners released");c.Shutdown();var d=Controller(m,t);Check(d.Active&&d.Record.Position==c.Record.Position&&d.Record.CycleDays==112,"after a restart");Check(d.Instance!=c.Instance,"new instance");Throws<InvalidOperationException>(()=>c.Configure(true,28,c.Record.Revision,t),"stopped module");Throws<InvalidOperationException>(()=>d.Start(5),"started twice");
  // A listener that fails harms nobody; a fault of the module gives the normal climate.
  int good=0;d.Changed+=r=>{throw new InvalidOperationException("client");};d.Changed+=r=>good++;d.Configure(true,28,d.Record.Revision,t);Check(good==1&&d.Active,"failing listener");int stored=m.Saves;d.Fault("weather",new InvalidOperationException());Check(d.State==SeasonModuleState.Faulted&&!d.Frame.Enabled&&good==2&&m.Saves==stored&&m.Saved.Enabled,"fault: off, stored state untouched");t=Run(d,t,1000);Check(m.Saves==stored,"no work after a fault");d.Configure(true,28,d.Record.Revision,t);Check(d.Active,"on again");
  var u=new Memory{FailLoad=new IOException("disk")};var e=Controller(u);Check(e.State==SeasonModuleState.Faulted&&u.Saves==0,"unreadable disk");
 }
 static void Cycles()
 {
  // 100 times on and off with several clients that join, leave and receive messages late or in the wrong order.
  var m=new Memory();var c=Controller(m);var random=new Random(4);var clients=new List<SeasonMirror>();var late=new List<KeyValuePair<SeasonMirror,SeasonFrame>>();Action<SeasonRecord> send=r=>{foreach(var one in clients)if(random.Next(4)==0)late.Add(new KeyValuePair<SeasonMirror,SeasonFrame>(one,c.Frame));else one.Accept(c.Frame);};c.Changed+=send;
  for(int i=0;i<5;i++)clients.Add(new SeasonMirror());ulong t=24000;long active=0;long heap=0;for(int i=0;i<200;i++)
  {
   if(i==40)heap=GC.GetTotalMemory(true);bool on=i%2==0;long keep=c.Record.Position;c.Configure(on,28,c.Record.Revision,t);Check(Math.Abs(c.Record.Position-keep)==0,"switching never moves the season");
   int run=random.Next(200,3000)/50*50;t=Run(c,t,run);if(on)active+=run;if(i%7==3){clients[random.Next(5)]=new SeasonMirror();}
   foreach(var x in late)x.Key.Accept(x.Value);late.Clear();foreach(var one in clients){one.Accept(c.Frame);Check(one.Active==on,"client agrees "+i);var r=one.At(t);Check(on?r!=null&&r.Position==c.Record.Position&&r.Season==c.Record.Season:r==null,"same season "+i);var place=new SeasonPlace(SeasonBiome.Forest,60,3);if(!on)Check(SeasonClimate.Temperature(r,place,7.5)==7.5&&SeasonClimate.Precipitation(r,SeasonBiome.Forest)==1&&SeasonClimate.SnowCover(r,place)==0,"normal climate");}
   Check(c.Subscribers==1,"one subscription");
  }
  Check(c.Record.Position==active%c.Record.CycleTicks,"only active time counts "+c.Record.Position+" "+active);Check(GC.GetTotalMemory(true)-heap<200000,"no growing memory");c.Shutdown();Check(c.Subscribers==0,"released");
 }
 static void Messages()
 {
  var c=Controller(new Memory());c.Configure(true,28,0,24000);var old=c.Frame;c.Configure(false,28,1,24000);var now=c.Frame;var m=new SeasonMirror();Check(m.At(5)==null&&!m.Known,"unknown: normal climate");Check(m.Accept(now)&&!m.Accept(old)&&!m.Active&&m.Stale==1,"late message switches nothing on");
  var other=Controller(new Memory());other.Configure(true,14,0,50);Check(m.Accept(other.Frame)&&m.Active,"another server");m.Clear();Check(!m.Active&&m.At(9)==null,"left the server");
  m.Accept(other.Frame);Check(m.At(1050).Position==other.Frame.Position+1000&&m.At(10).Position==other.Frame.Position&&m.At(9999999).Position==other.Frame.Position,"runs with the world time only");
  using(var s=new MemoryStream()){var f=other.Frame;f.Write(new BinaryWriter(s));Check(s.Length==SeasonFrame.Bytes,"size "+s.Length);byte[] b=s.ToArray();var r=SeasonFrame.Read(new BinaryReader(new MemoryStream(b)));Check(r.Instance==f.Instance&&r.Position==f.Position&&r.CycleDays==f.CycleDays&&r.Enabled&&r.WorldTime==f.WorldTime&&r.Revision==f.Revision,"round trip");
   for(int n=0;n<b.Length;n++){try{SeasonFrame.Read(new BinaryReader(new MemoryStream(b,0,n)));Check(false,"cut message "+n);}catch(IOException){checks++;}catch(InvalidDataException){checks++;}}var random=new Random(1);for(int i=0;i<5000;i++){var x=(byte[])b.Clone();for(int k=0;k<3;k++)x[random.Next(x.Length)]=(byte)random.Next(256);try{var g=SeasonFrame.Read(new BinaryReader(new MemoryStream(x)));new SeasonRecord(g.Enabled,g.CycleDays,g.Position,g.WorldTime,g.Revision);checks++;}catch(InvalidDataException){checks++;}}}
 }
 static void Climate()
 {
  const int n=2000;Func<double,SeasonRecord> at=p=>new SeasonRecord(true,1000,(long)(p*24000000)%24000000);
  foreach(SeasonBiome b in Enum.GetValues(typeof(SeasonBiome)))foreach(double altitude in new[]{40.0,180})foreach(double hour in new[]{2.0,13})
  {
   double normal=b==SeasonBiome.Desert?32:b==SeasonBiome.Snow?-8:18,last=double.NaN,min=99,max=-99;for(int i=0;i<=n;i++){var s=at(i/(double)n);var place=new SeasonPlace(b,altitude,hour);double t=SeasonClimate.Temperature(s,place,normal);if(!double.IsNaN(last))Check(Math.Abs(t-last)<.12,"no jump "+b+" "+t+" "+last);last=t;min=Math.Min(min,t);max=Math.Max(max,t);double a,q;SeasonClimate.Foliage(s,b,out a,out q);Check(a>=0&&a<=1&&q>=0&&q<=1&&SeasonClimate.SnowCover(s,place)<=1&&SeasonClimate.Precipitation(s,b)>0&&SeasonClimate.Fog(s,b)>0,"range");foreach(AnimalKind k in Enum.GetValues(typeof(AnimalKind))){double v=SeasonClimate.Activity(s,b,k,hour);Check(v>=.25&&v<=1,"activity");}}
   if(b==SeasonBiome.Forest&&altitude==40&&hour==13)Check(min<5&&max>31,"forest: "+min+" to "+max);if(b==SeasonBiome.Desert&&hour==13){Check(max>42,"desert summer "+max);foreach(double cold in new[]{-3.0,0,2,6,12,20})for(int i=0;i<=200;i++){double t=SeasonClimate.Temperature(at(i/200.0),new SeasonPlace(b,altitude,hour),cold);Check(t>=Math.Min(cold,0),"desert winter day not below zero "+t);}}if(b==SeasonBiome.Snow)Check(max<=2.001,"snow country stays cold "+max);
  }
  for(int h=0;h<240;h++)foreach(SeasonBiome b in Enum.GetValues(typeof(SeasonBiome))){double a=SeasonClimate.Temperature(at(.9),new SeasonPlace(b,60,h/10.0),10),z=SeasonClimate.Temperature(at(.9),new SeasonPlace(b,60,(h+1)/10.0%24),10);Check(Math.Abs(a-z)<1,"smooth over the day "+b+" "+h+" "+a+" "+z);}
  double rain=.6,snow=0;SeasonClimate.Fall(at(.875),SeasonBiome.Forest,-6,ref rain,ref snow);Check(rain==0&&snow>.3,"winter: snow");rain=.6;snow=0;SeasonClimate.Fall(at(.375),SeasonBiome.Forest,25,ref rain,ref snow);Check(snow==0&&rain>0&&rain<.6,"summer: less rain");rain=snow=0;SeasonClimate.Fall(at(.1),SeasonBiome.Forest,5,ref rain,ref snow);Check(rain==0&&snow==0,"no weather out of nothing");
  Check(SeasonClimate.Activity(at(.875),SeasonBiome.Forest,AnimalKind.Reptile,12)<SeasonClimate.Activity(at(.875),SeasonBiome.Forest,AnimalKind.Predator,12),"snakes sleep, wolves do not");int seen=0;for(int i=0;i<20000;i++){bool a=SeasonClimate.Appears(.4,7,i*13,-i*29,5000);if(a!=SeasonClimate.Appears(.4,7,i*13,-i*29,5000))Check(false,"repeatable");if(a)seen++;}Check(Math.Abs(seen/20000.0-.4)<.02,"share "+seen);
  var off=GrowingConditions.At(null,new SeasonPlace(SeasonBiome.Forest),12);Check(!off.Seasonal&&off.Growth==1&&off.FrostRisk==0&&off.Temperature==12,"farming: neutral");var w=GrowingConditions.At(at(.875),new SeasonPlace(SeasonBiome.Forest,60,3),5);Check(w.Seasonal&&w.Season==Season.Winter&&w.FrostRisk>.9&&w.Growth==0,"farming: frost");Check(GrowingConditions.At(at(.375),new SeasonPlace(SeasonBiome.Forest,60,12),14).Growth>1,"farming: summer");
  var clock=Stopwatch.StartNew();var r=at(.3);double sum=0;for(int i=0;i<1000000;i++)sum+=SeasonClimate.Temperature(r,new SeasonPlace(SeasonBiome.Forest,60,i%24),12);double ns=clock.Elapsed.TotalMilliseconds;var c=Controller(new Memory());clock.Restart();for(ulong i=0;i<1000000;i++)c.Advance(i);Console.WriteLine("  temperature "+ns.ToString("F0")+" ns, module switched off "+clock.Elapsed.TotalMilliseconds.ToString("F1")+" ns per tick");Check(sum!=0&&ns<5000,"cost");
 }
 static int Main()
 {
  foreach(var s in new Dictionary<string,Action>{{"record",Record},{"storage",Storage},{"control",Control},{"100 cycles",Cycles},{"messages",Messages},{"climate",Climate}}){int c=checks,f=failures;s.Value();Console.WriteLine((failures==f?"PASS":"FAIL")+" seasons "+s.Key+" checks="+(checks-c));}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" seasons total checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
