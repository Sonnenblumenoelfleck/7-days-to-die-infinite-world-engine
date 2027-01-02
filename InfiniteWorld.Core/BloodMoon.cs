using System;using System.Collections.Generic;using System.Globalization;using System.IO;
namespace InfiniteWorld.Core
{
 /// <summary>Game: IWE only watches. Off: no blood moon. Fixed: every n days. Random: within a range of days.</summary>
 public enum MoonMode:byte{Game,Off,Fixed,Random}
 public sealed class MoonRules
 {
  public const int MaximumDays=10000;
  public readonly MoonMode Mode;public readonly int Interval,Minimum,Maximum,Break;
  public MoonRules(MoonMode mode=MoonMode.Game,int interval=7,int minimum=4,int maximum=10,int pause=3)
  {
   string p=Problem(mode,interval,minimum,maximum,pause);if(p!=null)throw new ArgumentException(p);Mode=mode;Interval=interval;Minimum=minimum;Maximum=maximum;Break=pause;
  }
  /// <summary>Shortest distance of two blood moons in days. A break of n nights needs n+1 days.</summary>
  public int First{get{return Mode==MoonMode.Fixed?Interval:Math.Max(Minimum,Break+1);}}
  public int Last{get{return Mode==MoonMode.Fixed?Interval:Maximum;}}
  /// <summary>Null if the values can be used. A value is never corrected silently.</summary>
  public static string Problem(MoonMode mode,int interval,int minimum,int maximum,int pause)
  {
   if(mode>MoonMode.Random)return "Unbekannter Modus.";if(interval<1||interval>MaximumDays)return "Der feste Abstand muss 1 bis "+MaximumDays+" Tage sein.";if(minimum<1||minimum>MaximumDays||maximum<1||maximum>MaximumDays)return "Der kleinste und der größte Abstand müssen 1 bis "+MaximumDays+" Tage sein.";
   if(pause<0||pause>=MaximumDays)return "Die Mindestpause muss 0 bis "+(MaximumDays-1)+" Nächte sein.";if(minimum>maximum)return "Der kleinste Abstand ("+minimum+") ist größer als der größte ("+maximum+").";
   if(pause+1>maximum)return "Kein Tag ist möglich: "+pause+" Nächte Pause verlangen mindestens "+(pause+1)+" Tage Abstand, der größte Abstand ist aber "+maximum+".";return null;
  }
  public string Explanation
  {
   get
   {
    switch(Mode)
    {
     case MoonMode.Off:return "Es gibt keine Blutmondnächte.";case MoonMode.Fixed:return Interval==1?"Jede Nacht ist Blutmondnacht.":"Blutmondnacht alle "+Interval+" Tage, also "+(Interval-1)+(Interval==2?" Nacht":" Nächte")+" Pause dazwischen.";
     case MoonMode.Random:return "Nächste Blutmondnacht zufällig "+(First==Last?"genau "+First:First+"–"+Last)+(Last==1?" Tag":" Tage")+" nach der vorherigen, mindestens "+(First-1)+(First==2?" Nacht":" Nächte")+" Pause.";
     default:return "Das Spiel bestimmt die Blutmondnächte nach seinen eigenen Servereinstellungen.";
    }
   }
  }
 }
 /// <summary>
 /// What is stored of the plan. Next: day of the next one, 0 for none. Base: day from which the plan counts. Held: last night that really took place,
 /// 0 if none is known. Waiting: new rules came during a blood moon and decide about the next one after its end.
 /// </summary>
 public sealed class MoonRecord
 {
  private const string Header="IWE-BLOODMOON-1";
  public readonly MoonRules Rules;public readonly int Next,Base,Held;public readonly bool Waiting;public readonly ulong Seed,Random;public readonly long Revision;
  public MoonRecord(MoonRules rules,int next,int from,int held,bool waiting,ulong seed,ulong random,long revision)
  {
   if(rules==null)throw new ArgumentNullException("rules");if(next<0||from<0||held<0||revision<0)throw new ArgumentOutOfRangeException("next");Rules=rules;Next=next;Base=from;Held=held;Waiting=waiting;Seed=seed;Random=random;Revision=revision;
  }
  public string Text
  {
   get
   {
    var l=new List<KeyValuePair<string,string>>();Action<string,IFormattable> add=(k,v)=>l.Add(new KeyValuePair<string,string>(k,v.ToString(null,CultureInfo.InvariantCulture)));
    add("mode",(int)Rules.Mode);add("interval",Rules.Interval);add("minimum",Rules.Minimum);add("maximum",Rules.Maximum);add("break",Rules.Break);add("next",Next);add("base",Base);add("held",Held);add("waiting",Waiting?1:0);add("seed",Seed);add("random",Random);add("revision",Revision);return StateText.Write(Header,l);
   }
  }
  public static MoonRecord Parse(string text)
  {
   var t=StateText.Read(Header,text);int day=int.MaxValue/2;MoonRules rules;try{rules=new MoonRules((MoonMode)t.Int("mode",0,3),t.Int("interval",1,MoonRules.MaximumDays),t.Int("minimum",1,MoonRules.MaximumDays),t.Int("maximum",1,MoonRules.MaximumDays),t.Int("break",0,MoonRules.MaximumDays));}catch(ArgumentException e){throw new InvalidDataException("rules",e);}
   var r=new MoonRecord(rules,t.Int("next",0,day),t.Int("base",0,day),t.Int("held",0,day),t.Flag("waiting"),t.Unsigned("seed"),t.Unsigned("random"),t.Long("revision",0,long.MaxValue));t.Finished();return r;
  }
 }
 public interface IMoonStore{MoonRecord Load(out bool recovered);void Save(MoonRecord record);}
 public sealed class MoonFile:IMoonStore{private readonly StateFile file;public MoonFile(string path){file=new StateFile(path);}public MoonRecord Load(out bool recovered){return file.Load(MoonRecord.Parse,out recovered);}public void Save(MoonRecord r){file.Save(r.Text,MoonRecord.Parse);}}
 /// <summary>
 /// Decides on which day the next blood moon is; everything else about it belongs to the game. Runs on the main thread of the server. Works with days of the
 /// game, so a pause or a stopped server costs nothing. A day counts from its blood moon evening to the next morning.
 /// </summary>
 public sealed class MoonPlan
 {
  private readonly IMoonStore store;private readonly Action<string,Exception> report;
  public MoonRecord Record{get;private set;}
  /// <summary>After a fault the game plans alone, as without IWE. The stored plan is not touched.</summary>
  public string Problem{get;private set;}
  public bool Faulted{get;private set;}
  public bool Managed{get{return !Faulted&&Record!=null&&Record.Rules.Mode!=MoonMode.Game;}}
  public MoonPlan(IMoonStore store,Action<string,Exception> report){this.store=store;this.report=report;}
  /// <summary>gameLast: day from which the game itself counted, for a world that had no plan so far.</summary>
  public void Start(ulong seed,int today,int gameLast)
  {
   try{bool recovered;var r=store.Load(out recovered);if(recovered){Problem="Der letzte Stand war beschädigt; der vorige wurde übernommen.";report("plan-recovered",null);}Record=r??new MoonRecord(new MoonRules(),0,Math.Max(0,Math.Min(gameLast,today)),0,false,seed,seed^0xB100D3003UL,0);}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Record=new MoonRecord(new MoonRules(),0,0,0,false,seed,seed^0xB100D3003UL,0);Faulted=true;Problem="Der gespeicherte Blutmond-Plan ist beschädigt. Das Spiel plant nach seinen eigenen Einstellungen, bis hier neu gespeichert wird.";report("plan-unreadable",e);}
  }
  /// <summary>open: a blood moon could still begin this evening with its usual warning. running: one is taking place.</summary>
  public void Configure(MoonRules rules,long revision,int today,bool open,bool running)
  {
   if(rules==null)throw new ArgumentNullException("rules");if(revision!=Record.Revision)throw new InvalidOperationException("Der Blutmond-Plan wurde inzwischen geändert. Anzeige prüfen und erneut speichern.");var r=Record;
   MoonRecord next;if(running)next=new MoonRecord(rules,r.Next,r.Base,r.Held,true,r.Seed,r.Random,checked(r.Revision+1));
   else{next=Planned(new MoonRecord(rules,0,From(r,today),r.Held>today?0:r.Held,false,r.Seed,r.Random,checked(r.Revision+1)),today,open&&r.Held!=today?today:today+1);}
   store.Save(next);Record=next;Faulted=false;Problem=null;
  }
  private static int From(MoonRecord r,int today){int from=Math.Max(r.Base,r.Held);return from>today?0:from;}
  /// <summary>A day for the next one, not before the earliest. Counting goes on from the base, so nights that were missed do not shift the plan.</summary>
  private static MoonRecord Planned(MoonRecord r,int today,int earliest)
  {
   var rules=r.Rules;if(rules.Mode==MoonMode.Game||rules.Mode==MoonMode.Off)return With(r,0,r.Base,r.Random);long day=r.Base;var random=new SavedRandom(r.Random);
   if(rules.Mode==MoonMode.Fixed){long steps=Math.Max(1,(earliest-day+rules.Interval-1)/rules.Interval);day+=steps*rules.Interval;}
   else
   {
    if(r.Held>0)earliest=Math.Max(earliest,r.Held+rules.Break+1);
    // Long gaps are left out at once; what remains is still a chain of valid distances.
    long gap=earliest-day;if(gap>1000L*rules.Last)day+=(gap/rules.Last-1)*rules.Last;do day+=random.Range(rules.First,rules.Last);while(day<earliest);
   }
   return With(r,checked((int)day),r.Base,random.State);
  }
  private static MoonRecord With(MoonRecord r,int next,int from,ulong random){return new MoonRecord(r.Rules,next,from,r.Held,false,r.Seed,random,r.Revision);}
  /// <summary>Called with the day of the game whenever it may have changed. open and running as above. True if the plan is another one than before.</summary>
  public bool Advance(int today,bool open,bool running)
  {
   if(!Managed||running)return false;var r=Record;MoonRecord n=null;int earliest=open&&r.Held!=today?today:today+1;
   if(r.Waiting)n=Planned(new MoonRecord(r.Rules,0,From(r,today),r.Held>today?0:r.Held,false,r.Seed,r.Random,r.Revision),today,earliest);
   else if(r.Next==0)return false;
   else if(today>r.Next)n=Planned(new MoonRecord(r.Rules,0,r.Next,r.Held>today?0:r.Held,false,r.Seed,r.Random,r.Revision),today,earliest);
   // One was held out of turn. The promised break counts from it.
   else if(r.Rules.Mode==MoonMode.Random&&r.Held>0&&r.Next>r.Held&&r.Next-r.Held<=r.Rules.Break)n=Planned(new MoonRecord(r.Rules,0,r.Held,r.Held,false,r.Seed,r.Random,r.Revision),today,earliest);
   // The time was set back further than one distance: days that have not been yet no longer count.
   else if(r.Next-today>r.Rules.Last&&r.Base>today){int from=r.Rules.Mode==MoonMode.Fixed?r.Base%r.Rules.Interval:today;if(from>today)from=0;n=Planned(new MoonRecord(r.Rules,0,from,0,false,r.Seed,r.Random,r.Revision),today,today+1);}
   if(n==null||n.Text==r.Text)return false;Keep(n);return true;
  }
  /// <summary>A blood moon has begun, planned or not. Stored at once, so a restart during the night knows it.</summary>
  public bool Began(int day){var r=Record;if(Faulted||r==null||r.Held==day)return false;Keep(new MoonRecord(r.Rules,r.Next,r.Base,day,r.Waiting,r.Seed,r.Random,r.Revision));return true;}
  // The plan goes on in memory if the disk refuses; the next change stores it again.
  private void Keep(MoonRecord n){Record=n;try{store.Save(n);if(Problem==storing)Problem=null;}catch(Exception e)when(FaultPolicy.Handleable(e)){Problem=storing;report("plan-not-stored",e);}}
  private const string storing="Der Plan konnte nicht gespeichert werden.";
  /// <summary>Days as they would follow with these rules. An example for the operator; it does not use up anything of the real plan.</summary>
  public static int[] Example(MoonRecord r,int count)
  {
   if(r.Next==0||r.Waiting||r.Rules.Mode<MoonMode.Fixed)return new int[0];var days=new int[count];var random=new SavedRandom(r.Random);long day=r.Next;for(int i=0;i<count;i++){if(day>int.MaxValue/4){Array.Resize(ref days,i);break;}days[i]=(int)day;day+=random.Range(r.Rules.First,r.Rules.Last);}return days;
  }
 }
}
