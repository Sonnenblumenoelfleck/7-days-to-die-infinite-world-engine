using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>Climate at one place. The same answer for plants, devices and players.</summary>
 public struct ClimatePoint
 {
  /// <summary>False while the surroundings are not known yet; the other values are then those of the open country.</summary>
  public bool Known;/// <summary>In a closed room.</summary>
  public bool Inside;/// <summary>Something above keeps rain away.</summary>
  public bool Covered;/// <summary>Below the ground, where it is never as cold or hot as outside.</summary>
  public bool Underground;
  public double Temperature,Outside,Heating,Cooling,Loss,Ventilation,Target;public int RoomId,Volume;public RoomState? Room;public SeasonBiome Biome;
 }
 public struct NetAnswer{public bool Air;public NetFault Fault;public int Parts,Sources,SourcesOn,Pumps,PumpsOn,Ends,Shut,Watts;public double Available,Delivered,Loss,Fuel;public PlantSpot? Problem;}
 /// <summary>
 /// One climate for everything: rooms with their temperature, heating and air networks, lamps, and the temperature at any place. Blocks are only looked
 /// at when somebody asks for a place; changes of blocks mark what has to be looked at again. Main thread of the server only.
 /// </summary>
 public sealed class ClimateController
 {
  public const int MaximumRooms=256,MaximumNetworks=256,CellsPerStep=500;public const double LowestTarget=5,HighestTarget=35;private const ulong Every=40,KeepRoom=72000,KeepFailure=4000;
  private readonly IClimateStore store;private readonly Action<string,Exception> report;private readonly Func<SeasonRecord> season;private IFarmWorld world;private IClimateWorld full;
  private readonly List<Greenhouse> rooms=new List<Greenhouse>();private readonly Queue<PlantSpot> wanted=new Queue<PlantSpot>();private readonly HashSet<PlantSpot> queued=new HashSet<PlantSpot>();private RoomSurvey survey;private Greenhouse renewing;private bool surveyStale;private int nextId=1,turn;private ulong next;
  private readonly List<HeatNetwork> networks=new List<HeatNetwork>();private readonly Dictionary<PlantSpot,HeatNetwork> owner=new Dictionary<PlantSpot,HeatNetwork>();private readonly Queue<PlantSpot> parts=new Queue<PlantSpot>();private readonly HashSet<PlantSpot> partsQueued=new HashSet<PlantSpot>();private readonly Dictionary<PlantSpot,Greenhouse> endRoom=new Dictionary<PlantSpot,Greenhouse>();private bool endsStale=true;private int nextNetwork=1;
  private ClimateState state=new ClimateState();private bool stateDirty;private readonly Dictionary<PlantSpot,KeyValuePair<double,ulong>> embers=new Dictionary<PlantSpot,KeyValuePair<double,ulong>>();
  public ClimateRules Rules{get;private set;}public string Problem{get;private set;}public bool Faulted{get;private set;}/// <summary>Farming needs rooms as well, without the other switches.</summary>
  public Func<bool> Farming=()=>false;/// <summary>Hours at which the sun rises and sets, from the settings of the game.</summary>
  public double Dawn=4,Dusk=22;
  public IList<Greenhouse> Rooms{get{return rooms;}}public IList<HeatNetwork> Networks{get{return networks;}}public long Surveys{get;private set;}public long SurveyedCells{get;private set;}public long NetworkWalks{get;private set;}public long LampWalks{get;private set;}public long LightHits{get;private set;}public int KnownLamps{get{return lamps.Count;}}public IDictionary<string,Body> Bodies{get{return state.Bodies;}}
  public ClimateController(IClimateStore store,Func<SeasonRecord> season,Action<string,Exception> report){this.store=store??new NoClimateStore();this.season=season??throw new ArgumentNullException("season");this.report=report??((s,e)=>{});Rules=new ClimateRules();}
  private bool Ready{get{return !Faulted&&world!=null&&season()!=null;}}
  /// <summary>Rooms are kept up to date.</summary>
  public bool Active{get{return Ready&&(Farming()||Rules.Networks||Rules.Survival);}}public bool LightActive{get{return Rules.Light&&full!=null&&Ready;}}public bool NetworksActive{get{return Rules.Networks&&full!=null&&Ready;}}public bool SurvivalActive{get{return Rules.Survival&&full!=null&&Ready;}}
  public void Start()
  {
   bool recovered;try{var r=store.LoadRules(out recovered);if(recovered){Problem="Die Klimaregeln waren beschädigt. Der vorherige Stand wurde geladen.";report("climate-rules-recovered",null);}if(r!=null)Rules=r;}catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Klimaregeln nicht lesbar, alle Zusatzfunktionen bleiben aus: "+e.Message;report("climate-rules-unreadable",e);}
   try{var s=store.LoadState(out recovered);if(recovered){Problem="Der Klimazustand war beschädigt. Der vorherige Stand wurde geladen.";report("climate-state-recovered",null);}if(s!=null)state=s;}catch(Exception e)when(FaultPolicy.Handleable(e)){Problem="Klimazustand nicht lesbar; Thermostate stehen wieder auf 20 °C und Ventile sind offen.";report("climate-state-unreadable",e);}
  }
  public void Attach(IFarmWorld w){world=w;full=w as IClimateWorld;Forget();}
  private void Forget(){rooms.Clear();wanted.Clear();queued.Clear();survey=null;renewing=null;networks.Clear();owner.Clear();parts.Clear();partsQueued.Clear();endRoom.Clear();endsStale=true;lamps.Clear();lit.Clear();chunkLamps.Clear();stamps.Clear();embers.Clear();}
  public void Configure(ClimateRules r,long expectedRevision)
  {
   if(expectedRevision!=Rules.Revision)throw new InvalidOperationException("Die Klimaregeln wurden inzwischen geändert. Anzeige aktualisieren und erneut versuchen.");r=new ClimateRules(r.Light,r.Networks,r.Survival,checked(Rules.Revision+1));store.SaveRules(r);if(r.Networks!=Rules.Networks){KeepWarmth();Forget();}Rules=r;Faulted=false;Problem=null;
  }
  public void Fault(string where,Exception e){if(Faulted)return;Faulted=true;Problem="Abgeschaltet nach Fehler: "+e.GetType().Name;report(where,e);}
  // ---- rooms
  public Greenhouse RoomAt(int x,int y,int z){foreach(var g in rooms)if(g.Room.Contains(x,y,z))return g;return null;}
  /// <summary>Asks for a look at the room around a place.</summary>
  public void Want(int x,int y,int z){if(world.Cell(x,y,z).Blocked==ClimateCell.All)return;var s=new PlantSpot(x,y,z);if(rooms.Count<MaximumRooms&&queued.Count<4096&&queued.Add(s))wanted.Enqueue(s);}
  /// <summary>Something is above. Pipes alone are not: a field below a sprinkler is open country and needs no survey.</summary>
  public bool Covered(int x,int y,int z)
  {
   int top=world.Top(x,z);if(top<=y+1)return false;if(!Pipe(world.Cell(x,top,z)))return true;for(int h=top-1;h>y+1;h--){var c=world.Cell(x,h,z);if(c.Blocked!=0&&!Pipe(c))return true;}return false;
  }
  private static bool Pipe(ClimateCell c){return c.Hull==CellHull.Fixture||WaterNetwork.Member(c.Device);}
  /// <summary>Climate at a place, for anything that is there. Starts a look at the surroundings if they are not known yet.</summary>
  public ClimatePoint At(int x,int y,int z,ulong worldTime)
  {
   var c=new ClimatePoint();var s=season();SeasonBiome b;if(!Active||!world.Loaded(x,z)||!world.Biome(x,z,out b))return c;c.Biome=b;c.Outside=c.Temperature=FarmClimate.Outside(s,b,y,worldTime);c.Covered=Covered(x,y,z);var g=RoomAt(x,y,z);
   if(g==null){c.Known=!c.Covered||rooms.Count>=MaximumRooms;if(c.Covered)Want(x,y,z);return c;}g.LastUsed=s.WorldTime;c.Known=!g.Dirty;c.RoomId=g.Id;c.Room=g.Room.State;c.Volume=g.Room.Cells;c.Covered=true;
   if(!g.Room.Usable){int hull=g.Room.Earth+g.Room.Solid+g.Room.Glass;if(hull>0&&g.Room.Earth>hull*.7){c.Underground=true;c.Temperature=12+(c.Outside-12)*.35;}else if(g.Room.State==RoomState.Open)c.Covered=world.Top(x,z)>y+1;return c;}
   c.Inside=true;c.Temperature=g.At(s,worldTime,x,y,z);c.Loss=RoomClimate.Loss(g.Room);c.Heating=g.Power.HeatersOn*RoomClimate.Heater+g.Power.Fire+g.Power.NetHeat;c.Cooling=g.Power.CoolersOn*RoomClimate.Cooler+g.Power.NetCool;c.Ventilation=g.Power.FansOn*RoomClimate.FanFlow+g.Power.NetAir;c.Target=g.Power.Target;return c;
  }
  /// <summary>A block changed. Costs something only if rooms, networks or lamps are near.</summary>
  public void Changed(int x,int y,int z,bool hull)
  {
   if(!hull)return;foreach(var g in rooms)if(!g.Dirty&&g.Room.Near(x,y,z))g.Dirty=true;if(survey!=null&&survey.Room.Near(x,y,z))surveyStale=true;if(Rules.Light){stamps[Chunk(x>>4,z>>4)]=++stamp;}
   if(!Rules.Networks||full==null)return;var p=new PlantSpot(x,y,z);HeatNetwork n;if(owner.TryGetValue(p,out n))n.Dirty=true;foreach(var q in HeatNetwork.Around(p))if(owner.TryGetValue(q,out n))n.Dirty=true;
   if(full.Loaded(x,z)){var kind=full.Part(x,y,z).Kind;if(HeatNetwork.IsAir(kind)||HeatNetwork.IsWater(kind))WantPart(p);if(kind!=CellDevice.Valve&&state.Closed.Remove(p))stateDirty=true;if(kind!=CellDevice.Thermostat&&state.Targets.Count>0&&full.Cell(x,y,z).Device!=CellDevice.Thermostat&&state.Targets.Remove(p))stateDirty=true;}
  }
  /// <summary>A part of a network was hit or repaired.</summary>
  public void Damaged(int x,int y,int z){HeatNetwork n;if(owner.TryGetValue(new PlantSpot(x,y,z),out n))n.Dirty=true;}
  /// <summary>Bounded work, called every tick of the server: one step of a survey, one network, and every two seconds heat and lamps.</summary>
  public void Update(ulong tick,ulong worldTime)
  {
   if(!Active){if(rooms.Count>0||wanted.Count>0||networks.Count>0)Forget();return;}var s=season();
   if(survey==null)
   {
    renewing=null;for(int i=0;i<rooms.Count&&renewing==null;i++){var g=rooms[(turn+i)%rooms.Count];if(g.Dirty&&world.Loaded(g.Room.Seed.X,g.Room.Seed.Z)){renewing=g;turn=(turn+i+1)%rooms.Count;}}
    if(renewing!=null){var at=renewing.Room.Seed;survey=new RoomSurvey(at.X,at.Y,at.Z);}else while(wanted.Count>0&&survey==null){var w=wanted.Dequeue();queued.Remove(w);if(RoomAt(w.X,w.Y,w.Z)==null)survey=new RoomSurvey(w.X,w.Y,w.Z);}surveyStale=false;
   }
   if(survey!=null)
   {
    if(surveyStale){var at=survey.Room.Seed;survey=new RoomSurvey(at.X,at.Y,at.Z);surveyStale=false;}int before=survey.Room.Cells;bool end=survey.Step(world,CellsPerStep);SurveyedCells+=survey.Room.Cells-before;if(end){Surveys++;Finish(survey.Room,s);survey=null;renewing=null;}
   }
   if(NetworksActive)Connect();if(tick<next&&next-tick<=Every)return;next=tick+Every;
   for(int i=rooms.Count-1;i>=0;i--){var g=rooms[i];ulong idle=s.WorldTime>g.LastUsed?s.WorldTime-g.LastUsed:0;if(idle>(g.Room.Usable?KeepRoom:KeepFailure)){rooms.RemoveAt(i);endsStale=true;}}
   if(NetworksActive)HeatAll(s);else foreach(var g in rooms)if(g.Room.Usable)g.Update(s,s.WorldTime,Devices(g,s,false));PollLamps(s.WorldTime);
  }
  private void Finish(Room r,SeasonRecord s)
  {
   endsStale=true;if(r.State==RoomState.Unloaded){if(renewing==null)return;renewing.Dirty=false;return;}
   SeasonBiome biome;if(!world.Biome(r.Seed.X,r.Seed.Z,out biome))biome=SeasonBiome.Forest;if(renewing!=null&&rooms.Contains(renewing))renewing.Renew(r);
   else{// The air of two rooms can become one; the older room keeps its history.
    Greenhouse same=rooms.FirstOrDefault(g=>r.Contains(g.Room.Seed.X,g.Room.Seed.Y,g.Room.Seed.Z));if(same!=null)same.Renew(r);else{same=new Greenhouse(nextId++,r,biome){LastUsed=s.WorldTime};rooms.Add(same);Recall(same,s.WorldTime);}renewing=same;}
   rooms.RemoveAll(g=>g!=renewing&&r.Contains(g.Room.Seed.X,g.Room.Seed.Y,g.Room.Seed.Z));if(!r.Usable)return;if(NetworksActive){foreach(var d in r.Devices)if(d.Kind==CellDevice.Radiator||d.Kind==CellDevice.Outlet)WantPart(new PlantSpot(d.X,d.Y,d.Z));next=0;}else renewing.Update(s,s.WorldTime,Devices(renewing,s,false));
  }
  private RoomPower Devices(Greenhouse g,SeasonRecord s,bool managed)
  {
   var p=new RoomPower{Managed=managed};foreach(var d in g.Room.Devices)
   {
    var at=new PlantSpot(d.X,d.Y,d.Z);if(managed&&d.Kind>=CellDevice.Pipe){if(d.Kind==CellDevice.Radiator)p.Radiators++;else if(d.Kind==CellDevice.Outlet)p.Outlets++;else if(d.Kind==CellDevice.Thermostat)p.Target=Math.Max(p.Target,Target(at));continue;}if(d.Kind>=CellDevice.Generator&&!managed)continue;
    HeatNetwork duct;if(managed&&HeatNetwork.Blower(d.Kind)&&owner.TryGetValue(at,out duct)&&(d.Kind==CellDevice.Fan||duct.Working))continue;// Its heat goes into the duct.
    bool present,on=world.Running(d,out present);if(!present)continue;if(d.Kind==CellDevice.Door){if(on!=d.Open)g.Dirty=true;continue;}
    switch(d.Kind){case CellDevice.Heater:p.Heaters++;if(on)p.HeatersOn++;break;case CellDevice.Cooler:p.Coolers++;if(on)p.CoolersOn++;break;case CellDevice.Fan:p.Fans++;if(on)p.FansOn++;break;case CellDevice.Campfire:p.Fire+=Fire(at,on,RoomClimate.Campfire,managed?.25:0,s.WorldTime);break;case CellDevice.Forge:p.Fire+=Fire(at,on,RoomClimate.Forge,managed?1:0,s.WorldTime);break;case CellDevice.Generator:if(on)p.Fire+=RoomClimate.Generator;break;}
   }
   return p;
  }
  /// <summary>Heat of a fire. Stones and iron stay warm for a while after it went out; hours: time to a third.</summary>
  private double Fire(PlantSpot at,bool on,double watts,double hours,ulong now)
  {
   if(hours<=0)return on?watts:0;if(on){embers[at]=new KeyValuePair<double,ulong>(hours,now);return watts;}KeyValuePair<double,ulong> e;if(!embers.TryGetValue(at,out e))return 0;double gone=now>e.Value?(now-e.Value)/1000.0:0;if(gone>hours*4){embers.Remove(at);return 0;}return watts*Math.Exp(-gone/hours);
  }
  // ---- networks
  public double Target(PlantSpot thermostat){double t;return state.Targets.TryGetValue(thermostat,out t)?t:RoomClimate.HeatTo;}public bool Shut(PlantSpot valve){return state.Closed.Contains(valve);}
  private void WantPart(PlantSpot p){if(!owner.ContainsKey(p)&&partsQueued.Count<4096&&partsQueued.Add(p))parts.Enqueue(p);}
  private void Drop(HeatNetwork n){networks.Remove(n);foreach(var p in n.Parts){HeatNetwork o;if(owner.TryGetValue(p,out o)&&o==n)owner.Remove(p);}}
  /// <summary>Follows at most one changed or unknown network.</summary>
  private void Connect()
  {
   HeatNetwork old=null;foreach(var n in networks)if(n.Dirty&&n.Parts.All(p=>full.Loaded(p.X,p.Z))){old=n;break;}
   if(old!=null)
   {
    Drop(old);// A cut network becomes several; each part that can supply or use heat belongs to one of them.
    foreach(var p in old.Ends.Concat(old.Boilers).Concat(old.Pumps).Concat(old.Valves).Concat(old.Coolers).Concat(old.Intakes).Concat(new[]{old.Seed}).Concat(old.Shut.SelectMany(HeatNetwork.Around)).ToArray())Follow(p);return;
   }
   while(parts.Count>0){var p=parts.Dequeue();partsQueued.Remove(p);if(owner.ContainsKey(p))continue;Follow(p);return;}
  }
  private void Follow(PlantSpot p)
  {
   if(owner.ContainsKey(p)||networks.Count>=MaximumNetworks)return;var n=HeatNetwork.Follow(full,p,Shut);NetworkWalks++;if(n==null||n.Parts.Count==1&&n.Shut.Count==1)return;n.Id=nextNetwork++;
   // A closed valve is an end for both sides and belongs to none.
   foreach(var q in n.Parts)if(!Shut(q)||!n.Shut.Contains(q)){HeatNetwork o;if(owner.TryGetValue(q,out o)&&o!=n)Drop(o);owner[q]=n;}networks.Add(n);next=0;
  }
  private void HeatAll(SeasonRecord s)
  {
   if(endsStale){endsStale=false;endRoom.Clear();foreach(var g in rooms)if(g.Room.Usable)foreach(var d in g.Room.Devices)if(d.Kind==CellDevice.Radiator||d.Kind==CellDevice.Outlet)endRoom[new PlantSpot(d.X,d.Y,d.Z)]=g;}
   double hour=s.WorldTime%24000/1000.0;var claimed=new HashSet<PlantSpot>();foreach(var n in networks){SeasonBiome b;if(!world.Biome(n.Seed.X,n.Seed.Z,out b))b=SeasonBiome.Forest;if(n.Missing.HasValue&&full.Loaded(n.Missing.Value.X,n.Missing.Value.Z))n.Dirty=true;n.Measure(full,FarmClimate.Outside(s,b,n.Seed.Y,s.WorldTime),claimed);}
   var power=new Dictionary<Greenhouse,RoomPower>();var need=new Dictionary<Greenhouse,double[]>();
   foreach(var g in rooms)if(g.Room.Usable){var p=Devices(g,s,true);double free,outside=FarmClimate.Outside(s,g.Biome,g.Altitude,s.WorldTime),loss=RoomClimate.Loss(g.Room),t=RoomClimate.Settled(g.Room,p,outside,hour,out free),target=p.Target>0?p.Target:RoomClimate.HeatTo,cool=p.Target>0?p.Target+1:RoomClimate.CoolTo;power[g]=p;need[g]=new[]{Math.Max(0,(target+1-t)*loss),Math.Max(0,(t-cool)*loss),0,0};}
   foreach(var n in networks)if(n.Working)foreach(var e in n.Ends){Greenhouse g;if(endRoom.TryGetValue(e,out g)&&need.ContainsKey(g)){if(n.Available>0)need[g][2]++;if(n.CoolAvailable>0)need[g][3]++;}}
   foreach(var n in networks)
   {
    if(!n.Working)continue;double most=n.Air?HeatNetwork.Outlet:HeatNetwork.Radiator,coldWanted=0;foreach(var e in n.Ends){Greenhouse g;if(!endRoom.TryGetValue(e,out g)||!need.ContainsKey(g)){if(!n.Air)n.Wanted+=most;continue;}// A radiator in the open heats the country.
      var d=need[g];if(n.Available>0)n.Wanted+=Math.Min(most,d[0]/d[2]);if(n.CoolAvailable>0)coldWanted+=Math.Min(most,d[1]/d[3]);}
    // Everybody gets the same share of what he needs; what is left is offered to all alike.
    double share=n.Wanted<=n.Available?1:n.Available/n.Wanted,cold=coldWanted<=n.CoolAvailable?1:n.CoolAvailable/coldWanted;n.Delivered=n.Wanted*share;n.CoolDelivered=coldWanted*cold;int inside=n.Ends.Count(e=>endRoom.ContainsKey(e));
    foreach(var e in n.Ends)
    {
     Greenhouse g;if(!endRoom.TryGetValue(e,out g)||!need.ContainsKey(g))continue;var d=need[g];var p=power[g];
     if(n.Available>0){double own=Math.Min(most,d[0]/d[2]);p.NetHeat+=Math.Min(most,own*share+(n.Available-n.Delivered)/inside);}if(n.CoolAvailable>0){double own=Math.Min(most,d[1]/d[3]);p.NetCool+=Math.Min(most,own*cold+(n.CoolAvailable-n.CoolDelivered)/inside);}
     if(n.Air&&n.Intakes.Count>0)p.NetAir+=n.PumpsOn*RoomClimate.FanFlow/inside;power[g]=p;
    }
   }
   foreach(var p in power)p.Key.Update(s,s.WorldTime,p.Value);
  }
  public HeatNetwork NetworkAt(int x,int y,int z){HeatNetwork n;return owner.TryGetValue(new PlantSpot(x,y,z),out n)?n:null;}
  /// <summary>The network of a part somebody looks at.</summary>
  public NetAnswer? Network(int x,int y,int z)
  {
   if(!NetworksActive)return null;var at=new PlantSpot(x,y,z);var n=NetworkAt(x,y,z);if(n==null){var kind=full.Part(x,y,z).Kind;if(Shut(at))foreach(var q in HeatNetwork.Around(at))if((n=NetworkAt(q.X,q.Y,q.Z))!=null)break;if(n==null){if(HeatNetwork.IsAir(kind)||HeatNetwork.IsWater(kind))WantPart(at);return null;}}
   return new NetAnswer{Air=n.Air,Fault=n.Fault,Parts=n.Parts.Count,Sources=n.Sources,SourcesOn=n.SourcesOn,Pumps=n.Pumps.Count,PumpsOn=n.PumpsOn,Ends=n.Ends.Count,Shut=n.Shut.Count,Watts=n.Watts,Available=Math.Max(n.Available,n.CoolAvailable),Delivered=n.Delivered+n.CoolDelivered,Loss=n.Loss,Fuel=n.Fuel,Problem=n.Fault==NetFault.OpenEnd?n.Open:n.Fault==NetFault.Damaged?n.Broken:n.Fault==NetFault.Partial?n.Missing:n.Fault==NetFault.ValveClosed&&n.Shut.Count>0?n.Shut[0]:(PlantSpot?)null};
  }
  /// <summary>A player turns a thermostat by step degrees, or a valve: up opens, down closes. Returns false if there is nothing to operate.</summary>
  public bool Operate(int x,int y,int z,int step)
  {
   if(!NetworksActive||step==0||!full.Loaded(x,z))return false;var at=new PlantSpot(x,y,z);var kind=full.Cell(x,y,z).Device;if(kind==CellDevice.Thermostat){state.Targets[at]=Math.Max(LowestTarget,Math.Min(HighestTarget,Target(at)+Math.Sign(step)));stateDirty=true;next=0;return true;}
   if(kind!=CellDevice.Valve)return false;bool changed=step<0?state.Closed.Add(at):state.Closed.Remove(at);if(!changed)return true;stateDirty=true;HeatNetwork n;if(owner.TryGetValue(at,out n))n.Dirty=true;foreach(var q in HeatNetwork.Around(at)){if(owner.TryGetValue(q,out n))n.Dirty=true;else if(HeatNetwork.IsWater(full.Part(q.X,q.Y,q.Z).Kind))WantPart(q);}return true;
  }
  // ---- lamps
  internal sealed class LampState{public Lamp Lamp;public bool On;public ulong Used;public readonly List<KeyValuePair<ulong,bool>> Past=new List<KeyValuePair<ulong,bool>>();public bool Was(ulong w){for(int i=Past.Count-1;i>0;i--)if(Past[i].Key<=w)return Past[i].Value;return Past.Count>0?Past[0].Value:On;}}
  /// <summary>Lamps that reach one plant, the strongest first, and light of the sky there.</summary>
  public sealed class Lit{internal long Made;internal LampState[] Lamps;internal double[] Factors;public int Sky;
   /// <summary>Next moment after w at which one of the lamps went on or off.</summary>
   public ulong Switched(ulong w){ulong next=ulong.MaxValue;foreach(var l in Lamps)for(int i=1;i<l.Past.Count;i++)if(l.Past[i].Key>w){next=Math.Min(next,l.Past[i].Key);break;}return next;}
   public double At(ulong world,double dawn,double dusk,out LightSource source,out PlantSpot? lamp){double sun=GrowthFormula.Sky(Sky)*GrowthFormula.Day(world%24000/1000.0,dawn,dusk);source=sun>0?LightSource.Sun:LightSource.None;lamp=null;for(int i=0;i<Lamps.Length&&Factors[i]>sun;i++)if(Lamps[i].Was(world)){source=LightSource.Lamp;lamp=Lamps[i].Lamp.At;return Factors[i];}return sun;}}
  private readonly Dictionary<PlantSpot,LampState> lamps=new Dictionary<PlantSpot,LampState>();private readonly Dictionary<PlantSpot,Lit> lit=new Dictionary<PlantSpot,Lit>();private readonly Dictionary<long,KeyValuePair<long,IList<Lamp>>> chunkLamps=new Dictionary<long,KeyValuePair<long,IList<Lamp>>>();private readonly Dictionary<long,long> stamps=new Dictionary<long,long>();private long stamp;private readonly Queue<LampState> polling=new Queue<LampState>();
  private static long Chunk(int x,int z){return ((long)x<<32)|(uint)z;}
  private long Stamp(long chunk){long v;return stamps.TryGetValue(chunk,out v)?v:0;}
  private IList<Lamp> In(int cx,int cz){long key=Chunk(cx,cz),now=Stamp(key);KeyValuePair<long,IList<Lamp>> k;if(chunkLamps.TryGetValue(key,out k)&&k.Key==now)return k.Value;var l=full.Lamps(cx,cz);if(l==null)return null;if(chunkLamps.Count>4096)chunkLamps.Clear();chunkLamps[key]=new KeyValuePair<long,IList<Lamp>>(now,l);return l;}
  /// <summary>Light at a plant, or null while it is not known. Several lamps do not add up: the strongest one counts, the lower position at a tie.</summary>
  public Lit Light(int x,int y,int z,ulong worldTime)
  {
   int cx=x>>4,cz=z>>4;var at=new PlantSpot(x,y,z);Lit l;int sky=full.Sky(x,y+1,z);if(sky<0)return null;if(lit.TryGetValue(at,out l)){bool good=true;for(int a=-1;a<=1&&good;a++)for(int b=-1;b<=1&&good;b++)good=Stamp(Chunk(cx+a,cz+b))<=l.Made;if(good){LightHits++;l.Sky=sky;foreach(var u in l.Lamps)u.Used=worldTime;return l;}}
   var found=new List<KeyValuePair<double,Lamp>>();bool complete=true;for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++){var list=In(cx+a,cz+b);if(list==null){complete=false;continue;}foreach(var lamp in list){double f=lamp.Type.At(x-lamp.At.X,y-lamp.At.Y,z-lamp.At.Z,lamp.Direction);if(f>0)found.Add(new KeyValuePair<double,Lamp>(f,lamp));}}
   found.Sort((p,q)=>{int c=q.Key.CompareTo(p.Key);if(c==0)c=p.Value.At.Y.CompareTo(q.Value.At.Y);if(c==0)c=p.Value.At.X.CompareTo(q.Value.At.X);return c!=0?c:p.Value.At.Z.CompareTo(q.Value.At.Z);});
   var use=new List<LampState>();var factor=new List<double>();foreach(var f in found)
   {
    if(use.Count>=8)break;LampWalks++;bool? pass=LightRay.Passes(full,f.Value.At,.5,.5,.5,at,.5,.5,.5);if(pass==false)pass=LightRay.Passes(full,f.Value.At,.5,.5,.5,at,.5,.95,.5);if(!pass.HasValue){complete=false;continue;}if(!pass.Value)continue;
    LampState s;if(!lamps.TryGetValue(f.Value.At,out s)||!ReferenceEquals(s.Lamp.Type,f.Value.Type)&&s.Lamp.Type.Name!=f.Value.Type.Name){lamps[f.Value.At]=s=new LampState{Lamp=f.Value};Poll(s,worldTime);polling.Enqueue(s);}s.Lamp=f.Value;s.Used=worldTime;use.Add(s);factor.Add(f.Key);
   }
   if(!complete&&sky<11)return null;l=new Lit{Made=stamp,Lamps=use.ToArray(),Factors=factor.ToArray(),Sky=sky};if(complete){if(lit.Count>65536)lit.Clear();lit[at]=l;}return l;
  }
  private bool Poll(LampState s,ulong now){bool present,on=full.Shining(s.Lamp,out present);if(!present){on=false;stamps[Chunk(s.Lamp.At.X>>4,s.Lamp.At.Z>>4)]=++stamp;}s.On=on;if(s.Past.Count==0||s.Past[s.Past.Count-1].Value!=on){if(s.Past.Count>=32)s.Past.RemoveAt(0);s.Past.Add(new KeyValuePair<ulong,bool>(now,on));}return present;}
  private void PollLamps(ulong now)
  {
   if(!LightActive){if(lamps.Count>0){lamps.Clear();lit.Clear();polling.Clear();}return;}for(int i=Math.Min(256,polling.Count);i>0;i--){var s=polling.Dequeue();LampState known;if(!lamps.TryGetValue(s.Lamp.At,out known)||known!=s)continue;if(Poll(s,now)&&(now<=s.Used||now-s.Used<72000))polling.Enqueue(s);else lamps.Remove(s.Lamp.At);}
  }
  // ---- fires near a place
  private readonly List<RoomDevice> fires=new List<RoomDevice>();
  /// <summary>Degrees a burning fire adds close to it. Walls keep it away: it has to be in the same room, or both outside.</summary>
  public double FireNear(int x,int y,int z)
  {
   if(full==null)return 0;fires.Clear();for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++)full.Burning((x>>4)+a,(z>>4)+b,fires);double best=0;var here=RoomAt(x,y,z);foreach(var f in fires){double dx=f.X-x,dy=f.Y-y,dz=f.Z-z,d=Math.Sqrt(dx*dx+dy*dy+dz*dz);if(d>=6)continue;var g=RoomAt(f.X,f.Y,f.Z);if((g!=null&&g.Room.Usable||here!=null&&here.Room.Usable)&&g!=here)continue;best=Math.Max(best,(f.Kind==CellDevice.Forge?20:f.Kind==CellDevice.Generator?4:16)*(1-Math.Max(0,d-1.5)/4.5));}return best;
  }
  // ---- players
  public Body BodyOf(string id){Body b;if(!state.Bodies.TryGetValue(id,out b)){if(state.Bodies.Count>=4096)state.Bodies.Clear();state.Bodies[id]=b=new Body();}stateDirty=true;return b;}
  // ---- storage
  private void KeepWarmth(){var kept=rooms.Where(g=>g.Room.Usable).Select(g=>new ClimateState.Warmth{At=g.Room.Seed,Temperature=Math.Max(-100,Math.Min(100,g.Temperature)),World=season()==null?0:season().WorldTime}).ToArray();state.Rooms.Clear();state.Rooms.AddRange(kept);}
  private void Recall(Greenhouse g,ulong now){for(int i=state.Rooms.Count-1;i>=0;i--){var r=state.Rooms[i];if(!g.Room.Contains(r.At.X,r.At.Y,r.At.Z))continue;if(r.World>0&&now>=r.World&&now-r.World<=6000)g.Restore(r.Temperature,r.World);state.Rooms.RemoveAt(i);return;}}
  /// <summary>State as bytes for the disk, or null if nothing has changed. final: with the temperature of the rooms at the end of the server.</summary>
  public byte[] TakeChanges(bool final=false){if(rooms.Any(g=>g.Room.Usable)&&(final||stateDirty)){KeepWarmth();stateDirty=true;}if(!stateDirty)return null;stateDirty=false;return state.Snapshot();}
  public void Write(byte[] bytes){store.SaveState(bytes);}public void NotWritten(){stateDirty=true;}
 }
}
