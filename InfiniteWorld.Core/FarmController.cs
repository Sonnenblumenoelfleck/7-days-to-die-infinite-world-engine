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
 public sealed class FarmFiles:IFarmStore,IWaterStore
 {
  private readonly string rules,plants,water;public FarmFiles(string folder){rules=Path.Combine(folder,"farming.txt");plants=Path.Combine(folder,"farming-plants.bin");water=Path.Combine(folder,"farming-water.bin");}
  public WaterState LoadWater(out bool recovered){return Load(water,WaterState.Read,out recovered);}public void SaveWater(byte[] bytes){Save(water,bytes,WaterState.Read);}
  internal static T Load<T>(string path,Func<byte[],T> parse,out bool recovered)where T:class
  {
   recovered=false;string previous=path+".previous";if(!File.Exists(path)&&!File.Exists(previous))return null;Exception problem=null;
   if(File.Exists(path))try{return parse(File.ReadAllBytes(path));}catch(InvalidDataException e){problem=e;string kept=path+".damaged";if(!File.Exists(kept))File.Copy(path,kept);}
   if(File.Exists(previous))try{var r=parse(File.ReadAllBytes(previous));recovered=true;return r;}catch(InvalidDataException e){problem=problem??e;}throw new InvalidDataException("Damaged and without a usable copy: "+Path.GetFileName(path),problem);
  }
  internal static void Save(string path,byte[] bytes,Func<byte[],object> parse)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));if(File.Exists(path)){byte[] old=File.ReadAllBytes(path);bool good=true;try{parse(old);}catch(InvalidDataException){good=false;}if(good)AtomicFile.Write(path+".previous",old);}AtomicFile.Write(path,bytes);
  }
  private static FarmRules Rules(byte[] b){return FarmRules.Parse(System.Text.Encoding.UTF8.GetString(b));}
  public FarmRules LoadRules(out bool recovered){return Load(rules,Rules,out recovered);}public void SaveRules(FarmRules r){Save(rules,System.Text.Encoding.UTF8.GetBytes(r.Text),Rules);}
  public PlantLedger LoadPlants(out bool recovered){return Load(plants,PlantLedger.Read,out recovered);}public void SavePlants(byte[] bytes){Save(plants,bytes,PlantLedger.Read);}
 }
 /// <summary>Everything the player or the dashboard may ask about one place.</summary>
 public struct FarmAnswer{/// <summary>Progress from seed to ripe plant, 0 to 1. Below 0: no planted plant.</summary>
  public double Total;/// <summary>Server only: the progress of this plant is counted here, not by the game.</summary>
  public bool Tracked;public PlantKind Kind;public Growth Growth;public double Grown,Damage,Outside;public RoomState? Room;public int RoomId,Cells,Openings;public double Inside;public PlantSpot? Opening;public RoomPower Power;/// <summary>The thermostat of the room has switched the heat on.</summary>
  public bool Calling;/// <summary>Lamp that lights the plant now.</summary>
  public PlantSpot? Lamp;/// <summary>The device looked at, and whether it runs or the valve is open.</summary>
  public CellDevice Device;public bool DeviceOn;public double Target;public NetAnswer? Network;/// <summary>Where the water of the plant comes from; None while the rule is off.</summary>
  public WaterSource From;/// <summary>Water in its ground, 0 to 1; below 0 if only rain counts.</summary>
  public double Moisture;/// <summary>Days since the last rain that counted, in the open.</summary>
  public double RainDays;public bool Raining,Roofed;public double Thirst;public WaterAnswer? Water;/// <summary>Extreme weather at this place, 0 if there is none.</summary>
  public byte Event;}
 /// <summary>Question for one block, or the answer to it. Fixed size.</summary>
 public struct FarmFrame
 {
  public const int Bytes=1+12+51+26+13+8+48+4+21+46;public bool Question;public int X,Y,Z;public bool Active;public FarmAnswer Answer;
  public void Write(BinaryWriter w)
  {
   w.Write((byte)(Question?1:2));w.Write(X);w.Write(Y);w.Write(Z);if(Question)return;var a=Answer;w.Write(Active);w.Write((byte)a.Kind);w.Write((byte)a.Growth.Cause);w.Write((float)a.Growth.Factor);w.Write((float)a.Growth.Temperature);w.Write((float)a.Grown);w.Write((float)a.Damage);w.Write((float)a.Outside);w.Write((float)a.Inside);
   w.Write((byte)(a.Room.HasValue?(int)a.Room.Value+1:0));w.Write(a.Cells);w.Write((ushort)Math.Min(65535,a.Openings));var o=a.Opening??new PlantSpot(X,Y,Z);w.Write(o.X);w.Write((byte)Math.Max(0,Math.Min(255,o.Y)));w.Write(o.Z);foreach(int n in new[]{a.Power.Heaters,a.Power.HeatersOn,a.Power.Coolers,a.Power.CoolersOn,a.Power.Fans,a.Power.FansOn})w.Write((byte)Math.Min(255,n));w.Write((ushort)Math.Max(0,Math.Min(65535,a.Power.Fire)));
   w.Write((float)a.Growth.Warm);w.Write((float)a.Growth.Light);w.Write((float)a.Growth.Water);w.Write((byte)a.Growth.Source);w.Write(a.Growth.Scorched);foreach(double v in new[]{a.Power.NetHeat,a.Power.NetCool,a.Power.NetAir})w.Write((ushort)Math.Max(0,Math.Min(65535,v)));w.Write((float)a.Power.Target);w.Write((byte)Math.Min(255,a.Power.Radiators));w.Write((byte)Math.Min(255,a.Power.Outlets));
   Spot(w,a.Lamp);w.Write(a.Calling);w.Write(a.DeviceOn);w.Write((float)a.Target);w.Write((byte)a.Device);w.Write(a.Power.Managed);var net=a.Network??new NetAnswer();w.Write(a.Network.HasValue);w.Write(net.Air);w.Write((byte)net.Fault);foreach(int c in new[]{net.Parts,net.Sources,net.SourcesOn,net.Pumps,net.PumpsOn,net.Ends,net.Shut,net.Watts})w.Write((ushort)Math.Max(0,Math.Min(65535,c)));foreach(double v in new[]{net.Available,net.Delivered,net.Loss,net.Fuel})w.Write((float)v);Spot(w,net.Problem);w.Write((float)a.Total);
   w.Write((byte)a.From);w.Write((float)a.Moisture);w.Write((float)Math.Min(999,a.RainDays));w.Write(a.Raining);w.Write(a.Roofed);w.Write((float)a.Thirst);w.Write((float)a.Growth.Thirst);w.Write(a.Growth.Watered);w.Write(a.Event);
   var t=a.Water??new WaterAnswer();w.Write(a.Water.HasValue);w.Write((byte)t.Fault);foreach(int c in new[]{t.Parts,t.Sprinklers,t.Plants,t.PumpsOn,t.Sources,t.Tanks,t.Pumps})w.Write((ushort)Math.Max(0,Math.Min(65535,c)));w.Write((byte)Math.Min(255,t.Shut));foreach(double v in new[]{t.Litres,t.Capacity,t.Use,t.Inflow})w.Write((float)v);Spot(w,t.Problem);
  }
  private static void Spot(BinaryWriter w,PlantSpot? p){var o=p??new PlantSpot();w.Write(p.HasValue);w.Write(o.X);w.Write(o.Y);w.Write(o.Z);}private static bool Bit(BinaryReader r){byte b=r.ReadByte();if(b>1)throw new InvalidDataException("Farm message");return b==1;}private static PlantSpot? Spot(BinaryReader r){bool there=Bit(r);int x=r.ReadInt32(),y=r.ReadInt32(),z=r.ReadInt32();return there?new PlantSpot(x,y,z):(PlantSpot?)null;}
  private static double Watts(BinaryReader r){float f=r.ReadSingle();if(!(f>=-1&&f<=1e8f))throw new InvalidDataException("Farm message");return f;}
  private static double Real(BinaryReader r){float f=r.ReadSingle();if(float.IsNaN(f)||f<-1000||f>1000)throw new InvalidDataException("Farm message");return f;}
  public static FarmFrame Read(BinaryReader r)
  {
   byte kind=r.ReadByte();if(kind!=1&&kind!=2)throw new InvalidDataException("Farm message");var f=new FarmFrame{Question=kind==1,X=r.ReadInt32(),Y=r.ReadInt32(),Z=r.ReadInt32()};if(f.Question)return f;byte active=r.ReadByte(),plant=r.ReadByte(),cause=r.ReadByte();if(active>1||plant>(byte)PlantKind.Cold||cause>(byte)GrowthCause.DryStress)throw new InvalidDataException("Farm message");f.Active=active==1;
   var a=new FarmAnswer{Kind=(PlantKind)plant};double factor=Real(r),temperature=Real(r);a.Growth=new Growth(factor,temperature,(GrowthCause)cause);a.Grown=Real(r);a.Damage=Real(r);a.Outside=Real(r);a.Inside=Real(r);byte room=r.ReadByte();if(room>(byte)RoomState.Unloaded+1)throw new InvalidDataException("Farm message");if(room>0)a.Room=(RoomState)(room-1);a.Cells=r.ReadInt32();a.Openings=r.ReadUInt16();int x=r.ReadInt32(),y=r.ReadByte(),z=r.ReadInt32();if(a.Openings>0)a.Opening=new PlantSpot(x,y,z);
   a.Power=new RoomPower{Heaters=r.ReadByte(),HeatersOn=r.ReadByte(),Coolers=r.ReadByte(),CoolersOn=r.ReadByte(),Fans=r.ReadByte(),FansOn=r.ReadByte(),Fire=r.ReadUInt16()};
   a.Growth.Warm=Real(r);a.Growth.Light=Real(r);a.Growth.Water=Real(r);byte source=r.ReadByte();if(source>(byte)LightSource.NotNeeded)throw new InvalidDataException("Farm message");a.Growth.Source=(LightSource)source;a.Growth.Scorched=Bit(r);a.Power.NetHeat=r.ReadUInt16();a.Power.NetCool=r.ReadUInt16();a.Power.NetAir=r.ReadUInt16();a.Power.Target=Real(r);a.Power.Radiators=r.ReadByte();a.Power.Outlets=r.ReadByte();
   a.Lamp=Spot(r);a.Calling=Bit(r);a.DeviceOn=Bit(r);a.Target=Real(r);byte device=r.ReadByte();if(device>(byte)CellDevice.WaterIntake)throw new InvalidDataException("Farm message");a.Device=(CellDevice)device;a.Power.Managed=Bit(r);bool network=Bit(r);var n=new NetAnswer{Air=Bit(r)};byte fault=r.ReadByte();if(fault>(byte)NetFault.Partial)throw new InvalidDataException("Farm message");n.Fault=(NetFault)fault;n.Parts=r.ReadUInt16();n.Sources=r.ReadUInt16();n.SourcesOn=r.ReadUInt16();n.Pumps=r.ReadUInt16();n.PumpsOn=r.ReadUInt16();n.Ends=r.ReadUInt16();n.Shut=r.ReadUInt16();n.Watts=r.ReadUInt16();n.Available=Watts(r);n.Delivered=Watts(r);n.Loss=Watts(r);n.Fuel=Watts(r);n.Problem=Spot(r);if(network)a.Network=n;a.Total=Real(r);
   byte from=r.ReadByte();if(from>(byte)WaterSource.Sprinkler)throw new InvalidDataException("Farm message");a.From=(WaterSource)from;a.Moisture=Real(r);a.RainDays=Real(r);a.Raining=Bit(r);a.Roofed=Bit(r);a.Thirst=Real(r);a.Growth.Thirst=Real(r);a.Growth.Watered=Bit(r);a.Event=r.ReadByte();if(a.Event>32)throw new InvalidDataException("Farm message");
   bool water=Bit(r);fault=r.ReadByte();if(fault>(byte)NetFault.Empty)throw new InvalidDataException("Farm message");var t=new WaterAnswer{Fault=(NetFault)fault,Parts=r.ReadUInt16(),Sprinklers=r.ReadUInt16(),Plants=r.ReadUInt16(),PumpsOn=r.ReadUInt16(),Sources=r.ReadUInt16(),Tanks=r.ReadUInt16(),Pumps=r.ReadUInt16(),Shut=r.ReadByte(),Litres=Watts(r),Capacity=Watts(r),Use=Watts(r),Inflow=Watts(r),Problem=Spot(r)};if(water)a.Water=t;f.Answer=a;return f;
  }
 }
 /// <summary>
 /// Seasonal farming on the server. A plant keeps the schedule of the game; only the moment of its next stage depends on the climate. Plants are
 /// never removed or changed here. Without active seasons or rules the game grows its plants alone, and progress made so far is handed back to it.
 /// </summary>
 public sealed class FarmController
 {
  /// <summary>Ticks between two looks at one plant: two minutes, spread so that a field does not ask at once.</summary>
  public const ulong Look=2400,Soon=40;public const int CellsPerStep=ClimateController.CellsPerStep;
  /// <summary>Rooms, lamps and networks, shared with everything else that needs a climate.</summary>
  public readonly ClimateController Surroundings;/// <summary>Rain, moisture and water pipes.</summary>
  public readonly Irrigation Water;/// <summary>Needs of the plant with this block number. Null: those of its kind.</summary>
  public Func<int,PlantProfile> Profiles;private PlantProfile Profile(int block,PlantKind kind){var p=Profiles==null?null:Profiles(block);return p==null||p.Kind!=kind?(PlantProfile)kind:p;}
  /// <summary>What the block with this number endures. Null: the rule of its kind.</summary>
  public Func<int,FrostRule> Hardiness;private FrostRule Endures(int block,PlantKind kind){return Hardiness==null?Profile(block,kind).Frost:Hardiness(block)??Profile(block,kind).Frost;}
  private readonly IFarmStore store;private readonly Action<string,Exception> report;private readonly Func<SeasonRecord> season;private IFarmWorld world;private PlantLedger ledger=new PlantLedger();private bool dirty;
  private readonly Dictionary<PlantSpot,KeyValuePair<ulong,ulong>> reached=new Dictionary<PlantSpot,KeyValuePair<ulong,ulong>>();private readonly Dictionary<MeanKey,Growth> cache=new Dictionary<MeanKey,Growth>();private long cacheRevision=-1;private int cacheWeather;
  public FarmRules Rules{get;private set;}public string Problem{get;private set;}public bool Faulted{get;private set;}public int Plants{get{return ledger.Count;}}public IList<Greenhouse> Rooms{get{return Surroundings.Rooms;}}public IEnumerable<Plant> Ledger{get{return ledger.Plants;}}public long Surveys{get{return Surroundings.Surveys;}}public long SurveyedCells{get{return Surroundings.SurveyedCells;}}public long Looks{get;private set;}public long Stages{get;private set;}
  public FarmController(IFarmStore store,Func<SeasonRecord> season,Action<string,Exception> report,ClimateController surroundings=null){this.store=store??throw new ArgumentNullException("store");this.season=season??throw new ArgumentNullException("season");this.report=report??((s,e)=>{});Rules=new FarmRules();Surroundings=surroundings??new ClimateController(null,season,report);Surroundings.Farming=()=>Active;Water=new Irrigation(store as IWaterStore,report){Need=Thirsty,Warm=Warmth};}
  /// <summary>Rain and irrigation count.</summary>
  public bool WaterActive{get{return Active&&Rules.Water&&world is IWaterWorld;}}
  // Only plants under the rules get water. The kind is not stored with a plant, so it is asked from its block.
  private double? Thirsty(PlantSpot at){var p=ledger.Find(at.X,at.Y,at.Z);if(p==null)return null;var w=Profiles==null?null:Profiles(p.Block);return (w==null?1:w.Water)*Rules.Use/100;}
  private double Warmth(PlantSpot at,ulong w){var s=season();if(s==null)return 20;var g=Surroundings.RoomAt(at.X,at.Y,at.Z);if(g!=null&&g.Room.Usable)return g.At(s,w,at.X,at.Y,at.Z);SeasonBiome b;return world.Biome(at.X,at.Z,out b)?FarmClimate.Outside(FarmClimate.At(s,w),b,at.Y,w):20;}
  /// <summary>The rules apply now. Season null means seasons are off.</summary>
  public bool Active{get{return !Faulted&&Rules.Enabled&&world!=null&&season()!=null;}}
  public void Start()
  {
   bool recovered;try{var r=store.LoadRules(out recovered);if(recovered){Problem="Die Anbauregeln waren beschädigt. Der vorherige Stand wurde geladen.";report("farm-rules-recovered",null);}if(r!=null)Rules=r;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Faulted=true;Problem="Anbauregeln nicht lesbar: "+e.Message;report("farm-rules-unreadable",e);}
   Water.Start();
   // Progress is a convenience. Without it the present stage of every plant counts as grown; that is reported, the rules stay in force.
   try{var p=store.LoadPlants(out recovered);if(recovered){Problem="Der Wachstumsfortschritt war beschädigt. Der vorherige Stand wurde geladen.";report("farm-plants-recovered",null);}if(p!=null)ledger=p;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Wachstumsfortschritt nicht lesbar; die laufende Stufe der Pflanzen gilt als gewachsen.";report("farm-plants-unreadable",e);}
  }
  public void Attach(IFarmWorld farmWorld){world=farmWorld;Surroundings.Attach(farmWorld);Water.Attach(farmWorld);}
  public void Configure(FarmRules next,long expectedRevision)
  {
   if(expectedRevision!=Rules.Revision)throw new InvalidOperationException("Die Anbauregeln wurden inzwischen geändert. Anzeige aktualisieren und erneut versuchen.");next=new FarmRules(next.Enabled,next.ForestOnly,next.WinterRest,next.FrostDamage,next.Speed,checked(Rules.Revision+1),next.Water,next.Drought,next.Use,next.Rain);store.SaveRules(next);Rules=next;Faulted=false;Problem=null;cache.Clear();
  }
  /// <summary>Something outside of this class failed. The game grows its plants alone from now on.</summary>
  public void Fault(string where,Exception e){if(Faulted)return;Faulted=true;Problem="Abgeschaltet nach Fehler: "+e.GetType().Name;report(where,e);}
  private static ulong Spread(int x,int y,int z){return (ulong)((uint)new PlantSpot(x,y,z).GetHashCode()%600);}
  /// <summary>The game wants to schedule the next stage of a plant. Returns the delay in ticks, or null if the game decides.</summary>
  public ulong? Schedule(int x,int y,int z,int block,PlantKind kind,ulong target,ulong tick,ulong worldTime)
  {
   if(kind==PlantKind.Free||!Active)return null;var p=ledger.Find(x,y,z);
   if(p==null||p.Block!=block){var spot=new PlantSpot(x,y,z);KeyValuePair<ulong,ulong> since;double damage=p==null?0:p.Damage,thirst=p==null?0:p.Thirst;p=new Plant{X=x,Y=y,Z=z,Block=block,Tick=tick,World=worldTime,Damage=damage,Thirst=thirst};if(reached.TryGetValue(spot,out since)){reached.Remove(spot);p.Tick=Math.Min(tick,since.Key);p.World=Math.Min(worldTime,since.Value);}if(ledger.Put(p)==null)return null;dirty=true;}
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
   ulong doneTick;var done=PlantGrowth.Advance(p,target,Rules,climate,tick,worldTime,out doneTick,Endures(block,kind));if(done.HasValue){Stages++;reached[new PlantSpot(x,y,z)]=new KeyValuePair<ulong,ulong>(doneTick,done.Value);return true;}
   double left=target-p.Grown;delay=(p.Last.Factor<=0&&(p.Last.Cause==GrowthCause.Biome||p.Last.Cause==GrowthCause.Winter||p.Last.Cause==GrowthCause.Dead)?Look*4:Look)+Spread(x,y,z);if(p.Last.Factor>0&&left>0)delay=Math.Max(1,Math.Min(delay,(ulong)Math.Ceiling(left/p.Last.Factor)));return false;
  }
  /// <summary>After the game had its chance to grow the plant. block: what stands there now.</summary>
  public void Done(int x,int y,int z,int block,int before)
  {
   reached.Remove(new PlantSpot(x,y,z));var p=ledger.Find(x,y,z);if(p==null)return;if(p.Block==before&&block!=before)ledger.Remove(x,y,z);else if(block==before)p.Last=new Growth(0,p.Last.Temperature,GrowthCause.Dark);dirty=true;
  }
  /// <summary>A block changed. Only a change that air, devices or a tracked plant can notice costs anything.</summary>
  public void Changed(int x,int y,int z,int blockNow,bool hull)
  {
   var p=ledger.Find(x,y,z);if(p!=null&&p.Block!=blockNow&&!reached.ContainsKey(new PlantSpot(x,y,z))){ledger.Remove(x,y,z);Water.Gone(new PlantSpot(x,y,z));dirty=true;}Surroundings.Changed(x,y,z,hull);Water.Changed(x,y,z);
  }
  private sealed class Place:IPlantClimate
  {
   public FarmController Farm;public SeasonRecord Season;public PlantProfile Kind;public SeasonBiome Biome;public double Altitude;public bool Covered;public Greenhouse House;/// <summary>The rule for water is in force; Soil: null where only rain counts.</summary>
   public bool Watered,Roofed,Sprinkled;public Soil Soil;public int X,Y,Z;public bool Ready{get;set;}public ClimateController.Lit Light;public bool Formula;public PlantSpot? Lamp;
   public Growth At(ulong w)
   {
    var g=Temperate(w);if(Watered)Moisten(ref g,w);if(Formula)return Lighted(g,w);if(Watered){bool grows=g.Factor>0;g.Factor*=g.Water;if(grows)Short(ref g);}return g;
   }
   /// <summary>Water and drought stress at this moment.</summary>
   private void Moisten(ref Growth g,ulong w)
   {
    double ground=Soil==null?0:Soil.When(w),rain=Roofed?0:Farm.Water.Rain.Factor(Biome,w);g.Watered=true;g.Water=Math.Max(rain,Soil==null?0:Core.Soil.Factor(ground));if(Kind.Water<=0)g.Water=1;
    // Only dry ground below a roof kills, and not before three days without any water.
    bool dust=Roofed&&g.Water<.1;g.Mild=!dust;g.Thirst=g.Water>=.75?-1/48.0:g.Water>=.5?0:dust?1/72.0:1/240.0;
   }
   private void Short(ref Growth g){if(g.Water<.95&&(g.Cause==GrowthCause.None||g.Water<=0))g.Cause=Roofed?GrowthCause.NoWater:GrowthCause.Dry;}
   public ulong Turn(ulong w){ulong t=Formula&&Light!=null?Math.Min(GrowthFormula.NextTurn(w,Farm.Surroundings.Dawn,Farm.Surroundings.Dusk),Light.Switched(w)):ulong.MaxValue;return Watered&&!Roofed?Math.Min(t,Farm.Water.Rain.NextTurn(Biome,w)):t;}
   private Growth Temperate(ulong w)
   {
    w=w/PlantGrowth.Step*PlantGrowth.Step+PlantGrowth.Step/2;var s=FarmClimate.At(Season,w);if(House!=null&&House.Room.Usable){var g=FarmClimate.Inside(Farm.Rules,Kind,House.At(s,w,X,Y,Z),Formula);g.Cause=House.Explain(g);return g;}var key=new MeanKey{Kind=Kind,Biome=Biome,Altitude=(int)Math.Floor(Altitude/16),Hour=w/PlantGrowth.Step,Covered=Covered,Formula=Formula};Growth r;if(Farm.cache.TryGetValue(key,out r))return r;
    r=FarmClimate.Open(s,Farm.Rules,Kind,Biome,FarmClimate.Outside(s,Biome,key.Altitude*16+8,w),Covered,Formula);if(Farm.cache.Count>8192)Farm.cache.Clear();Farm.cache[key]=r;
    return r;
   }
   /// <summary>The whole formula: temperature times light times water.</summary>
   private Growth Lighted(Growth g,ulong w)
   {
    g.Warm=GrowthFormula.Temperature(Kind,g.Temperature);g.Scorched=g.Temperature>GrowthFormula.Scorching(Kind);if(!Watered)g.Water=1;if(!GrowthFormula.NeedsLight(Kind)){g.Light=1;g.Source=LightSource.NotNeeded;}else{PlantSpot? lamp;g.Light=Light.At(w,Farm.Surroundings.Dawn,Farm.Surroundings.Dusk,out g.Source,out lamp);Lamp=lamp;}
    bool grows=g.Factor>0;g.Factor*=g.Light*g.Water;if(grows&&g.Factor<=0)g.Cause=g.Light<=0&&Light!=null&&Light.Lamps.Length>0?GrowthCause.LampOff:g.Light<=0&&Light!=null&&GrowthFormula.Sky(Light.Sky)>0?GrowthCause.Night:GrowthCause.Dark;else if(grows&&g.Cause==GrowthCause.None&&g.Source==LightSource.Lamp&&g.Light<.95)g.Cause=GrowthCause.LampOnly;if(grows&&Watered&&g.Light>0)Short(ref g);return g;
   }
  }
  private struct MeanKey:IEquatable<MeanKey>{public PlantProfile Kind;public SeasonBiome Biome;public int Altitude;public ulong Hour;public bool Covered,Formula;public bool Equals(MeanKey o){return Formula==o.Formula&&ReferenceEquals(Kind,o.Kind)&&Biome==o.Biome&&Altitude==o.Altitude&&Hour==o.Hour&&Covered==o.Covered;}public override bool Equals(object o){return o is MeanKey&&Equals((MeanKey)o);}public override int GetHashCode(){return (int)(Hour*31+(ulong)Biome*7+(ulong)(uint)Kind.GetHashCode())*397^Altitude^(Covered?1<<20:0)^(Formula?1<<21:0);}}
  private Place Climate(Plant p,PlantKind sort)
  {
   var kind=Profile(p.Block,sort);   var s=season();int weather=s.Weather==null?0:s.Weather.Version;if(cacheRevision!=s.Revision||cacheWeather!=weather){cacheRevision=s.Revision;cacheWeather=weather;cache.Clear();}var c=new Place{Farm=this,Season=s,Kind=kind,X=p.X,Y=p.Y,Z=p.Z,Altitude=p.Y,Ready=true};
   if(Surroundings.LightActive){c.Formula=true;if(GrowthFormula.NeedsLight(kind)){c.Light=Surroundings.Light(p.X,p.Y,p.Z,s.WorldTime);if(c.Light==null){c.Formula=false;c.Ready=false;return c;}}}
   if(!world.Biome(p.X,p.Z,out c.Biome)){c.Ready=false;return c;}if(Water.Running&&WaterActive){c.Watered=true;if(!Water.Plant(new PlantSpot(p.X,p.Y,p.Z),kind.Water*Rules.Use/100,s.WorldTime,out c.Soil,out c.Roofed,out c.Sprinkled)){c.Ready=false;return c;}}var g=Surroundings.RoomAt(p.X,p.Y,p.Z);if(g!=null&&!g.Dirty&&g.Room.State!=RoomState.Unloaded){g.LastUsed=s.WorldTime;c.House=g;c.Covered=true;return c;}
   if(g==null){c.Covered=Surroundings.Covered(p.X,p.Y,p.Z);if(!c.Covered)return c;if(Rooms.Count>=ClimateController.MaximumRooms){c.House=null;return c;}Surroundings.Want(p.X,p.Y,p.Z);}c.Ready=false;return c;
  }
  /// <summary>Called every tick of the server.</summary>
  public void Update(ulong tick,ulong worldTime){Surroundings.Update(tick,worldTime);Water.Update(tick,worldTime,WaterActive,Rules);}
  /// <summary>A player turns a thermostat or a valve, also one for water.</summary>
  public bool Operate(int x,int y,int z,int step){return Water.Operate(x,y,z,step)||Surroundings.Operate(x,y,z,step);}
  /// <summary>Answer for a place somebody looks at. Starts a look at the room if it is not known yet.</summary>
  /// <summary>tick: with it the progress is calculated up to this moment, as the next look at the plant will do it. The plant itself is not changed.</summary>
  public FarmAnswer Ask(int x,int y,int z,int block,PlantKind kind,double target,ulong worldTime,ulong? tick=null)
  {
   var s=season();var a=new FarmAnswer{Kind=kind,Total=-1,Moisture=-1};SeasonBiome b;if(!Surroundings.Active||!world.Biome(x,z,out b))return a;a.Network=Surroundings.Network(x,y,z);a.Water=Water.Answer(new PlantSpot(x,y,z));a.Outside=FarmClimate.Outside(s,b,y,worldTime);if(s.Weather!=null)a.Event=(byte)s.Weather.Sky(b,worldTime).Main;var g=Surroundings.RoomAt(x,y,z);if(g==null&&Surroundings.Covered(x,y,z))Surroundings.Want(x,y,z);
   if(g!=null){g.LastUsed=s.WorldTime;a.Room=g.Room.State;a.RoomId=g.Id;a.Cells=g.Room.Cells;a.Openings=g.Room.Openings;a.Opening=g.Room.Opening;a.Power=g.Power;a.Calling=g.Calling;a.Inside=g.Room.Usable?g.At(s,worldTime,x,y,z):a.Outside;}
   var p=ledger.Find(x,y,z);bool mine=p!=null&&p.Block==block;if(mine){a.Tracked=true;a.Damage=p.Damage;a.Thirst=p.Thirst;a.Grown=target<=0?0:Math.Min(1,p.Grown/target);}if(kind==PlantKind.Free||!Active)return a;var c=Climate(p??new Plant{X=x,Y=y,Z=z,Block=block,World=worldTime},kind);
   if(mine&&tick.HasValue&&c.Ready&&target>0&&tick.Value>=p.Tick){ulong done;var now=p.Copy();if(PlantGrowth.Advance(now,target,Rules,c,tick.Value,worldTime,out done,Endures(block,kind)).HasValue)now.Grown=target;a.Grown=Math.Min(1,now.Grown/target);a.Damage=now.Damage;a.Thirst=now.Thirst;}
   a.Growth=c.Ready?PlantGrowth.Damaged(c.At(worldTime),a.Thirst>=1?1:a.Damage):new Growth(0,a.Outside,GrowthCause.Waiting);a.Lamp=c.Lamp;if(c.Watered&&c.Ready){a.Roofed=c.Roofed;a.Moisture=c.Soil==null?-1:c.Soil.When(worldTime);a.RainDays=Water.Rain.Days(c.Biome,worldTime);a.Raining=Water.Rain.Raining(c.Biome);a.From=c.Sprinkled&&(c.Roofed||Soil.Factor(a.Moisture)>=Water.Rain.Factor(c.Biome,worldTime))?WaterSource.Sprinkler:c.Roofed?WaterSource.Soil:WaterSource.Rain;if(c.Sprinkled){var net=Water.NetworkOf(new PlantSpot(x,y,z));if(net!=null)a.Water=Irrigation.Describe(net);}}
   if(p!=null&&p.Last.Cause==GrowthCause.Dark&&p.Block==block&&p.Grown>=target&&a.Growth.Factor>0)a.Growth.Cause=GrowthCause.Dark;if(mine&&(a.Thirst>=1||(p.Dead||a.Damage>=1)&&Rules.FrostDamage)){a.Growth.Cause=GrowthCause.Dead;a.Growth.Factor=0;}if(a.Growth.Cause==GrowthCause.Biome&&g!=null)a.Growth.Cause=g.Room.State==RoomState.TooLarge?GrowthCause.NoRoom:GrowthCause.Leaking;return a;
  }
  /// <summary>Progress within the stage while the rules are off but the plant has not been handed back to the game yet. Null: the game alone knows.</summary>
  public double? Left(int x,int y,int z,int block,double target,ulong tick){var p=ledger.Find(x,y,z);return p==null||p.Block!=block||target<=0?(double?)null:Math.Min(1,(p.Grown+(tick>p.Tick?tick-p.Tick:0))/target);}
  /// <summary>Progress as bytes for the disk, or null if nothing changed. Writing may happen on another thread.</summary>
  public byte[] TakeChanges(){if(!dirty)return null;dirty=false;return ledger.Snapshot();}
  public void Write(byte[] bytes){store.SavePlants(bytes);}/// <summary>The bytes could not be written; keep them for the next time.</summary>
  public void NotWritten(){dirty=true;}
 }
}
