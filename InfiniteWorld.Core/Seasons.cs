using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;
namespace InfiniteWorld.Core
{
 public enum Season:byte{Spring,Summer,Autumn,Winter}
 public enum SeasonBiome:byte{Forest,Desert,Snow,Wasteland,Burnt}
 /// <summary>
 /// Stored state of the optional seasons. Position counts world time ticks (24000 a day) inside the current cycle. World time that passes while the
 /// seasons are off is never counted.
 /// </summary>
 public sealed class SeasonRecord
 {
  public const int DayTicks=24000,MinimumDays=4,MaximumDays=1000,DefaultDays=28;private const string Header="IWE-SEASONS-1";
  public readonly bool Enabled;public readonly int CycleDays;public readonly long Position,Revision;public readonly ulong WorldTime;/// <summary>Extreme weather of this server, or null. Not stored here; it only goes along so that every question about the climate gets the same answer.</summary>
  public ExtremeWeather Weather;
  public long CycleTicks{get{return (long)CycleDays*DayTicks;}}
  public SeasonRecord(bool enabled=false,int cycleDays=DefaultDays,long position=0,ulong worldTime=0,long revision=0)
  {
   if(cycleDays<MinimumDays||cycleDays>MaximumDays)throw new ArgumentOutOfRangeException("cycleDays","The cycle has "+MinimumDays+" to "+MaximumDays+" days");if(position<0||position>=(long)cycleDays*DayTicks)throw new ArgumentOutOfRangeException("position");if(revision<0)throw new ArgumentOutOfRangeException("revision");
   Enabled=enabled;CycleDays=cycleDays;Position=position;WorldTime=worldTime;Revision=revision;
  }
  /// <summary>0 to below 1. Each quarter is one season, whatever the length of the cycle.</summary>
  public double Progress{get{return Position/(double)CycleTicks;}}
  public Season Season{get{return (Season)(int)Math.Min(3,Position*4/CycleTicks);}}
  /// <summary>Share of the current season that has passed.</summary>
  public double SeasonProgress{get{return (Position*4%CycleTicks)/(double)CycleTicks;}}
  public int DayOfCycle{get{return (int)(Position/DayTicks)+1;}}
  /// <summary>Another length keeps the point in the year: middle of summer stays middle of summer.</summary>
  public SeasonRecord With(bool enabled,int cycleDays){if(cycleDays<MinimumDays||cycleDays>MaximumDays)throw new ArgumentOutOfRangeException("cycleDays");long next=(long)cycleDays*DayTicks;return new SeasonRecord(enabled,cycleDays,Math.Min(next-1,(long)((decimal)Position*next/CycleTicks)),WorldTime,checked(Revision+1));}
  public string Text{get{string body=string.Format(CultureInfo.InvariantCulture,"{0}\nenabled={1}\ncycleDays={2}\nposition={3}\nworldTime={4}\nrevision={5}\n",Header,Enabled?1:0,CycleDays,Position,WorldTime,Revision);return body+"check="+Check(body)+"\n";}}
  private static string Check(string body){byte[] b=Encoding.UTF8.GetBytes(body);return BitConverter.ToString(AtomicFile.Hash(b,0,b.Length),0,16).Replace("-","").ToLowerInvariant();}
  public static SeasonRecord Parse(string text)
  {
   try
   {
    if(text==null||text.Length>2048)throw new InvalidDataException("size");int at=text.LastIndexOf("check=",StringComparison.Ordinal);if(at<0||!text.StartsWith(Header+"\n",StringComparison.Ordinal))throw new InvalidDataException("version");if(text.Substring(at)!="check="+Check(text.Substring(0,at))+"\n")throw new InvalidDataException("checksum");
    var v=text.Substring(0,at).Split('\n').Skip(1).Where(l=>l.Length>0).Select(l=>l.Split('=')).ToDictionary(p=>p[0],p=>p[1]);if(v.Count!=5||v["enabled"]!="0"&&v["enabled"]!="1")throw new InvalidDataException("fields");var c=CultureInfo.InvariantCulture;
    return new SeasonRecord(v["enabled"]=="1",int.Parse(v["cycleDays"],NumberStyles.None,c),long.Parse(v["position"],NumberStyles.None,c),ulong.Parse(v["worldTime"],NumberStyles.None,c),long.Parse(v["revision"],NumberStyles.None,c));
   }
   catch(Exception e)when(!(e is InvalidDataException)&&!(e is OutOfMemoryException)){throw new InvalidDataException("Season state is damaged: "+e.GetType().Name,e);}
  }
 }
 public interface ISeasonStore{/// <summary>Null if nothing has been stored yet. Throws InvalidDataException if what is there cannot be used.</summary>
  SeasonRecord Load(out bool recovered);void Save(SeasonRecord record);}
 /// <summary>One small file per saved game, with the previous state next to it. A damaged file is never overwritten silently.</summary>
 public sealed class SeasonFile:ISeasonStore
 {
  private readonly string path;public SeasonFile(string path){this.path=path??throw new ArgumentNullException("path");}
  public string Previous{get{return path+".previous";}}
  public SeasonRecord Load(out bool recovered)
  {
   recovered=false;bool main=File.Exists(path),previous=File.Exists(Previous);if(!main&&!previous)return null;Exception problem=null;if(main)try{return SeasonRecord.Parse(Read(path));}catch(InvalidDataException e){problem=e;}
   if(previous)try{var r=SeasonRecord.Parse(Read(Previous));recovered=true;return r;}catch(InvalidDataException e){problem=problem??e;}
   throw new InvalidDataException("Season state is damaged and has no usable copy",problem);
  }
  private static string Read(string file){if(new FileInfo(file).Length>4096)throw new InvalidDataException("size");return File.ReadAllText(file);}
  public void Save(SeasonRecord record)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
   // The copy is replaced only by a state that can be read. A damaged file is kept under a name of its own.
   if(File.Exists(path)){string old=null;try{old=Read(path);SeasonRecord.Parse(old);}catch(InvalidDataException){string kept=path+".damaged";if(!File.Exists(kept))File.Copy(path,kept);old=null;}if(old!=null)AtomicFile.WriteText(Previous,old);}
   AtomicFile.WriteText(path,record.Text);
  }
 }
 public enum SeasonModuleState:byte{NotStarted,Off,Active,Faulted,Stopped}
 public struct SeasonFrame
 {
  public const int Bytes=16+1+8+4+8+8;public Guid Instance;public bool Enabled;public long Revision,Position;public int CycleDays;public ulong WorldTime;
  public void Write(BinaryWriter w){w.Write(Instance.ToByteArray());w.Write(Enabled);w.Write(Revision);w.Write(CycleDays);w.Write(Position);w.Write(WorldTime);}
  public static SeasonFrame Read(BinaryReader r)
  {
   var id=r.ReadBytes(16);if(id.Length!=16)throw new InvalidDataException("Season message");byte enabled=r.ReadByte();var f=new SeasonFrame{Instance=new Guid(id),Enabled=enabled==1,Revision=r.ReadInt64(),CycleDays=r.ReadInt32(),Position=r.ReadInt64(),WorldTime=r.ReadUInt64()};
   if(enabled>1||f.Instance==Guid.Empty||f.Revision<0||f.CycleDays<SeasonRecord.MinimumDays||f.CycleDays>SeasonRecord.MaximumDays||f.Position<0||f.Position>=(long)f.CycleDays*SeasonRecord.DayTicks)throw new InvalidDataException("Season message");return f;
  }
 }
 /// <summary>
 /// The only authority over the seasons; runs on the server's main thread. A change is stored first and takes effect only after that. A fault
 /// switches the module off without touching the stored state, and the world goes on with its normal climate.
 /// </summary>
 public sealed class SeasonController
 {
  /// <summary>A larger step of the world time is a time set by an administrator, not time that has passed.</summary>
  public const ulong LargestStep=SeasonRecord.DayTicks/2;public const long SaveEvery=2000;
  private readonly ISeasonStore store;private readonly Action<string,Exception> report;private SeasonRecord current;private long savedPosition;private ulong saveRetryAt;public readonly Guid Instance=Guid.NewGuid();
  public SeasonModuleState State{get;private set;}public string Problem{get;private set;}public long TimeJumps{get;private set;}public long Steps{get;private set;}
  /// <summary>Raised after every change that clients have to know. One subscription per user; Shutdown releases all.</summary>
  public event Action<SeasonRecord> Changed;public int Subscribers{get{return Changed==null?0:Changed.GetInvocationList().Length;}}
  public SeasonController(ISeasonStore store,Action<string,Exception> report){this.store=store??throw new ArgumentNullException("store");this.report=report??((s,e)=>{});current=new SeasonRecord();}
  /// <summary>Set once the events are running; part of every record from then on.</summary>
  public ExtremeWeather Weather;public SeasonRecord Record{get{current.Weather=Weather;return current;}}public bool Active{get{return State==SeasonModuleState.Active;}}
  public void Start(ulong worldTime)
  {
   if(State!=SeasonModuleState.NotStarted)throw new InvalidOperationException("Seasons have been started already");
   try{bool recovered;var r=store.Load(out recovered);if(recovered){Problem="Der letzte Stand war beschädigt. Der vorherige wurde geladen.";report("season-state-recovered",null);}if(r!=null)current=r;State=current.Enabled?SeasonModuleState.Active:SeasonModuleState.Off;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Gespeicherter Stand nicht lesbar: "+e.Message;State=SeasonModuleState.Faulted;report("season-state-unreadable",e);return;}
   // Server stopped in between: the world time stands still then. A small difference comes from an older save of the world.
   savedPosition=current.Position;if(current.WorldTime==0)Rebase(worldTime);
  }
  private void Rebase(ulong worldTime){current=new SeasonRecord(current.Enabled,current.CycleDays,current.Position,worldTime,current.Revision);}
  /// <summary>Called every tick. Without work, storage or allocation while the seasons are off.</summary>
  public void Advance(ulong worldTime)
  {
   if(State!=SeasonModuleState.Active||worldTime==current.WorldTime)return;
   try
   {
    Steps++;if(worldTime<current.WorldTime||worldTime-current.WorldTime>LargestStep){TimeJumps++;Rebase(worldTime);Store();Raise();return;}
    var before=current.Season;current=new SeasonRecord(true,current.CycleDays,(current.Position+(long)(worldTime-current.WorldTime))%current.CycleTicks,worldTime,current.Revision);
    if(current.Season!=before||Math.Abs(current.Position-savedPosition)>=SaveEvery)Store();if(current.Season!=before)Raise();
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){Fail("season-advance",e);}
  }
  // Progress may be stored a little later; the seasons go on. Settings are different, see Apply.
  private void Store(){if(current.WorldTime<saveRetryAt&&saveRetryAt-current.WorldTime<=1000)return;try{store.Save(current);savedPosition=current.Position;saveRetryAt=0;}catch(Exception e)when(FaultPolicy.Handleable(e)){saveRetryAt=current.WorldTime+500;report("season-progress-not-stored",e);}}
  private void Fail(string where,Exception e){State=SeasonModuleState.Faulted;Problem="Abgeschaltet nach Fehler: "+e.GetType().Name;report(where,e);Raise();}
  /// <summary>A part of the module outside of this class has failed.</summary>
  public void Fault(string where,Exception e){if(State==SeasonModuleState.Active)Fail(where,e);}
  private void Raise(){var h=Changed;if(h==null)return;foreach(Action<SeasonRecord> one in h.GetInvocationList())try{one(current);}catch(Exception e)when(FaultPolicy.Handleable(e)){report("season-listener",e);}}
  private void Apply(SeasonRecord next,long expectedRevision,ulong worldTime,bool replaceDamaged=false)
  {
   if(State==SeasonModuleState.NotStarted||State==SeasonModuleState.Stopped)throw new InvalidOperationException("Die Jahreszeiten sind nicht bereit.");if(expectedRevision!=current.Revision)throw new InvalidOperationException("Der Stand wurde inzwischen geändert. Anzeige aktualisieren und erneut versuchen.");
   next=new SeasonRecord(next.Enabled,next.CycleDays,next.Position,worldTime,next.Revision);store.Save(next);current=next;savedPosition=next.Position;Problem=null;State=next.Enabled?SeasonModuleState.Active:SeasonModuleState.Off;Raise();
  }
  /// <summary>Switch on or off, or change the length. Progress is kept in all cases.</summary>
  public void Configure(bool enabled,int cycleDays,long expectedRevision,ulong worldTime){Advance(worldTime);Apply(current.With(enabled,cycleDays),expectedRevision,worldTime);}
  /// <summary>Back to the first day of spring. Only on explicit request.</summary>
  public void Reset(long expectedRevision,ulong worldTime){Apply(new SeasonRecord(current.Enabled,current.CycleDays,0,worldTime,checked(current.Revision+1)),expectedRevision,worldTime);}
  /// <summary>Take the point in the year from the world time. Only on explicit request, because the season may jump.</summary>
  public void Synchronise(long expectedRevision,ulong worldTime){Apply(new SeasonRecord(current.Enabled,current.CycleDays,(long)(worldTime%(ulong)current.CycleTicks),worldTime,checked(current.Revision+1)),expectedRevision,worldTime);}
  public SeasonFrame Frame{get{return new SeasonFrame{Instance=Instance,Enabled=Active,Revision=current.Revision,CycleDays=current.CycleDays,Position=current.Position,WorldTime=current.WorldTime};}}
  public void Shutdown(){if(State==SeasonModuleState.Stopped)return;if(State==SeasonModuleState.Active)try{store.Save(current);}catch(Exception e)when(FaultPolicy.Handleable(e)){report("season-final-save",e);}Changed=null;State=SeasonModuleState.Stopped;}
 }
 /// <summary>What a client knows. It follows the server and has no way to change anything.</summary>
 public sealed class SeasonMirror
 {
  private Guid instance;private SeasonFrame frame;private bool known;public long Applied{get;private set;}public long Stale{get;private set;}
  public bool Active{get{return known&&frame.Enabled;}}public bool Known{get{return known;}}
  /// <summary>False for a message that is older than what is known. Another server instance always starts anew.</summary>
  public bool Accept(SeasonFrame f)
  {
   if(known&&f.Instance==instance&&(f.Revision<frame.Revision||f.Revision==frame.Revision&&f.WorldTime<frame.WorldTime&&frame.WorldTime-f.WorldTime<SeasonController.LargestStep&&f.Enabled==frame.Enabled)){Stale++;return false;}instance=f.Instance;frame=f;known=true;Applied++;return true;
  }
  /// <summary>Between two messages the world time of the game, which the server synchronises, moves the season on.</summary>
  public SeasonRecord At(ulong worldTime){ulong step=worldTime>frame.WorldTime&&worldTime-frame.WorldTime<=SeasonController.LargestStep?worldTime-frame.WorldTime:0;return Active?new SeasonRecord(true,frame.CycleDays,(frame.Position+(long)step)%((long)frame.CycleDays*SeasonRecord.DayTicks),worldTime,frame.Revision):null;}
  /// <summary>Connection or world ended. Nothing of it may reach the next world.</summary>
  public void Clear(){known=false;frame=default(SeasonFrame);instance=Guid.Empty;}
 }
}
