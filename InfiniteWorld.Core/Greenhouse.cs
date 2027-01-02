using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 public enum CellDevice:byte{None,Heater,Cooler,Fan,Campfire,Forge,Door,Generator,Pipe,InsulatedPipe,Pump,Valve,Radiator,Boiler,Exchanger,Duct,Outlet,Thermostat,/// <summary>Irrigation: a network of its own, never connected with the one for heating.</summary>
  WaterPipe,WaterValve,WaterPump,WaterTank,WaterTankLarge,RainCollector,Sprinkler,WaterIntake}
 public enum CellHull:byte{Solid,Glass,Earth,/// <summary>Pipes and ducts. They close the hole they go through and cost little heat.</summary>
  Fixture}
 /// <summary>One block as the climate sees it. Blocked: faces that no air passes, in the order of the game (top 1, bottom 2, north 4, west 8, south 16, east 32).</summary>
 public struct ClimateCell{public byte Blocked;public CellHull Hull;public CellDevice Device;public const byte All=63;public ClimateCell(byte blocked,CellHull hull=CellHull.Solid,CellDevice device=CellDevice.None){Blocked=blocked;Hull=hull;Device=device;}}
 public interface IClimateBlocks
 {
  /// <summary>False if the blocks there are not loaded.</summary>
  bool Loaded(int x,int z);ClimateCell Cell(int x,int y,int z);/// <summary>Height of the highest block that is not air.</summary>
  int Top(int x,int z);
 }
 public enum RoomState:byte{Closed,Leaking,Open,TooLarge,Unloaded}
 public struct RoomDevice{public int X,Y,Z;public CellDevice Kind;/// <summary>Doors: open when the room was looked at.</summary>
  public bool Open;}
 /// <summary>Result of one look at a room: its cells, hull and devices. Never changes afterwards.</summary>
 public sealed class Room
 {
  public const int MaximumCells=6144,MaximumSpan=40;
  public RoomState State;public int Cells,Openings,Earth,Solid,Glass,Fixtures,Sunlit;public int MinX,MinY,MinZ,MaxX,MaxY,MaxZ;public PlantSpot? Opening;public PlantSpot Seed;public readonly List<RoomDevice> Devices=new List<RoomDevice>();private HashSet<PlantSpot> cells;
  /// <summary>Air may pass through a few openings such as a doorway. More than that is a roofed place, not a room.</summary>
  public int Allowed{get{return 2+(Earth+Solid+Glass)/40;}}
  public bool Usable{get{return State==RoomState.Closed||State==RoomState.Leaking;}}public bool Contains(int x,int y,int z){return cells!=null&&x>=MinX&&x<=MaxX&&z>=MinZ&&z<=MaxZ&&y>=MinY&&y<=MaxY&&cells.Contains(new PlantSpot(x,y,z));}
  /// <summary>True if a change of this block can matter for the room.</summary>
  public bool Near(int x,int y,int z){return x>=MinX-1&&x<=MaxX+1&&z>=MinZ-1&&z<=MaxZ+1&&y>=MinY-1;}
  internal void Take(HashSet<PlantSpot> found){cells=found;}
  /// <summary>The whole look at once, for tests and tools. The server uses RoomSurvey in small steps.</summary>
  public static Room Survey(IClimateBlocks world,int x,int y,int z){var s=new RoomSurvey(x,y,z);while(!s.Step(world,1024)){}return s.Room;}
 }
 /// <summary>Follows the air from one cell, in steps of a bounded size. Bounded in cells and span as well, so that a look at the open country costs little.</summary>
 public sealed class RoomSurvey
 {
  private static readonly int[] dx={0,0,0,-1,0,1},dy={1,-1,0,0,0,0},dz={0,0,1,0,-1,0};private static readonly byte[] face={1,2,4,8,16,32},back={2,1,16,32,4,8};
  private readonly Dictionary<PlantSpot,int> tops=new Dictionary<PlantSpot,int>();private readonly HashSet<PlantSpot> seen=new HashSet<PlantSpot>(),doors=new HashSet<PlantSpot>();private readonly Queue<PlantSpot> open=new Queue<PlantSpot>();private bool started;
  public readonly Room Room;public RoomSurvey(int x,int y,int z){Room=new Room{Seed=new PlantSpot(x,y,z),MinX=x,MaxX=x,MinY=y,MaxY=y,MinZ=z,MaxZ=z};seen.Add(Room.Seed);open.Enqueue(Room.Seed);}
  /// <summary>Lowest height of a column that is outside: nothing above it closes the column against the sky.</summary>
  private int Sky(IClimateBlocks world,int x,int z){int t;var key=new PlantSpot(x,0,z);if(tops.TryGetValue(key,out t))return t;t=world.Top(x,z);while(t>0){int b=world.Cell(x,t,z).Blocked&3;if(b!=0){if((b&1)!=0)t++;break;}t--;}tops[key]=t;return t;}
  private bool End(RoomState state){Room.State=state;Room.Take(seen);return true;}
  /// <summary>True when the result is final.</summary>
  public bool Step(IClimateBlocks world,int budget)
  {
   var r=Room;if(!started){started=true;var s=r.Seed;if(!world.Loaded(s.X,s.Z))return End(RoomState.Unloaded);if(s.Y>=Sky(world,s.X,s.Z)){r.Opening=s;r.Openings=1;return End(RoomState.Open);}}
   for(;open.Count>0&&budget>0;budget--)
   {
    var c=open.Dequeue();var here=world.Cell(c.X,c.Y,c.Z);r.Cells++;r.MinX=Math.Min(r.MinX,c.X);r.MaxX=Math.Max(r.MaxX,c.X);r.MinY=Math.Min(r.MinY,c.Y);r.MaxY=Math.Max(r.MaxY,c.Y);r.MinZ=Math.Min(r.MinZ,c.Z);r.MaxZ=Math.Max(r.MaxZ,c.Z);
    if(r.Cells>Room.MaximumCells||r.MaxX-r.MinX>Room.MaximumSpan||r.MaxZ-r.MinZ>Room.MaximumSpan)return End(RoomState.TooLarge);if(here.Device!=CellDevice.None)r.Devices.Add(new RoomDevice{X=c.X,Y=c.Y,Z=c.Z,Kind=here.Device,Open=here.Device==CellDevice.Door});
    for(int f=0;f<6;f++)
    {
     int nx=c.X+dx[f],ny=c.Y+dy[f],nz=c.Z+dz[f];if(ny<1||ny>254)continue;var n=new PlantSpot(nx,ny,nz);if(seen.Contains(n))continue;if(!world.Loaded(nx,nz))return End(RoomState.Unloaded);
     if((here.Blocked&face[f])!=0){Wall(world,here,f,c);continue;}var next=world.Cell(nx,ny,nz);if((next.Blocked&back[f])!=0){Wall(world,next,f,n);continue;}
     if(ny>=Sky(world,nx,nz)){r.Openings++;if(!r.Opening.HasValue)r.Opening=n;if(r.Openings>512)return End(RoomState.Open);continue;}seen.Add(n);open.Enqueue(n);
    }
   }
   if(open.Count>0)return false;return End(r.Openings==0?RoomState.Closed:r.Openings<=r.Allowed?RoomState.Leaking:RoomState.Open);
  }
  private void Wall(IClimateBlocks world,ClimateCell cell,int f,PlantSpot wall){var hull=cell.Hull;if(cell.Device==CellDevice.Door&&doors.Add(wall))Room.Devices.Add(new RoomDevice{X=wall.X,Y=wall.Y,Z=wall.Z,Kind=CellDevice.Door});if(hull==CellHull.Earth)Room.Earth++;else if(hull==CellHull.Fixture)Room.Fixtures++;else if(hull==CellHull.Glass){Room.Glass++;if(f==0&&wall.Y>=Sky(world,wall.X,wall.Z)-1)Room.Sunlit++;}else Room.Solid++;}
 }
 /// <summary>What the devices of a room do at the moment. Counted with power, or with fire for stoves.</summary>
 public struct RoomPower
 {
  public int Heaters,HeatersOn,Coolers,CoolersOn,Fans,FansOn;public double Fire;
  /// <summary>Networks and thermostats are in use. Net values: what pipes and ducts can bring into this room now, in watts, and fresh air in watts per degree.</summary>
  public bool Managed;public int Radiators,Outlets;public double NetHeat,NetCool,NetAir;/// <summary>Temperature set at a thermostat, or 0 for none.</summary>
  public double Target;
 }
 /// <summary>
 /// Heat balance of a room: loss through the hull and openings, sun through glass, and devices with limited output and a thermostat. A large or badly
 /// closed room therefore needs more heaters, and no heater warms an unlimited space.
 /// </summary>
 public static class RoomClimate
 {
  public const double HeatTo=20,CoolTo=26,Heater=3600,Cooler=3600,Campfire=900,Forge=1400,Generator=500,FanFlow=40,Reach=10,Fade=12,/// <summary>An open fire has no thermostat. Above this temperature it adds nothing any more.</summary>
   FireTo=35;
  public static double Loss(Room r){return Math.Max(10,r.Solid*.6+r.Glass*1.2+r.Earth*.2+r.Fixtures*.1+r.Openings*12);}
  /// <summary>Temperature the room reaches, without devices (free) and with them.</summary>
  public static double Settled(Room r,RoomPower p,double outside,double hour,out double free){return Settled(r,p,outside,hour,null,out free);}
  /// <summary>calling: a thermostat has switched the heat on (true) or off (false) at this moment; null for the mean over a longer time.</summary>
  public static double Settled(Room r,RoomPower p,double outside,double hour,bool? calling,out double free)
  {
   double loss=Loss(r),sun=r.Sunlit*22*SeasonClimate.Sun(hour),heatTo=p.Target>0?p.Target:HeatTo,coolTo=p.Target>0?p.Target+1:CoolTo,flow=p.FansOn*FanFlow+p.NetAir;free=outside+sun/loss;if(free>coolTo&&outside<free&&flow>0)free=Math.Max(Math.Min(free,coolTo),outside+sun/(loss+flow));
   double heat=p.HeatersOn*Heater+p.NetHeat,cool=p.CoolersOn*Cooler+p.NetCool,t=free;if(!p.Managed){heat+=p.Fire;}else if(p.Fire>0&&t<FireTo)t=Math.Min(FireTo,t+p.Fire/loss);
   if(calling==true)heatTo+=1;else if(calling==false)heat=0;if(t<heatTo)t=Math.Min(heatTo,t+heat/loss);if(t>coolTo)t=Math.Max(coolTo,t-cool/loss);return t;
  }
  /// <summary>World hours until the difference to the settled temperature has fallen to a third.</summary>
  public static double Inertia(Room r){return Math.Max(.2,Math.Min(3,r.Cells*.9/Loss(r)));}
  /// <summary>Share of the work of the devices that arrives at a place: full nearby, none far away. Fans carry it further.</summary>
  public static double Arrives(Room r,RoomPower p,CellDevice[] kinds,int x,int y,int z){double best=double.MaxValue;foreach(var d in r.Devices)if(Array.IndexOf(kinds,d.Kind)>=0){double a=d.X-x,b=d.Y-y,c=d.Z-z;best=Math.Min(best,Math.Sqrt(a*a+b*b+c*c));}if(best==double.MaxValue)return 0;double reach=Reach+6*Math.Min(2,p.FansOn+(p.NetAir>0?1:0));return Math.Max(0,Math.Min(1,1-(best-reach)/Fade));}
  public static readonly CellDevice[] Warm={CellDevice.Heater,CellDevice.Campfire,CellDevice.Forge,CellDevice.Generator,CellDevice.Radiator,CellDevice.Outlet},Chill={CellDevice.Cooler,CellDevice.Outlet};
 }
 /// <summary>A room that plants or devices depend on, with its temperature and a short history of its power supply.</summary>
 public sealed class Greenhouse
 {
  public const int History=64;public readonly int Id;public Room Room;public bool Dirty;public ulong LastUsed;public double Temperature,Outside;public SeasonBiome Biome;public double Altitude;public RoomPower Power;private ulong updated;private readonly List<KeyValuePair<ulong,RoomPower>> past=new List<KeyValuePair<ulong,RoomPower>>();
  public Greenhouse(int id,Room room,SeasonBiome biome){Id=id;Room=room;Biome=biome;Altitude=room.MinY;}
  /// <summary>After a change of blocks. History and temperature stay; they belong to the place.</summary>
  public void Renew(Room room){Room=room;Dirty=false;Altitude=room.MinY;}
  private static bool Same(RoomPower a,RoomPower b){return a.HeatersOn==b.HeatersOn&&a.CoolersOn==b.CoolersOn&&a.FansOn==b.FansOn&&Math.Abs(a.Fire-b.Fire)<100&&a.Managed==b.Managed&&a.Target==b.Target&&Near(a.NetHeat,b.NetHeat)&&Near(a.NetCool,b.NetCool)&&Near(a.NetAir,b.NetAir);}
  private static bool Near(double a,double b){return (a>0)==(b>0)&&Math.Abs(a-b)<=150+.1*Math.Max(a,b);}
  /// <summary>The thermostat has switched the heat on. It switches off half a degree above the target and on again one degree below.</summary>
  public bool Calling{get;private set;}
  /// <summary>Goes on with a temperature from before the start of the server.</summary>
  public void Restore(double temperature,ulong world){Temperature=temperature;updated=world;}
  public void Update(SeasonRecord s,ulong world,RoomPower power)
  {
   Power=power;if(past.Count==0||!Same(past[past.Count-1].Value,power)){if(past.Count>=History)past.RemoveAt(0);past.Add(new KeyValuePair<ulong,RoomPower>(world,power));}
   Outside=FarmClimate.Outside(s,Biome,Altitude,world);if(Room==null||!Room.Usable){Temperature=Outside;updated=world;return;}
   double free,hour=world%24000/1000.0;if(updated==0||world<updated||world-updated>12000){Calling=false;Temperature=RoomClimate.Settled(Room,power,Outside,hour,null,out free);updated=world;return;}
   // A thermostat has to be able to switch in between, also after a longer pause of the server.
   double left=world-updated,inertia=RoomClimate.Inertia(Room);if(!(power.Target>0))Calling=false;do
   {
    double step=power.Target>0?Math.Min(left,Math.Max(20,left/300)):left;left-=step;bool? calling=null;if(power.Target>0){if(Temperature<=power.Target-1)Calling=true;else if(Temperature>=power.Target+.5)Calling=false;calling=Calling;}
    double t=RoomClimate.Settled(Room,power,Outside,hour,calling,out free);Temperature=t+(Temperature-t)*Math.Exp(step/-1000.0/inertia);
   }while(left>0);updated=world;
  }
  public RoomPower PowerAt(ulong world){for(int i=past.Count-1;i>0;i--)if(past[i].Key<=world)return past[i].Value;return past.Count>0?past[0].Value:Power;}
  /// <summary>Temperature at one place. Now: with the inertia of the room. Another time: as the room settles with the power it had then.</summary>
  public double At(SeasonRecord s,ulong world,int x,int y,int z)
  {
   var p=PowerAt(world);double free,outside=FarmClimate.Outside(s,Biome,Altitude,world),t=RoomClimate.Settled(Room,p,outside,world%24000/1000.0,out free);if(updated!=0&&(world>=updated?world-updated:updated-world)<=1000)t=Temperature;
   if(t>free+.01)return free+(t-free)*RoomClimate.Arrives(Room,p,RoomClimate.Warm,x,y,z);if(t<free-.01&&(p.CoolersOn>0||p.NetCool>0))return free+(t-free)*RoomClimate.Arrives(Room,p,RoomClimate.Chill,x,y,z);return t;
  }
  /// <summary>Why a plant in this room does not grow, as something the player can act on.</summary>
  public GrowthCause Explain(Growth g)
  {
   if(g.Cause==GrowthCause.Cold||g.Cause==GrowthCause.Frost)return Power.Heaters==0&&Power.Fire<=0&&Power.Radiators+Power.Outlets==0?GrowthCause.NoHeating:Power.HeatersOn<Power.Heaters?GrowthCause.NoPower:g.Cause;
   if(g.Cause==GrowthCause.Heat)return Power.Coolers==0&&Power.Fans==0&&Power.Outlets==0?GrowthCause.NoCooling:Power.CoolersOn<Power.Coolers||Power.FansOn<Power.Fans?GrowthCause.NoPower:g.Cause;return g.Cause;
  }
 }
}
