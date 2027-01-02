using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>One block as a part of a pipe or duct network. Ports: faces where another part can be connected, in the bits of ClimateCell.</summary>
 public struct NetPart{public CellDevice Kind;public byte Ports;/// <summary>Half destroyed: the pipe leaks until it is repaired.</summary>
  public bool Damaged;/// <summary>Another block of a device that is larger than one block. Pipes can be connected there; it counts only once.</summary>
  public bool Child;}
 /// <summary>What lamps, networks and bodies need from the game beyond farming. Main thread only.</summary>
 public interface IClimateWorld:IFarmWorld
 {
  /// <summary>Kind None if the block belongs to no network.</summary>
  NetPart Part(int x,int y,int z);
  /// <summary>Plant lamps of one chunk, or null if it is not loaded.</summary>
  IList<Lamp> Lamps(int chunkX,int chunkZ);
  /// <summary>Has power and is switched on. Present is false if the lamp is gone for certain.</summary>
  bool Shining(Lamp lamp,out bool present);
  /// <summary>Light of the sky in this block, 0 to 15, without the time of day; below 0 while it is not known.</summary>
  int Sky(int x,int y,int z);
  /// <summary>Campfires, forges and generators of one chunk that burn now.</summary>
  void Burning(int chunkX,int chunkZ,List<RoomDevice> found);
  /// <summary>Seconds a fire or generator still burns with its fuel, 0 without, below 0 if unknown.</summary>
  double Fuel(RoomDevice device);
 }
 /// <summary>
 /// Follows connected parts block by block. The one graph below heating pipes, air ducts and water pipes; what counts as a part, and where the way
 /// ends, is said by the network. Two parts are connected if they touch and both have a port on the common face.
 /// </summary>
 public struct PipeWalk
 {
  public bool TooLarge;/// <summary>First pipe end without a neighbour; first place whose chunk is not loaded.</summary>
  public PlantSpot? Open,Missing;private static readonly int[] dx={0,0,0,-1,0,1},dy={1,-1,0,0,0,0},dz={0,0,1,0,-1,0},back={1,0,4,5,2,3};
  public static PlantSpot Beside(PlantSpot p,int f){return new PlantSpot(p.X+dx[f],p.Y+dy[f],p.Z+dz[f]);}
  /// <summary>visit: called once for every part; false ends the way there. pipe: parts that must not end in the open.</summary>
  public static PipeWalk Follow(IClimateWorld world,PlantSpot seed,int maximum,HashSet<PlantSpot> parts,Func<CellDevice,bool> member,Func<CellDevice,bool> pipe,Func<PlantSpot,NetPart,bool> visit)
  {
   var w=new PipeWalk();var open=new Queue<KeyValuePair<PlantSpot,NetPart>>();parts.Add(seed);open.Enqueue(new KeyValuePair<PlantSpot,NetPart>(seed,world.Part(seed.X,seed.Y,seed.Z)));
   while(open.Count>0)
   {
    var e=open.Dequeue();var p=e.Key;var part=e.Value;if(parts.Count>maximum){w.TooLarge=true;break;}if(!visit(p,part))continue;
    for(int f=0;f<6;f++)
    {
     if((part.Ports&(1<<f))==0)continue;var q=Beside(p,f);if(!world.Loaded(q.X,q.Z)){if(!w.Missing.HasValue)w.Missing=q;continue;}var next=world.Part(q.X,q.Y,q.Z);
     if(!member(next.Kind)||(next.Ports&(1<<back[f]))==0){if(pipe(part.Kind)&&!w.Open.HasValue)w.Open=q;continue;}if(parts.Add(q))open.Enqueue(new KeyValuePair<PlantSpot,NetPart>(q,next));
    }
   }
   return w;
  }
 }
 public enum NetFault:byte{None,NoConsumer,OpenEnd,Damaged,ValveClosed,NoSource,SourceOff,NoPump,PumpOff,TooLarge,Partial,/// <summary>Irrigation: no water left.</summary>
  Empty}
 /// <summary>
 /// Parts that are really connected: pipes with boilers, pumps, valves and radiators, or ducts with fans, heaters, coolers and outlets. Two parts are
 /// connected if they touch and both have a port on the common face. Water only flows in a closed network: a pipe that ends in the open leaks.
 /// One pipe carries the warm and the returning water.
 /// </summary>
 public sealed class HeatNetwork
 {
  public const int MaximumParts=1024;
  /// <summary>Watts: output of an electric boiler, of an exchanger at a campfire, forge and generator, flow of one pump or duct fan, output of a radiator and an outlet.</summary>
  public const double Boiler=9000,AtCampfire=2500,AtForge=5000,AtGenerator=3000,Pump=12000,DuctFan=5400,Radiator=2400,Outlet=2700;
  /// <summary>Heat lost by one block of pipe at 20 °C around it; under the open sky. Sheltered below a roof or ground less than half of it.</summary>
  public const double PipeLoss=14,InsulatedLoss=3,DuctLoss=9,Sheltered=.4,WaterHeat=55,AirHeat=35;
  public int Id;public bool Air,Dirty;public readonly HashSet<PlantSpot> Parts=new HashSet<PlantSpot>();public readonly List<PlantSpot> Boilers=new List<PlantSpot>(),Pumps=new List<PlantSpot>(),Valves=new List<PlantSpot>(),Shut=new List<PlantSpot>(),Ends=new List<PlantSpot>(),Coolers=new List<PlantSpot>(),Intakes=new List<PlantSpot>();
  /// <summary>Fires beside an exchanger.</summary>
  public readonly List<RoomDevice> Fires=new List<RoomDevice>();public int Exchangers,Pipes,Insulated;public double Exposed,ExposedInsulated;public PlantSpot? Open,Broken,Missing;public PlantSpot Seed;public bool TooLarge;
  // State at the last calculation.
  public NetFault Fault;public int SourcesOn,Sources,PumpsOn;public double Supply,Flow,Loss,Available,Wanted,Delivered,CoolAvailable,CoolDelivered,Fuel=-1;public bool Working{get{return Fault==NetFault.None;}}
  public int Watts{get;internal set;}
  public static bool IsAir(CellDevice d){return d==CellDevice.Duct||d==CellDevice.Outlet;}public static bool IsWater(CellDevice d){return d>=CellDevice.Pipe&&d<=CellDevice.Exchanger;}
  /// <summary>Heaters, coolers and fans join a duct that touches them, but never each other.</summary>
  public static bool Blower(CellDevice d){return d==CellDevice.Heater||d==CellDevice.Cooler||d==CellDevice.Fan;}
  public static IEnumerable<PlantSpot> Around(PlantSpot p){for(int f=0;f<6;f++)yield return PipeWalk.Beside(p,f);}
  /// <summary>Follows the connections from one part. Null if nothing is there. shut: closed valves.</summary>
  public static HeatNetwork Follow(IClimateWorld world,PlantSpot seed,Func<PlantSpot,bool> shut)
  {
   if(!world.Loaded(seed.X,seed.Z))return null;var first=world.Part(seed.X,seed.Y,seed.Z);bool air=IsAir(first.Kind);if(!air&&!IsWater(first.Kind))return null;var n=new HeatNetwork{Air=air,Seed=seed};
   var w=PipeWalk.Follow(world,seed,MaximumParts,n.Parts,k=>air?IsAir(k)||Blower(k):IsWater(k),k=>k==CellDevice.Pipe||k==CellDevice.InsulatedPipe,(p,part)=>{bool closed=part.Kind==CellDevice.Valve&&shut(p);n.Count(world,p,part,closed);return !(closed||air&&Blower(part.Kind));});
   n.TooLarge=w.TooLarge;n.Open=w.Open;if(!n.Missing.HasValue)n.Missing=w.Missing;
   return n;
  }
  private void Count(IClimateWorld world,PlantSpot p,NetPart part,bool closed)
  {
   switch(part.Kind)
   {
    case CellDevice.Pipe:case CellDevice.InsulatedPipe:case CellDevice.Duct:double share=world.Top(p.X,p.Z)<=p.Y?1:Sheltered;if(part.Kind==CellDevice.InsulatedPipe){Insulated++;ExposedInsulated+=share;}else{Pipes++;Exposed+=share;}break;
    case CellDevice.Boiler:case CellDevice.Heater:Boilers.Add(p);break;case CellDevice.Cooler:Coolers.Add(p);break;case CellDevice.Pump:case CellDevice.Fan:Pumps.Add(p);break;case CellDevice.Valve:(closed?Shut:Valves).Add(p);break;
    case CellDevice.Radiator:Ends.Add(p);break;case CellDevice.Outlet:if(world.Top(p.X,p.Z)<=p.Y)Intakes.Add(p);else Ends.Add(p);break;
    case CellDevice.Exchanger:Exchangers++;foreach(var q in Around(p)){if(!world.Loaded(q.X,q.Z)){if(!Missing.HasValue)Missing=q;continue;}var d=world.Cell(q.X,q.Y,q.Z).Device;if((d==CellDevice.Campfire||d==CellDevice.Forge||d==CellDevice.Generator)&&!Fires.Any(f=>f.X==q.X&&f.Y==q.Y&&f.Z==q.Z))Fires.Add(new RoomDevice{X=q.X,Y=q.Y,Z=q.Z,Kind=d});}break;
   }
   if(part.Damaged&&!Broken.HasValue)Broken=p;
  }
  /// <summary>Power of sources and pumps at this moment, and what reaches the radiators after the losses. claimed: fires that already heat another network.</summary>
  public void Measure(IClimateWorld world,double outside,HashSet<PlantSpot> claimed)
  {
   Sources=Boilers.Count+Fires.Count+Coolers.Count;SourcesOn=0;PumpsOn=0;Supply=0;Watts=0;Fuel=-1;bool present;double cool=0;Func<PlantSpot,CellDevice,bool> on=(p,k)=>world.Running(new RoomDevice{X=p.X,Y=p.Y,Z=p.Z,Kind=k},out present)&&present;
   foreach(var b in Boilers)if(on(b,Air?CellDevice.Heater:CellDevice.Boiler)){SourcesOn++;Supply+=Air?RoomClimate.Heater:Boiler;Watts+=Air?15:30;}foreach(var c in Coolers)if(on(c,CellDevice.Cooler)){SourcesOn++;cool+=RoomClimate.Cooler;Watts+=20;}
   foreach(var f in Fires){var at=new PlantSpot(f.X,f.Y,f.Z);if(!world.Running(f,out present)||!present||!claimed.Add(at))continue;SourcesOn++;Supply+=f.Kind==CellDevice.Forge?AtForge:f.Kind==CellDevice.Generator?AtGenerator:AtCampfire;Fuel=Math.Max(Fuel,world.Fuel(f));}
   foreach(var p in Pumps)if(on(p,Air?CellDevice.Fan:CellDevice.Pump)){PumpsOn++;Watts+=5;}Flow=PumpsOn*(Air?DuctFan:Pump);double carried=Math.Min(Supply,Flow);
   double scale=Air?Math.Max(0,(AirHeat-outside)/(AirHeat-20)):Math.Max(0,(WaterHeat-outside)/(WaterHeat-20));Loss=carried<=0?0:Math.Min(carried,Math.Min(4,scale)*(Exposed*(Air?DuctLoss:PipeLoss)+ExposedInsulated*InsulatedLoss));
   Fault=TooLarge?NetFault.TooLarge:Broken.HasValue&&!Air?NetFault.Damaged:Open.HasValue&&!Air?NetFault.OpenEnd:Missing.HasValue?NetFault.Partial:Ends.Count==0?(Shut.Count>0?NetFault.ValveClosed:NetFault.NoConsumer):Sources==0&&!(Air&&Intakes.Count>0)?(Shut.Count>0?NetFault.ValveClosed:NetFault.NoSource):Pumps.Count==0?NetFault.NoPump:PumpsOn==0?NetFault.PumpOff:SourcesOn==0&&!(Air&&Intakes.Count>0)?NetFault.SourceOff:NetFault.None;
   Available=Working?Math.Max(0,carried-Loss):0;CoolAvailable=Working?Math.Max(0,Math.Min(cool,Flow)-Pipes*2):0;Wanted=Delivered=CoolDelivered=0;
  }
 }
}
