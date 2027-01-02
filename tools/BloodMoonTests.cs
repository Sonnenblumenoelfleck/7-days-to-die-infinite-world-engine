// Plan of the blood moon without the game: rules, distances, missed nights, time set back, storage.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using InfiniteWorld.Core;
static class BloodMoonTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+what);}}
 static void Throws<T>(Action a,string what)where T:Exception{try{a();}catch(T){checks++;return;}catch(Exception e){Check(false,what+": "+e.GetType().Name);return;}Check(false,what+": nothing thrown");}
 sealed class Store:IMoonStore{public string Text;public int Saves;public bool Refuse;public MoonRecord Load(out bool r){r=false;return Text==null?null:MoonRecord.Parse(Text);}public void Save(MoonRecord m){if(Refuse)throw new IOException("full");Text=m.Text;Saves++;}}
 static MoonPlan New(Store s,int today=1,int last=0,ulong seed=7){var p=new MoonPlan(s,(w,e)=>{});p.Start(seed,today,last);return p;}
 /// <summary>The game as its IL does it: a blood moon from the evening of its day to the next morning, hour by hour.</summary>
 static List<int> Play(MoonPlan p,int from,int days,Action<int,int,bool> each=null)
 {
  var held=new List<int>();bool running=false;int native=p.Record.Next;
  for(int d=from;d<from+days;d++)for(int h=0;h<24;h++)
  {
   bool moon=native>0&&(d==native&&h>=22||d==native+1&&h<4);if(moon&&!running){running=true;p.Began(native);held.Add(native);}
   if(!moon){running=false;p.Advance(d,h<8,false);native=p.Record.Next;}else p.Advance(d,h<8,true);if(each!=null)each(d,h,moon);
  }
  return held;
 }
 static int[] Gaps(List<int> l){return l.Zip(l.Skip(1),(a,b)=>b-a).ToArray();}
 static MoonRules Fixed(int n){return new MoonRules(MoonMode.Fixed,n);}static MoonRules Random(int a,int b,int p){return new MoonRules(MoonMode.Random,7,a,b,p);}
 static int Main()
 {
  // Rules. Values that leave no day are refused, never corrected.
  var d=new MoonRules();Check(d.Mode==MoonMode.Game&&d.Minimum==4&&d.Maximum==10&&d.Break==3,"defaults");
  Throws<ArgumentException>(()=>Random(11,10,0),"min above max");Throws<ArgumentException>(()=>Random(1,3,3),"break leaves no day");Throws<ArgumentException>(()=>Fixed(0),"fixed 0");Throws<ArgumentException>(()=>Fixed(-3),"fixed below 0");Throws<ArgumentException>(()=>Random(1,10001,0),"too far");Throws<ArgumentException>(()=>new MoonRules((MoonMode)9),"mode");
  Check(Random(1,10,3).First==4&&Random(6,10,3).First==6&&Random(4,10,3).Explanation=="Nächste Blutmondnacht zufällig 4–10 Tage nach der vorherigen, mindestens 3 Nächte Pause.","range and text: "+Random(4,10,3).Explanation);Check(Random(1,4,3).First==4&&Random(1,4,3).Last==4,"one day left");
  // A world that never had a plan: the game decides, nothing is written.
  var s=new Store();var p=New(s,30,28);Check(!p.Managed&&s.Text==null&&!p.Advance(31,true,false),"default leaves the game alone");
  // Fixed distances: 1, 3, 7, 14, 28 and odd ones; like the game they begin at day n.
  foreach(int n in new[]{1,2,3,5,7,14,28,45,333}){s=new Store();p=New(s);p.Configure(Fixed(n),0,1,true,false);var held=Play(p,1,Math.Max(30,n*4+1));Check(held.Count>=4&&held[0]==n&&Gaps(held).All(g=>g==n),"every "+n+": "+string.Join(",",held.Take(6)));}
  // Off.
  s=new Store();p=New(s);p.Configure(new MoonRules(MoonMode.Off),0,1,true,false);Check(p.Managed&&p.Record.Next==0&&Play(p,1,400).Count==0,"off");p.Configure(Fixed(7),1,401,true,false);Check(p.Record.Next>=401&&p.Record.Next%7==0,"on again "+p.Record.Next);
  // Random: inside the range, all distances occur, none preferred.
  foreach(var r in new[]{Random(4,10,3),Random(1,10,3),Random(1,1,0),Random(5,5,4),Random(3,20,0)})
  {
   s=new Store();p=New(s);p.Configure(r,0,1,true,false);var g=Gaps(Play(p,1,20000));int width=r.Last-r.First+1;Check(g.Min()>=r.First&&g.Max()<=r.Last&&g.Min()>r.Break,"range "+r.First+"-"+r.Last+" got "+g.Min()+"-"+g.Max());
   var c=Enumerable.Range(r.First,width).Select(x=>g.Count(y=>y==x)).ToArray();double mean=g.Length/(double)width,chi=c.Sum(x=>(x-mean)*(x-mean)/mean);Check(chi<=3*width+10,"even "+string.Join(",",c));
  }
  // Same seed, same plan; another seed, another plan.
  Func<ulong,string> row=seed=>{var q=New(new Store(),1,0,seed);q.Configure(Random(2,30,0),0,1,true,false);return string.Join(",",Play(q,1,600));};Check(row(5)==row(5)&&row(5)!=row(6),"seed");
  // Restart at every hour of 120 days changes nothing, also in the middle of a blood moon.
  s=new Store();p=New(s);p.Configure(Random(2,6,1),0,1,true,false);string whole=string.Join(",",Play(p,1,120));s=new Store();p=New(s);p.Configure(Random(2,6,1),0,1,true,false);
  {var held=new List<int>();int native=p.Record.Next;bool running=false;for(int day=1;day<=120;day++)for(int h=0;h<24;h++){p=New(s,day,0);bool moon=native>0&&(day==native&&h>=22||day==native+1&&h<4);if(moon&&!running){p.Began(native);held.Add(native);}running=moon;if(!moon){p.Advance(day,h<8,false);native=p.Record.Next;}}Check(string.Join(",",held)==whole,"restarts: "+string.Join(",",held)+" / "+whole);}
  // Time without change of the day costs nothing and writes nothing.
  int saves=s.Saves;for(int i=0;i<1000;i++)p.Advance(120,false,false);Check(s.Saves<=saves+1,"writes "+(s.Saves-saves));
  // New rules during a blood moon wait for its end.
  s=new Store();p=New(s);p.Configure(Fixed(7),0,1,true,false);p.Began(7);p.Configure(Fixed(3),1,7,false,true);Check(p.Record.Next==7&&p.Record.Waiting&&!p.Advance(8,true,true),"running");p=New(s,8);Check(p.Record.Waiting,"waits after a restart");Check(p.Advance(8,true,false)&&p.Record.Next==10&&!p.Record.Waiting,"after it "+p.Record.Next);
  s=new Store();p=New(s);p.Configure(Fixed(7),0,1,true,false);p.Began(7);p.Configure(new MoonRules(MoonMode.Off),1,7,false,true);p.Advance(8,true,false);Check(p.Record.Next==0,"off after it");
  // A change on the same day after the warning does not surprise anybody in the evening.
  s=new Store();p=New(s,14,0);p.Configure(Fixed(7),0,14,false,false);Check(p.Record.Next==21,"after the warning "+p.Record.Next);p.Configure(Fixed(7),1,14,true,false);Check(p.Record.Next==14,"before the warning "+p.Record.Next);
  // Missed nights: the rhythm stays, nothing is caught up.
  s=new Store();p=New(s);p.Configure(Fixed(7),0,1,true,false);p.Advance(40,true,false);Check(p.Record.Next==42,"jump "+p.Record.Next);p.Advance(50000,true,false);Check(p.Record.Next>=50000&&p.Record.Next%7==0,"far jump");
  s=new Store();p=New(s);p.Configure(Random(4,10,3),0,1,true,false);var clock=System.Diagnostics.Stopwatch.StartNew();p.Advance(900000000,true,false);Check(p.Record.Next>=900000000&&p.Record.Next<=900000010&&clock.ElapsedMilliseconds<500,"random far jump "+p.Record.Next);
  // Time set back by an administrator.
  s=new Store();p=New(s);p.Configure(Fixed(7),0,1,true,false);p.Advance(100,true,false);p.Advance(3,true,false);Check(p.Record.Next==7,"back "+p.Record.Next);s=new Store();p=New(s);p.Configure(Random(4,10,3),0,1,true,false);p.Advance(100,true,false);p.Advance(3,true,false);Check(p.Record.Next>3&&p.Record.Next<=13,"random back "+p.Record.Next);
  // One out of turn: the break counts from it, a fixed rhythm stays.
  s=new Store();p=New(s);p.Configure(Random(8,10,7),0,1,true,false);int due=p.Record.Next;p.Began(due-1);p.Advance(due,true,false);Check(p.Record.Next-(due-1)>=8,"break after an extra one");s=new Store();p=New(s);p.Configure(Fixed(7),0,1,true,false);p.Began(5);p.Advance(6,true,false);Check(p.Record.Next==7,"fixed after an extra one");
  // Two administrators.
  Throws<InvalidOperationException>(()=>p.Configure(Fixed(3),0,6,true,false),"old revision");Check(p.Record.Rules.Interval==7,"kept");
  // A full disk: a change is refused, a running plan goes on.
  s.Refuse=true;Throws<IOException>(()=>p.Configure(Fixed(3),p.Record.Revision,6,true,false),"full disk");Check(p.Record.Rules.Interval==7,"kept after the full disk");p.Advance(8,true,false);Check(p.Record.Next==14&&p.Problem!=null,"goes on in memory");s.Refuse=false;p.Advance(15,true,false);Check(p.Problem==null&&MoonRecord.Parse(s.Text).Next==21,"stored again");
  // Forecast equals what comes.
  s=new Store();p=New(s);p.Configure(Random(4,10,3),0,1,true,false);var example=MoonPlan.Example(p.Record,12);Check(Play(p,1,200).Take(12).SequenceEqual(example),"forecast");
  // Files: round trip, damage, previous state, damaged copies are kept.
  string dir=Path.Combine(Path.GetTempPath(),"iwe-moon-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
  try
  {
   string file=Path.Combine(dir,"bloodmoon.txt");var f=new MoonFile(file);bool rec;Check(f.Load(out rec)==null&&!rec,"empty");f.Save(p.Record);Check(f.Load(out rec).Text==p.Record.Text,"round trip");var older=p.Record.Text;p.Configure(Fixed(9),p.Record.Revision,300,true,false);f.Save(p.Record);
   string text=File.ReadAllText(file);int bad=0;for(int i=0;i<text.Length;i++){var c=text.ToCharArray();c[i]=c[i]=='1'?'2':'1';if(new string(c)==text)continue;try{MoonRecord.Parse(new string(c));bad++;}catch(InvalidDataException){}}Check(bad==0,"changed characters accepted: "+bad);for(int i=0;i<text.Length;i+=7)Throws<InvalidDataException>(()=>MoonRecord.Parse(text.Substring(0,i)),"cut at "+i);
   File.WriteAllText(file,"x");Check(f.Load(out rec).Text==older&&rec,"previous");var q=new MoonPlan(f,(w,e)=>{});q.Start(1,300,0);Check(q.Managed&&q.Problem!=null,"recovered plan");f.Save(p.Record);Check(File.ReadAllText(file+".damaged")=="x","damaged copy");
   File.WriteAllText(file,"x");File.WriteAllText(file+".previous","y");q=new MoonPlan(f,(w,e)=>{});q.Start(1,300,0);Check(q.Faulted&&!q.Managed&&File.ReadAllText(file)=="x","damaged: the game plans, the file stays");q.Configure(Fixed(7),0,300,true,false);Check(q.Managed&&q.Record.Next==301,"set up again "+q.Record.Next);
  }
  finally{Directory.Delete(dir,true);}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" blood moon "+checks+" checks, "+failures+" failures");return failures==0?0:1;
 }
}
