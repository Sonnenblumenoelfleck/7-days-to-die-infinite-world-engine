using System;using System.Collections.Generic;using System.IO;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>What irrigation needs from the game beyond the climate. Main thread only.</summary>
 public interface IWaterWorld:IClimateWorld
 {
  /// <summary>Rain in a biome now, 0 to 1 as the weather of the game has it. 0 while it snows.</summary>
  double Precipitation(SeasonBiome biome);/// <summary>Natural water touches this block.</summary>
  bool Wet(int x,int y,int z);
 }
 public interface IWaterStore{WaterState LoadWater(out bool recovered);void SaveWater(byte[] bytes);}
 public enum WaterSource:byte{/// <summary>The rule for water is off.</summary>
  None,Rain,/// <summary>Water left in the ground below a roof.</summary>
  Soil,Sprinkler}
 public struct WaterAnswer{public NetFault Fault;public int Parts,Sprinklers,Plants,Pumps,PumpsOn,Sources,Tanks,Shut;/// <summary>Litres; the use is that of one day.</summary>
  public double Litres,Capacity,Use,Inflow;public PlantSpot? Problem;}
 /// <summary>Tank, collector or sprinkler: what it holds, and up to which moment it has been calculated.</summary>
 public struct WaterDevice{public double Litres;public ulong World;}
 /// <summary>Everything about water that a restart must not lose.</summary>
 public sealed class WaterState
 {
  private const int Magic=0x31575749;public const int MostSoils=200000,MostDevices=65536;public RainLog Rain=new RainLog();public bool Paused=true;public readonly Dictionary<PlantSpot,Soil> Soils=new Dictionary<PlantSpot,Soil>();public readonly Dictionary<PlantSpot,WaterDevice> Devices=new Dictionary<PlantSpot,WaterDevice>();public readonly HashSet<PlantSpot> Closed=new HashSet<PlantSpot>();
  public byte[] Snapshot()
  {
   using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
   {
    w.Write(Magic);w.Write(Paused);Rain.Write(w);w.Write(Soils.Count);foreach(var x in Soils.Values)x.Write(w);w.Write(Devices.Count);foreach(var d in Devices){Spot(w,d.Key);w.Write(d.Value.Litres);w.Write(d.Value.World);}w.Write(Closed.Count);foreach(var c in Closed)Spot(w,c);
    w.Flush();byte[] hash=AtomicFile.Hash(s.GetBuffer(),0,(int)s.Length);w.Write(hash);w.Flush();return s.ToArray();
   }
  }
  private static void Spot(BinaryWriter w,PlantSpot p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}private static PlantSpot Spot(BinaryReader r){return new PlantSpot(r.ReadInt32(),r.ReadInt32(),r.ReadInt32());}
  private static int Count(BinaryReader r,int most){int n=r.ReadInt32();if(n<0||n>most)throw new InvalidDataException("Water state has impossible values");return n;}
  public static WaterState Read(byte[] b)
  {
   if(b==null||b.Length<36||!AtomicFile.Same(AtomicFile.Hash(b,0,b.Length-32),b,b.Length-32))throw new InvalidDataException("Water state is damaged");
   try
   {
    using(var r=new BinaryReader(new MemoryStream(b,0,b.Length-32)))
    {
     if(r.ReadInt32()!=Magic)throw new InvalidDataException("Water state has an unknown form");var s=new WaterState{Paused=r.ReadBoolean(),Rain=RainLog.Read(r)};for(int i=Count(r,MostSoils);i>0;i--){var x=Soil.Read(r);s.Soils[x.At]=x;}
     for(int i=Count(r,MostDevices);i>0;i--){var at=Spot(r);var d=new WaterDevice{Litres=r.ReadDouble(),World=r.ReadUInt64()};if(!(d.Litres>=0&&d.Litres<=1e6))throw new InvalidDataException("Water state has impossible values");s.Devices[at]=d;}for(int i=Count(r,MostDevices);i>0;i--)s.Closed.Add(Spot(r));if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Water state has an unknown form");return s;
    }
   }
   catch(EndOfStreamException e){throw new InvalidDataException("Water state is damaged",e);}
  }
 }
 /// <summary>Water pipes that are really connected, with tanks, collectors, intakes, pumps and sprinklers. Never connected with heating.</summary>
 public sealed class WaterNetwork
 {
  public const int MaximumParts=2048;
  /// <summary>Litres that fit in, and litres per world hour.</summary>
  public const double SmallTank=200,LargeTank=2000,CollectorTank=60,Pump=120,Intake=60,Spray=50;/// <summary>Square metres that catch rain.</summary>
  public const double CollectorArea=9;
  public int Id;public bool Dirty;public PlantSpot Seed;public readonly HashSet<PlantSpot> Parts=new HashSet<PlantSpot>();public readonly HashSet<long> Chunks=new HashSet<long>();
  public readonly List<PlantSpot> Sprinklers=new List<PlantSpot>(),Pumps=new List<PlantSpot>(),Tanks=new List<PlantSpot>(),Collectors=new List<PlantSpot>(),Intakes=new List<PlantSpot>(),Valves=new List<PlantSpot>(),Shut=new List<PlantSpot>();
  public readonly Dictionary<PlantSpot,double> Holds=new Dictionary<PlantSpot,double>();public double Capacity;public PlantSpot? Open,Broken,Missing;public bool TooLarge;
  public NetFault Fault;public ulong Last,Next;public int PumpsOn,Plants;public double Litres,Use,Inflow;public IEnumerable<PlantSpot> Devices{get{return Sprinklers.Concat(Pumps).Concat(Tanks).Concat(Collectors).Concat(Intakes).Concat(Valves);}}
  public static bool Member(CellDevice d){return d>=CellDevice.WaterPipe&&d<=CellDevice.WaterIntake;}
  public static WaterNetwork Follow(IClimateWorld world,PlantSpot seed,Func<PlantSpot,bool> shut)
  {
   if(!world.Loaded(seed.X,seed.Z)||!Member(world.Part(seed.X,seed.Y,seed.Z).Kind))return null;var n=new WaterNetwork{Seed=seed};
   var w=PipeWalk.Follow(world,seed,MaximumParts,n.Parts,Member,k=>k==CellDevice.WaterPipe,(p,part)=>
   {
    n.Chunks.Add(((long)(p.X>>4)<<32)|(uint)(p.Z>>4));if(part.Child)return true;bool closed=false;
    switch(part.Kind)
    {
     case CellDevice.Sprinkler:n.Sprinklers.Add(p);break;case CellDevice.WaterPump:n.Pumps.Add(p);break;case CellDevice.WaterIntake:n.Intakes.Add(p);break;case CellDevice.WaterValve:closed=shut(p);(closed?n.Shut:n.Valves).Add(p);break;
     // A tank that is half destroyed holds only half.
     case CellDevice.WaterTank:n.Tanks.Add(p);n.Hold(p,part.Damaged?SmallTank/2:SmallTank);break;case CellDevice.WaterTankLarge:n.Tanks.Add(p);n.Hold(p,part.Damaged?LargeTank/2:LargeTank);break;case CellDevice.RainCollector:n.Collectors.Add(p);n.Hold(p,CollectorTank);break;
    }
    if(part.Damaged&&part.Kind==CellDevice.WaterPipe&&!n.Broken.HasValue)n.Broken=p;return !closed;
   });
   n.TooLarge=w.TooLarge;n.Open=w.Open;n.Missing=w.Missing;return n;
  }
  private void Hold(PlantSpot p,double litres){Holds[p]=litres;Capacity+=litres;}
 }
 /// <summary>
 /// Rain, water in the ground and irrigation. Blocks are only looked at when something changed or a plant asks. Networks are calculated every ten
 /// seconds up to the present; one that was not loaded catches up later, and until then its plants wait, so no time is lost or counted twice.
 /// Main thread of the server only.
 /// </summary>
 public sealed class Irrigation
 {
  public const int MaximumNetworks=1024,Reach=2,Depth=5;private const ulong Every=200,RainEvery=40,Substep=6000,KeepSoil=72000;private const double Fill=.9;
  private readonly IWaterStore store;private readonly Action<string,Exception> report;private WaterState state=new WaterState();private IWaterWorld world;private bool dirty;private ulong nextRain,nextClean;private int nextId=1;
  private readonly List<WaterNetwork> networks=new List<WaterNetwork>();private readonly Dictionary<PlantSpot,WaterNetwork> owner=new Dictionary<PlantSpot,WaterNetwork>();private readonly Queue<PlantSpot> wanted=new Queue<PlantSpot>();private readonly HashSet<PlantSpot> queued=new HashSet<PlantSpot>();
  private sealed class Head{public readonly List<PlantSpot> Plants=new List<PlantSpot>();public bool Dirty=true;}
  private readonly Dictionary<PlantSpot,Head> heads=new Dictionary<PlantSpot,Head>();private readonly Dictionary<PlantSpot,PlantSpot> fed=new Dictionary<PlantSpot,PlantSpot>();private readonly HashSet<PlantSpot> sought=new HashSet<PlantSpot>();
  // From the farm: the plant at a place with its need of water, and the temperature there at a moment.
  internal Func<PlantSpot,double?> Need=p=>null;internal Func<PlantSpot,ulong,double> Warm=(p,w)=>20;
  public string Problem{get;private set;}public RainLog Rain{get{return state.Rain;}}public IList<WaterNetwork> Networks{get{return networks;}}public IDictionary<PlantSpot,Soil> Soils{get{return state.Soils;}}public int KnownSprinklers{get{return heads.Count;}}public long Walks{get;private set;}public long Flows{get;private set;}public bool Running{get;private set;}/// <summary>Changes of blocks matter: it runs, or devices still hold water.</summary>
  public bool Stored{get{return Running||state.Devices.Count>0||state.Closed.Count>0;}}
  public Irrigation(IWaterStore store,Action<string,Exception> report){this.store=store;this.report=report??((s,e)=>{});}
  public void Start()
  {
   if(store==null)return;try{bool recovered;var s=store.LoadWater(out recovered);if(recovered){Problem="Der Wasserstand war beschädigt. Der vorherige Stand wurde geladen.";report("farm-water-recovered",null);}if(s!=null)state=s;}catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Wasserstand nicht lesbar: Tanks sind leer, alle Felder gelten als frisch gegossen.";report("farm-water-unreadable",e);}
  }
  public void Attach(IFarmWorld w){world=w as IWaterWorld;Forget();}
  private void Forget(){networks.Clear();owner.Clear();wanted.Clear();queued.Clear();heads.Clear();fed.Clear();sought.Clear();}
  private static long Chunk(int x,int z){return ((long)(x>>4)<<32)|(uint)(z>>4);}private bool Loaded(WaterNetwork n){foreach(long c in n.Chunks)if(!world.Loaded((int)(c>>32)<<4,(int)c<<4))return false;return true;}
  // ---- changes
  private void Want(PlantSpot p){if(!owner.ContainsKey(p)&&queued.Count<8192&&queued.Add(p))wanted.Enqueue(p);}
  public void Changed(int x,int y,int z)
  {
   var p=new PlantSpot(x,y,z);if(world==null||state.Devices.Count==0&&state.Closed.Count==0&&!Running||!world.Loaded(x,z))return;var kind=world.Part(x,y,z).Kind;
   // What a tank held is lost with it. This also counts while the rules are off, or a new tank would inherit the water.
   if(!Holds(kind)&&kind!=CellDevice.Sprinkler&&state.Devices.Remove(p))dirty=true;if(kind!=CellDevice.WaterValve&&state.Closed.Remove(p))dirty=true;if(!Running)return;
   WaterNetwork n;if(owner.TryGetValue(p,out n))n.Dirty=true;foreach(var q in HeatNetwork.Around(p))if(owner.TryGetValue(q,out n))n.Dirty=true;if(WaterNetwork.Member(kind))Want(p);if(kind!=CellDevice.Sprinkler)RemoveHead(p);
   foreach(var h in heads)if(Math.Abs(h.Key.X-x)<=Reach&&Math.Abs(h.Key.Z-z)<=Reach&&y<h.Key.Y&&h.Key.Y-y<=Depth+2)h.Value.Dirty=true;
  }
  public void Damaged(int x,int y,int z){WaterNetwork n;if(owner.TryGetValue(new PlantSpot(x,y,z),out n))n.Dirty=true;}
  private static bool Holds(CellDevice d){return d==CellDevice.WaterTank||d==CellDevice.WaterTankLarge||d==CellDevice.RainCollector;}
  private void RemoveHead(PlantSpot p){Head h;if(!heads.TryGetValue(p,out h))return;heads.Remove(p);foreach(var q in h.Plants){PlantSpot by;if(fed.TryGetValue(q,out by)&&by.Equals(p)){fed.Remove(q);sought.Remove(q);}}}
  private void Drop(WaterNetwork n){networks.Remove(n);foreach(var p in n.Parts){WaterNetwork o;if(owner.TryGetValue(p,out o)&&o==n)owner.Remove(p);}}
  private void Connect()
  {
   WaterNetwork old=null;foreach(var n in networks)if(n.Dirty&&Loaded(n)){old=n;break;}
   if(old!=null)
   {
    Drop(old);foreach(var p in old.Devices.Concat(new[]{old.Seed}).Concat(old.Shut.SelectMany(HeatNetwork.Around)).ToArray())Follow(p);return;
   }
   while(wanted.Count>0){var p=wanted.Dequeue();queued.Remove(p);if(owner.ContainsKey(p))continue;Follow(p);return;}
  }
  private void Follow(PlantSpot p)
  {
   if(owner.ContainsKey(p)||networks.Count>=MaximumNetworks)return;var n=WaterNetwork.Follow(world,p,Shut);Walks++;if(n==null&&world.Loaded(p.X,p.Z))RemoveHead(p);if(n==null||n.Parts.Count==1&&n.Shut.Count==1)return;n.Id=nextId++;
   foreach(var q in n.Parts)if(!n.Shut.Contains(q)){WaterNetwork o;if(owner.TryGetValue(q,out o)&&o!=n){if(n.TooLarge)continue;Drop(o);}owner[q]=n;}networks.Add(n);foreach(var s in n.Sprinklers)if(!heads.ContainsKey(s))heads[s]=new Head();
  }
  public bool Shut(PlantSpot valve){return state.Closed.Contains(valve);}
  /// <summary>Opens or closes a valve. False if there is none.</summary>
  public bool Operate(int x,int y,int z,int step)
  {
   if(!Running||step==0||!world.Loaded(x,z)||world.Part(x,y,z).Kind!=CellDevice.WaterValve)return false;var at=new PlantSpot(x,y,z);if(!(step<0?state.Closed.Add(at):state.Closed.Remove(at)))return true;dirty=true;WaterNetwork n;if(owner.TryGetValue(at,out n))n.Dirty=true;foreach(var q in HeatNetwork.Around(at)){if(owner.TryGetValue(q,out n))n.Dirty=true;else if(WaterNetwork.Member(world.Part(q.X,q.Y,q.Z).Kind))Want(q);}return true;
  }
  // ---- time
  /// <summary>Called every tick of the server.</summary>
  public void Update(ulong tick,ulong now,bool active,FarmRules rules)
  {
   if(!active||world==null){if(Running){Running=false;Forget();}if(!state.Paused&&world!=null){state.Paused=true;dirty=true;}return;}
   if(!Running){Running=true;nextRain=0;nextClean=tick+12000;}if(state.Paused){state.Paused=false;state.Rain.Resume(now);foreach(var s in state.Soils.Values.ToArray()){var fresh=new Soil(s.At,now,s.Moisture){Biome=s.Biome,Covered=s.Covered,Need=s.Need};state.Soils[s.At]=fresh;}foreach(var k in state.Devices.Keys.ToArray()){var d=state.Devices[k];d.World=now;state.Devices[k]=d;}dirty=true;}
   if(tick>=nextRain||nextRain-tick>RainEvery){nextRain=tick+RainEvery;state.Rain.Track(now,b=>RainLog.Rate(world.Precipitation(b)),rules.Rain);dirty=true;}
   Connect();foreach(var n in networks.ToArray())if(tick>=n.Next||n.Next-tick>Every){n.Next=tick+Every;if(!n.Dirty)Flow(n,now);}
   if(tick>=nextClean||nextClean-tick>12000){nextClean=tick+12000;foreach(var s in state.Soils.Values.Where(s=>s.Used+KeepSoil<now&&!Need(s.At).HasValue).ToArray()){state.Soils.Remove(s.At);sought.Remove(s.At);}}
  }
  private WaterDevice Device(PlantSpot p,ulong now){WaterDevice d;if(!state.Devices.TryGetValue(p,out d))d.World=now;if(d.World>now)d.World=now;return d;}
  private bool On(PlantSpot p){bool present;return world.Running(new RoomDevice{X=p.X,Y=p.Y,Z=p.Z,Kind=CellDevice.WaterPump},out present)&&present;}
  private void Flow(WaterNetwork n,ulong now)
  {
   if(!Loaded(n))return;if(n.Missing.HasValue&&world.Loaded(n.Missing.Value.X,n.Missing.Value.Z)){n.Dirty=true;return;}n.PumpsOn=n.Pumps.Count(On);int wet=n.Intakes.Count(p=>world.Wet(p.X,p.Y,p.Z));
   bool closed=n.Shut.Count>0;n.Fault=n.TooLarge?NetFault.TooLarge:n.Broken.HasValue?NetFault.Damaged:n.Open.HasValue?NetFault.OpenEnd:n.Missing.HasValue?NetFault.Partial:n.Sprinklers.Count==0?(closed?NetFault.ValveClosed:NetFault.NoConsumer):n.Tanks.Count+n.Collectors.Count+n.Intakes.Count==0?(closed?NetFault.ValveClosed:NetFault.NoSource):n.Pumps.Count==0?NetFault.NoPump:n.PumpsOn==0?NetFault.PumpOff:NetFault.None;
   // Part of it is not loaded: everything waits and is calculated later.
   if(n.Fault==NetFault.Partial)return;Flows++;bool tight=n.Fault!=NetFault.TooLarge&&n.Fault!=NetFault.Damaged&&n.Fault!=NetFault.OpenEnd;
   var held=n.Tanks.Concat(n.Collectors).ToArray();double content=0;ulong from=now;foreach(var p in held){var d=Device(p,now);content+=Math.Min(d.Litres,n.Holds[p]);from=Math.Min(from,d.World);}foreach(var p in n.Sprinklers)from=Math.Min(from,Device(p,now).World);
   foreach(var p in n.Sprinklers){Head h;if(!heads.TryGetValue(p,out h))heads[p]=h=new Head();if(h.Dirty)Look(p,h,now);}if(n.Sprinklers.Count>0){var p=n.Sprinklers[(int)(Flows%n.Sprinklers.Count)];Look(p,heads[p],now);}
   // Rain that each collector has caught since it was last calculated.
   var catching=new List<KeyValuePair<SeasonBiome,ulong>>();foreach(var p in n.Collectors){SeasonBiome b;if(!Roofed(p.X,p.Y+2,p.Z)&&world.Biome(p.X,p.Z,out b))catching.Add(new KeyValuePair<SeasonBiome,ulong>(b,Device(p,now).World));}
   double used=0,gained=0;ulong start=from,long0=now-from;ulong part=Math.Max(Substep,long0/64+1);
   do
   {
    ulong stop=Math.Min(now,start+part);double hours=(stop-start)/1000.0,inflow=0;foreach(var c in catching)if(stop>c.Value)inflow+=Rain.Amount(c.Key,Math.Max(start,c.Value),stop)*WaterNetwork.CollectorArea;
    double pumped=tight?n.PumpsOn*WaterNetwork.Pump*hours:0,drawn=wet>0?Math.Min(pumped,wet*WaterNetwork.Intake*hours):0,wanted=0;
    var asks=new List<KeyValuePair<Soil,double>>();foreach(var p in n.Sprinklers)
    {
     double here=0;int first=asks.Count;foreach(var q in heads[p].Plants){Soil s;if(!state.Soils.TryGetValue(q,out s))continue;Dry(s,stop);double ask=Math.Max(0,(Fill-s.Moisture)*Soil.Litres);if(ask<=0)continue;here+=ask;asks.Add(new KeyValuePair<Soil,double>(s,ask));}
     double most=WaterNetwork.Spray*hours;if(here>most){double less=most/here;for(int i=first;i<asks.Count;i++)asks[i]=new KeyValuePair<Soil,double>(asks[i].Key,asks[i].Value*less);here=most;}wanted+=here;
    }
    // Everybody gets the same share of what he needs.
    double give=Math.Min(wanted,Math.Min(pumped,content+inflow+drawn));if(give>0)foreach(var a in asks)a.Key.Set(stop,a.Key.Moisture+a.Value*(give/wanted)/Soil.Litres);
    double fresh=Math.Min(drawn,Math.Max(0,give+n.Capacity-content-inflow)),before=content;content=Math.Max(0,Math.Min(n.Capacity,content+inflow+fresh-give));used+=give;gained+=content-before+give;start=stop;
   }while(start<now);
   // Connected tanks stand at the same level.
   foreach(var p in held)state.Devices[p]=new WaterDevice{Litres=n.Capacity>0?content*n.Holds[p]/n.Capacity:0,World=now};if(state.Devices.Count<WaterState.MostDevices)foreach(var p in n.Sprinklers)state.Devices[p]=new WaterDevice{World=now};n.Last=now;n.Litres=content;if(long0>0){n.Use=used*RainLog.Day/long0;n.Inflow=gained*RainLog.Day/long0;}
   if(n.Fault==NetFault.None&&content<=.01&&wet==0)n.Fault=NetFault.Empty;n.Plants=n.Sprinklers.Sum(p=>heads[p].Plants.Count);dirty=true;
  }
  /// <summary>Plants below a sprinkler: two blocks to every side and up to five down, unless something closed is between.</summary>
  private void Look(PlantSpot p,Head h,ulong now)
  {
   h.Dirty=false;var found=new List<PlantSpot>();for(int a=-Reach;a<=Reach;a++)for(int b=-Reach;b<=Reach;b++)for(int d=1;d<=Depth;d++)
   {
    var q=new PlantSpot(p.X+a,p.Y-d,p.Z+b);if(!world.Loaded(q.X,q.Z)){h.Dirty=true;break;}double? need=Need(q);if(need.HasValue){found.Add(q);break;}if(Stops(world.Cell(q.X,q.Y,q.Z)))break;
   }
   foreach(var q in h.Plants){PlantSpot by;if(fed.TryGetValue(q,out by)&&by.Equals(p))fed.Remove(q);}h.Plants.Clear();h.Plants.AddRange(found);foreach(var q in found){if(!fed.ContainsKey(q))fed[q]=p;Ground(q,now,Need(q).Value);}
  }
  private static bool Stops(ClimateCell c){return (c.Blocked&3)!=0&&c.Hull!=CellHull.Fixture&&!WaterNetwork.Member(c.Device);}
  /// <summary>Something above keeps the rain away: a roof, also one of glass. Pipes and sprinklers do not.</summary>
  public bool Roofed(int x,int y,int z){for(int h=world.Top(x,z);h>y;h--)if(Stops(world.Cell(x,h,z)))return true;return false;}
  /// <summary>The ground of a plant that rain alone does not decide about.</summary>
  private Soil Ground(PlantSpot p,ulong now,double need,bool? roofed=null)
  {
   bool covered=roofed??Roofed(p.X,p.Y,p.Z);Soil s;SeasonBiome b;world.Biome(p.X,p.Z,out b);
   if(!state.Soils.TryGetValue(p,out s)){if(state.Soils.Count>=WaterState.MostSoils)return null;state.Soils[p]=s=new Soil(p,now,covered?1:Open(b,now)){Biome=b,Covered=covered};dirty=true;}
   else if(s.Covered!=covered){Dry(s,now);s.Covered=covered;dirty=true;}s.Need=need;s.Used=Math.Max(s.Used,now);return s;
  }
  /// <summary>Water in open ground, from the time since the last rain.</summary>
  private double Open(SeasonBiome b,ulong now){return Math.Max(.125,1-Rain.Days(b,now)/6);}
  /// <summary>Brings a soil up to a moment without irrigation.</summary>
  private void Dry(Soil s,ulong to)
  {
   if(to<s.World){s.Rewind(to);dirty=true;return;}ulong from=s.World,all=to-from;if(all==0)return;ulong step=Math.Max(3000,all/64+1);double m=s.Moisture;while(from<to){ulong next=Math.Min(to,from+step);m-=Soil.Loss(s.Need,Warm(s.At,from+(next-from)/2))*(next-from)/1000;if(!s.Covered)m+=Rain.Amount(s.Biome,from,next)/Soil.Litres;m=Math.Max(0,Math.Min(1,m));s.Set(next,m);from=next;}dirty=true;
  }
  // ---- plants
  /// <summary>
  /// Water of one plant. soil: its ground if a roof or a sprinkler is above it, otherwise only rain counts. False while the network of its
  /// sprinkler is not known or not up to date.
  /// </summary>
  public bool Plant(PlantSpot p,double need,ulong now,out Soil soil,out bool roofed,out bool sprinkled)
  {
   soil=null;sprinkled=false;roofed=Roofed(p.X,p.Y,p.Z);PlantSpot by;if(!fed.TryGetValue(p,out by)&&!sought.Contains(p)&&!Seek(p,now))return false;sprinkled=fed.TryGetValue(p,out by);if(!sprinkled&&!roofed){if(state.Soils.Remove(p))dirty=true;return true;}
   WaterNetwork n=null;if(sprinkled&&!owner.TryGetValue(by,out n)){if(networks.Count<MaximumNetworks){Want(by);return false;}}
   soil=Ground(p,sprinkled&&n!=null&&state.Soils.ContainsKey(p)?state.Soils[p].World:now,need,roofed);if(soil==null)return true;if(n==null){Dry(soil,now);return true;}return soil.World+2000>=now&&soil.World<=now;
  }
  /// <summary>Looks once for sprinklers above a plant that were there before the server started.</summary>
  private bool Seek(PlantSpot p,ulong now)
  {
   bool complete=true;for(int a=-Reach;a<=Reach;a++)for(int b=-Reach;b<=Reach;b++){if(!world.Loaded(p.X+a,p.Z+b)){complete=false;continue;}for(int d=1;d<=Depth;d++){var q=new PlantSpot(p.X+a,p.Y+d,p.Z+b);if(world.Part(q.X,q.Y,q.Z).Kind!=CellDevice.Sprinkler)continue;Head h;if(!heads.TryGetValue(q,out h))heads[q]=h=new Head();h.Dirty=true;Look(q,h,now);Want(q);}}
   if(complete)sought.Add(p);return complete;
  }
  public void Gone(PlantSpot p){fed.Remove(p);sought.Remove(p);}
  public WaterNetwork NetworkAt(PlantSpot p){WaterNetwork n;return owner.TryGetValue(p,out n)?n:null;}
  public WaterNetwork NetworkOf(PlantSpot plant){PlantSpot by;return fed.TryGetValue(plant,out by)?NetworkAt(by):null;}
  public double Level(PlantSpot p){WaterDevice d;return state.Devices.TryGetValue(p,out d)?d.Litres:0;}
  public WaterAnswer? Answer(PlantSpot at)
  {
   if(!Running)return null;var n=NetworkAt(at);if(n==null){if(Shut(at))foreach(var q in HeatNetwork.Around(at))if((n=NetworkAt(q))!=null)break;if(n==null){if(WaterNetwork.Member(world.Part(at.X,at.Y,at.Z).Kind))Want(at);return null;}}return Describe(n);
  }
  public static WaterAnswer Describe(WaterNetwork n){return new WaterAnswer{Fault=n.Fault,Parts=n.Parts.Count,Sprinklers=n.Sprinklers.Count,Plants=n.Plants,Pumps=n.Pumps.Count,PumpsOn=n.PumpsOn,Sources=n.Collectors.Count+n.Intakes.Count,Tanks=n.Tanks.Count,Shut=n.Shut.Count,Litres=n.Litres,Capacity=n.Capacity,Use=n.Use,Inflow=n.Inflow,Problem=n.Fault==NetFault.OpenEnd?n.Open:n.Fault==NetFault.Damaged?n.Broken:n.Fault==NetFault.Partial?n.Missing:n.Fault==NetFault.ValveClosed&&n.Shut.Count>0?n.Shut[0]:(PlantSpot?)null};}
  // ---- storage
  public byte[] TakeChanges(){if(!dirty)return null;dirty=false;return state.Snapshot();}public void Write(byte[] bytes){if(store!=null)store.SaveWater(bytes);}public void NotWritten(){dirty=true;}
 }
}
