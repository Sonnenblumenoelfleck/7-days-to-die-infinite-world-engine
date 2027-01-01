using System;using System.Collections.Generic;using System.IO;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>What farming needs from the running game. Main thread only.</summary>
 public interface IFarmWorld:IClimateBlocks
 {
  /// <summary>False if the place is in no known biome.</summary>
  bool Biome(int x,int z,out SeasonBiome biome);/// <summary>Running: has power or burns; a door is open. Present is false if the device is gone for certain.</summary>
  bool Running(RoomDevice device,out bool present);
 }
 public interface IFarmStore{FarmRules LoadRules(out bool recovered);void SaveRules(FarmRules rules);PlantLedger LoadPlants(out bool recovered);void SavePlants(byte[] bytes);}
 /// <summary>Two files per saved game beside the season: rules as text, progress of the plants with a checksum. Each keeps its previous state.</summary>
 public sealed class FarmFiles:IFarmStore
 {
  private readonly string rules,plants;public FarmFiles(string folder){rules=Path.Combine(folder,"farming.txt");plants=Path.Combine(folder,"farming-plants.bin");}
  private static T Load<T>(string path,Func<byte[],T> parse,out bool recovered)where T:class
  {
   recovered=false;string previous=path+".previous";if(!File.Exists(path)&&!File.Exists(previous))return null;Exception problem=null;
   if(File.Exists(path))try{return parse(File.ReadAllBytes(path));}catch(InvalidDataException e){problem=e;string kept=path+".damaged";if(!File.Exists(kept))File.Copy(path,kept);}
   if(File.Exists(previous))try{var r=parse(File.ReadAllBytes(previous));recovered=true;return r;}catch(InvalidDataException e){problem=problem??e;}throw new InvalidDataException("Damaged and without a usable copy: "+Path.GetFileName(path),problem);
  }
  private static void Save(string path,byte[] bytes,Func<byte[],object> parse)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));if(File.Exists(path)){byte[] old=File.ReadAllBytes(path);bool good=true;try{parse(old);}catch(InvalidDataException){good=false;}if(good)AtomicFile.Write(path+".previous",old);}AtomicFile.Write(path,bytes);
  }
  private static FarmRules Rules(byte[] b){return FarmRules.Parse(System.Text.Encoding.UTF8.GetString(b));}
  public FarmRules LoadRules(out bool recovered){return Load(rules,Rules,out recovered);}public void SaveRules(FarmRules r){Save(rules,System.Text.Encoding.UTF8.GetBytes(r.Text),Rules);}
  public PlantLedger LoadPlants(out bool recovered){return Load(plants,PlantLedger.Read,out recovered);}public void SavePlants(byte[] bytes){Save(plants,bytes,PlantLedger.Read);}
 }
 /// <summary>Everything the player or the dashboard may ask about one place.</summary>
 public struct FarmAnswer{public PlantKind Kind;public Growth Growth;public double Grown,Damage,Outside;public RoomState? Room;public int RoomId,Cells,Openings;public double Inside;public PlantSpot? Opening;public RoomPower Power;}
 /// <summary>Question for one block, or the answer to it. Fixed size.</summary>
 public struct FarmFrame
 {
  public const int Bytes=1+12+51;public bool Question;public int X,Y,Z;public bool Active;public FarmAnswer Answer;
  public void Write(BinaryWriter w)
  {
   w.Write((byte)(Question?1:2));w.Write(X);w.Write(Y);w.Write(Z);if(Question)return;var a=Answer;w.Write(Active);w.Write((byte)a.Kind);w.Write((byte)a.Growth.Cause);w.Write((float)a.Growth.Factor);w.Write((float)a.Growth.Temperature);w.Write((float)a.Grown);w.Write((float)a.Damage);w.Write((float)a.Outside);w.Write((float)a.Inside);
   w.Write((byte)(a.Room.HasValue?(int)a.Room.Value+1:0));w.Write(a.Cells);w.Write((ushort)Math.Min(65535,a.Openings));var o=a.Opening??new PlantSpot(X,Y,Z);w.Write(o.X);w.Write((byte)Math.Max(0,Math.Min(255,o.Y)));w.Write(o.Z);foreach(int n in new[]{a.Power.Heaters,a.Power.HeatersOn,a.Power.Coolers,a.Power.CoolersOn,a.Power.Fans,a.Power.FansOn})w.Write((byte)Math.Min(255,n));w.Write((ushort)Math.Max(0,Math.Min(65535,a.Power.Fire)));
  }
  private static double Real(BinaryReader r){float f=r.ReadSingle();if(float.IsNaN(f)||f<-1000||f>1000)throw new InvalidDataException("Farm message");return f;}
  public static FarmFrame Read(BinaryReader r)
  {
   byte kind=r.ReadByte();if(kind!=1&&kind!=2)throw new InvalidDataException("Farm message");var f=new FarmFrame{Question=kind==1,X=r.ReadInt32(),Y=r.ReadInt32(),Z=r.ReadInt32()};if(f.Question)return f;byte active=r.ReadByte(),plant=r.ReadByte(),cause=r.ReadByte();if(active>1||plant>(byte)PlantKind.Cold||cause>(byte)GrowthCause.Dark)throw new InvalidDataException("Farm message");f.Active=active==1;
   var a=new FarmAnswer{Kind=(PlantKind)plant};double factor=Real(r),temperature=Real(r);a.Growth=new Growth(factor,temperature,(GrowthCause)cause);a.Grown=Real(r);a.Damage=Real(r);a.Outside=Real(r);a.Inside=Real(r);byte room=r.ReadByte();if(room>(byte)RoomState.Unloaded+1)throw new InvalidDataException("Farm message");if(room>0)a.Room=(RoomState)(room-1);a.Cells=r.ReadInt32();a.Openings=r.ReadUInt16();int x=r.ReadInt32(),y=r.ReadByte(),z=r.ReadInt32();if(a.Openings>0)a.Opening=new PlantSpot(x,y,z);
   a.Power=new RoomPower{Heaters=r.ReadByte(),HeatersOn=r.ReadByte(),Coolers=r.ReadByte(),CoolersOn=r.ReadByte(),Fans=r.ReadByte(),FansOn=r.ReadByte(),Fire=r.ReadUInt16()};f.Answer=a;return f;
  }
 }
 /// <summary>
 /// Seasonal farming on the server. A plant keeps the schedule of the game; only the moment of its next stage depends on the climate. Plants are
 /// never removed or changed here. Without active seasons or rules the game grows its plants alone, and progress made so far is handed back to it.
 /// </summary>
 public sealed class FarmController
 {
  /// <summary>Ticks between two looks at one plant: two minutes, spread so that a field does not ask at once.</summary>
  public const ulong Look=2400,Soon=40;public const int MaximumRooms=256,CellsPerStep=500;private const ulong RoomEvery=40,KeepRoom=72000,KeepFailure=4000;
  private readonly IFarmStore store;private readonly Action<string,Exception> report;private readonly Func<SeasonRecord> season;private IFarmWorld world;private PlantLedger ledger=new PlantLedger();private readonly List<Greenhouse> rooms=new List<Greenhouse>();private readonly Queue<PlantSpot> wanted=new Queue<PlantSpot>();private readonly HashSet<PlantSpot> queued=new HashSet<PlantSpot>();private RoomSurvey survey;private Greenhouse renewing;private bool surveyStale;private int nextId=1,turn;private ulong nextRooms;private bool dirty;
  private readonly Dictionary<PlantSpot,KeyValuePair<ulong,ulong>> reached=new Dictionary<PlantSpot,KeyValuePair<ulong,ulong>>();private readonly Dictionary<MeanKey,Growth> cache=new Dictionary<MeanKey,Growth>();private long cacheRevision=-1;
  public FarmRules Rules{get;private set;}public string Problem{get;private set;}public bool Faulted{get;private set;}public int Plants{get{return ledger.Count;}}public IList<Greenhouse> Rooms{get{return rooms;}}public IEnumerable<Plant> Ledger{get{return ledger.Plants;}}public long Surveys{get;private set;}public long SurveyedCells{get;private set;}public long Looks{get;private set;}public long Stages{get;private set;}
  public FarmController(IFarmStore store,Func<SeasonRecord> season,Action<string,Exception> report){this.store=store??throw new ArgumentNullException("store");this.season=season??throw new ArgumentNullException("season");this.report=report??((s,e)=>{});Rules=new FarmRules();}
  /// <summary>The rules apply now. Season null means seasons are off.</summary>
  public bool Active{get{return !Faulted&&Rules.Enabled&&world!=null&&season()!=null;}}
  public void Start()
  {
   bool recovered;try{var r=store.LoadRules(out recovered);if(recovered){Problem="Die Anbauregeln waren beschädigt. Der vorherige Stand wurde geladen.";report("farm-rules-recovered",null);}if(r!=null)Rules=r;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Faulted=true;Problem="Anbauregeln nicht lesbar: "+e.Message;report("farm-rules-unreadable",e);}
   // Progress is a convenience. Without it the present stage of every plant counts as grown; that is reported, the rules stay in force.
   try{var p=store.LoadPlants(out recovered);if(recovered){Problem="Der Wachstumsfortschritt war beschädigt. Der vorherige Stand wurde geladen.";report("farm-plants-recovered",null);}if(p!=null)ledger=p;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Wachstumsfortschritt nicht lesbar; die laufende Stufe der Pflanzen gilt als gewachsen.";report("farm-plants-unreadable",e);}
  }
  public void Attach(IFarmWorld farmWorld){world=farmWorld;rooms.Clear();wanted.Clear();queued.Clear();survey=null;renewing=null;}
  public void Configure(FarmRules next,long expectedRevision)
  {
   if(expectedRevision!=Rules.Revision)throw new InvalidOperationException("Die Anbauregeln wurden inzwischen geändert. Anzeige aktualisieren und erneut versuchen.");next=new FarmRules(next.Enabled,next.ForestOnly,next.WinterRest,next.FrostDamage,next.Speed,checked(Rules.Revision+1));store.SaveRules(next);Rules=next;Faulted=false;Problem=null;cache.Clear();
  }
  /// <summary>Something outside of this class failed. The game grows its plants alone from now on.</summary>
  public void Fault(string where,Exception e){if(Faulted)return;Faulted=true;Problem="Abgeschaltet nach Fehler: "+e.GetType().Name;report(where,e);}
  private static ulong Spread(int x,int y,int z){return (ulong)((uint)new PlantSpot(x,y,z).GetHashCode()%600);}
  /// <summary>The game wants to schedule the next stage of a plant. Returns the delay in ticks, or null if the game decides.</summary>
  public ulong? Schedule(int x,int y,int z,int block,PlantKind kind,ulong target,ulong tick,ulong worldTime)
  {
   if(kind==PlantKind.Free||!Active)return null;var p=ledger.Find(x,y,z);
   if(p==null||p.Block!=block){var spot=new PlantSpot(x,y,z);KeyValuePair<ulong,ulong> since;double damage=p==null?0:p.Damage;p=new Plant{X=x,Y=y,Z=z,Block=block,Tick=tick,World=worldTime,Damage=damage};if(reached.TryGetValue(spot,out since)){reached.Remove(spot);p.Tick=Math.Min(tick,since.Key);p.World=Math.Min(worldTime,since.Value);}if(ledger.Put(p)==null)return null;dirty=true;}
   return p.Tick<tick?1:Math.Min(Math.Max(1,target),Look+Spread(x,y,z));
  }
  /// <summary>
  /// The scheduled moment of a plant has come. True: the game may grow it now. False: look again after delay ticks. late: ticks by which the
  /// moment was missed because the chunk was not loaded.
  /// </summary>
  public bool Due(int x,int y,int z,int block,PlantKind kind,ulong target,ulong late,ulong tick,ulong worldTime,out ulong delay)
  {
   delay=0;if(kind==PlantKind.Free)return true;var p=ledger.Find(x,y,z);bool known=p!=null&&p.Block==block;
   if(!Active)
   {
    // Handed back: the rest of the stage at the speed of the game.
    if(!known)return true;ulong passed=tick>p.Tick?tick-p.Tick:0;double rest=target-p.Grown-passed;ledger.Remove(x,y,z);dirty=true;if(rest<1)return true;delay=(ulong)Math.Ceiling(rest);return false;
   }
   Looks++;if(!known)
   {
    // Planted before the rules were switched on: its stage has passed in the time of the game. What is late belongs to the next stage.
    p=new Plant{X=x,Y=y,Z=z,Block=block,Grown=target,Tick=tick-Math.Min(tick,late),World=worldTime};if(ledger.Put(p)==null)return true;
   }
   dirty=true;var climate=Climate(p,kind);if(!climate.Ready){p.Last=new Growth(0,0,GrowthCause.Waiting);delay=Soon+Spread(x,y,z)%20;return false;}
   ulong doneTick;var done=PlantGrowth.Advance(p,target,Rules,climate,tick,worldTime,out doneTick);if(done.HasValue){Stages++;reached[new PlantSpot(x,y,z)]=new KeyValuePair<ulong,ulong>(doneTick,done.Value);return true;}
   double left=target-p.Grown;delay=(p.Last.Factor<=0&&(p.Last.Cause==GrowthCause.Biome||p.Last.Cause==GrowthCause.Winter)?Look*4:Look)+Spread(x,y,z);if(p.Last.Factor>0&&left>0)delay=Math.Max(1,Math.Min(delay,(ulong)Math.Ceiling(left/p.Last.Factor)));return false;
  }
  /// <summary>After the game had its chance to grow the plant. block: what stands there now.</summary>
  public void Done(int x,int y,int z,int block,int before)
  {
   reached.Remove(new PlantSpot(x,y,z));var p=ledger.Find(x,y,z);if(p==null)return;if(p.Block==before&&block!=before)ledger.Remove(x,y,z);else if(block==before)p.Last=new Growth(0,p.Last.Temperature,GrowthCause.Dark);dirty=true;
  }
  /// <summary>A block changed. Only a change that air, devices or a tracked plant can notice costs anything.</summary>
  public void Changed(int x,int y,int z,int blockNow,bool hull)
  {
   var p=ledger.Find(x,y,z);if(p!=null&&p.Block!=blockNow&&!reached.ContainsKey(new PlantSpot(x,y,z))){ledger.Remove(x,y,z);dirty=true;}if(!hull)return;
   foreach(var g in rooms)if(!g.Dirty&&g.Room.Near(x,y,z))g.Dirty=true;if(survey!=null&&survey.Room.Near(x,y,z))surveyStale=true;
  }
  private Greenhouse RoomAt(int x,int y,int z){foreach(var g in rooms)if(g.Room.Contains(x,y,z))return g;return null;}
  private void Want(PlantSpot s){if(queued.Count<4096&&queued.Add(s))wanted.Enqueue(s);}
  private sealed class Place:IPlantClimate
  {
   public FarmController Farm;public SeasonRecord Season;public PlantKind Kind;public SeasonBiome Biome;public double Altitude;public bool Covered;public Greenhouse House;public int X,Y,Z;public bool Ready{get;set;}
   public Growth At(ulong w)
   {
    var s=FarmClimate.At(Season,w);if(House!=null&&House.Room.Usable){var g=FarmClimate.Inside(Farm.Rules,Kind,House.At(s,w,X,Y,Z));g.Cause=House.Explain(g);return g;}var key=new MeanKey{Kind=Kind,Biome=Biome,Altitude=(int)Math.Floor(Altitude/16),Hour=w/250,Covered=Covered};Growth r;if(Farm.cache.TryGetValue(key,out r))return r;
    r=FarmClimate.Open(s,Farm.Rules,Kind,Biome,FarmClimate.Outside(s,Biome,key.Altitude*16+8,w),Covered);if(Farm.cache.Count>8192)Farm.cache.Clear();Farm.cache[key]=r;
    return r;
   }
  }
  private struct MeanKey:IEquatable<MeanKey>{public PlantKind Kind;public SeasonBiome Biome;public int Altitude;public ulong Hour;public bool Covered;public bool Equals(MeanKey o){return Kind==o.Kind&&Biome==o.Biome&&Altitude==o.Altitude&&Hour==o.Hour&&Covered==o.Covered;}public override bool Equals(object o){return o is MeanKey&&Equals((MeanKey)o);}public override int GetHashCode(){return (int)(Hour*31+(ulong)Biome*7+(ulong)Kind)*397^Altitude^(Covered?1<<20:0);}}
  private Place Climate(Plant p,PlantKind kind)
  {
   var s=season();if(cacheRevision!=s.Revision){cacheRevision=s.Revision;cache.Clear();}var c=new Place{Farm=this,Season=s,Kind=kind,X=p.X,Y=p.Y,Z=p.Z,Altitude=p.Y,Ready=true};
   if(!world.Biome(p.X,p.Z,out c.Biome)){c.Ready=false;return c;}var g=RoomAt(p.X,p.Y,p.Z);if(g!=null&&!g.Dirty&&g.Room.State!=RoomState.Unloaded){g.LastUsed=s.WorldTime;c.House=g;c.Covered=true;return c;}
   if(g==null){c.Covered=world.Top(p.X,p.Z)>p.Y+1;if(!c.Covered)return c;if(rooms.Count>=MaximumRooms){c.House=null;return c;}Want(new PlantSpot(p.X,p.Y,p.Z));}c.Ready=false;return c;
  }
  /// <summary>Bounded work for rooms, called every tick of the server: one step of a survey, and now and then the heat of all rooms.</summary>
  public void Update(ulong tick,ulong worldTime)
  {
   if(!Active){if(rooms.Count>0||wanted.Count>0){rooms.Clear();wanted.Clear();queued.Clear();survey=null;renewing=null;}return;}var s=season();
   if(survey==null)
   {
    renewing=null;for(int i=0;i<rooms.Count&&renewing==null;i++){var g=rooms[(turn+i)%rooms.Count];if(g.Dirty&&world.Loaded(g.Room.Seed.X,g.Room.Seed.Z)){renewing=g;turn=(turn+i+1)%rooms.Count;}}
    if(renewing!=null){var at=renewing.Room.Seed;survey=new RoomSurvey(at.X,at.Y,at.Z);}else while(wanted.Count>0&&survey==null){var w=wanted.Dequeue();queued.Remove(w);if(RoomAt(w.X,w.Y,w.Z)==null)survey=new RoomSurvey(w.X,w.Y,w.Z);}surveyStale=false;
   }
   if(survey!=null)
   {
    if(surveyStale){var at=survey.Room.Seed;survey=new RoomSurvey(at.X,at.Y,at.Z);surveyStale=false;}int before=survey.Room.Cells;bool end=survey.Step(world,CellsPerStep);SurveyedCells+=survey.Room.Cells-before;if(end){Surveys++;Finish(survey.Room,s);survey=null;renewing=null;}
   }
   if(tick<nextRooms&&nextRooms-tick<=RoomEvery)return;nextRooms=tick+RoomEvery;for(int i=rooms.Count-1;i>=0;i--){var g=rooms[i];ulong idle=s.WorldTime>g.LastUsed?s.WorldTime-g.LastUsed:0;if(idle>(g.Room.Usable?KeepRoom:KeepFailure)){rooms.RemoveAt(i);continue;}if(g.Room.Usable)Heat(g,s);}
  }
  private void Finish(Room r,SeasonRecord s)
  {
   if(r.State==RoomState.Unloaded){if(renewing==null)return;renewing.Dirty=false;return;}
   SeasonBiome biome;if(!world.Biome(r.Seed.X,r.Seed.Z,out biome))biome=SeasonBiome.Forest;if(renewing!=null&&rooms.Contains(renewing))renewing.Renew(r);
   else{// The air of two rooms can become one; the older room keeps its history.
    Greenhouse same=rooms.FirstOrDefault(g=>r.Contains(g.Room.Seed.X,g.Room.Seed.Y,g.Room.Seed.Z));if(same!=null)same.Renew(r);else{same=new Greenhouse(nextId++,r,biome){LastUsed=s.WorldTime};rooms.Add(same);}renewing=same;}
   rooms.RemoveAll(g=>g!=renewing&&r.Contains(g.Room.Seed.X,g.Room.Seed.Y,g.Room.Seed.Z));if(r.Usable)Heat(renewing,s);
  }
  private void Heat(Greenhouse g,SeasonRecord s)
  {
   var p=new RoomPower();foreach(var d in g.Room.Devices){bool present,on=world.Running(d,out present);if(!present)continue;if(d.Kind==CellDevice.Door){if(on!=d.Open)g.Dirty=true;continue;}switch(d.Kind){case CellDevice.Heater:p.Heaters++;if(on)p.HeatersOn++;break;case CellDevice.Cooler:p.Coolers++;if(on)p.CoolersOn++;break;case CellDevice.Fan:p.Fans++;if(on)p.FansOn++;break;case CellDevice.Campfire:if(on)p.Fire+=RoomClimate.Campfire;break;case CellDevice.Forge:if(on)p.Fire+=RoomClimate.Forge;break;}}
   g.Update(s,s.WorldTime,p);
  }
  /// <summary>Answer for a place somebody looks at. Starts a look at the room if it is not known yet.</summary>
  public FarmAnswer Ask(int x,int y,int z,int block,PlantKind kind,double target,ulong worldTime)
  {
   var s=season();var a=new FarmAnswer{Kind=kind};SeasonBiome b;if(!Active||!world.Biome(x,z,out b))return a;a.Outside=FarmClimate.Outside(s,b,y,worldTime);var g=RoomAt(x,y,z);if(g==null&&world.Top(x,z)>y+1&&rooms.Count<MaximumRooms)Want(new PlantSpot(x,y,z));
   if(g!=null){g.LastUsed=s.WorldTime;a.Room=g.Room.State;a.RoomId=g.Id;a.Cells=g.Room.Cells;a.Openings=g.Room.Openings;a.Opening=g.Room.Opening;a.Power=g.Power;a.Inside=g.Room.Usable?g.At(s,worldTime,x,y,z):a.Outside;}
   var p=ledger.Find(x,y,z);if(p!=null&&p.Block==block){a.Damage=p.Damage;a.Grown=target<=0?0:Math.Min(1,p.Grown/target);}if(kind==PlantKind.Free)return a;var c=Climate(p??new Plant{X=x,Y=y,Z=z,Block=block,World=worldTime},kind);a.Growth=c.Ready?PlantGrowth.Damaged(c.At(worldTime),a.Damage):new Growth(0,a.Outside,GrowthCause.Waiting);
   if(p!=null&&p.Last.Cause==GrowthCause.Dark&&p.Block==block&&p.Grown>=target&&a.Growth.Factor>0)a.Growth.Cause=GrowthCause.Dark;if(a.Growth.Cause==GrowthCause.Biome&&g!=null)a.Growth.Cause=g.Room.State==RoomState.TooLarge?GrowthCause.NoRoom:GrowthCause.Leaking;return a;
  }
  /// <summary>Progress as bytes for the disk, or null if nothing changed. Writing may happen on another thread.</summary>
  public byte[] TakeChanges(){if(!dirty)return null;dirty=false;return ledger.Snapshot();}
  public void Write(byte[] bytes){store.SavePlants(bytes);}/// <summary>The bytes could not be written; keep them for the next time.</summary>
  public void NotWritten(){dirty=true;}
 }
}
