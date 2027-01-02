using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Blocks of the game as plants, walls and devices. Which faces let air pass is taken from the rule of the game for flowing water: a house that
 /// holds water back holds warm air as well. Doors count as closed or open as they stand.
 /// </summary>
 public static class FarmBlocks
 {
  private sealed class Info{public PlantKind Plant;public CellHull Hull;public CellDevice Device;public bool Door,Ground;public LampType Lamp;public byte Ports;public PlantProfile Profile;}
  private static Info[] known;private static Block[] source;
  private static Info Of(Block b)
  {
   var list=Block.list;if(!ReferenceEquals(source,list)||known==null||known.Length!=list.Length){source=list;known=new Info[list.Length];}int id=b.blockID;if(id<0||id>=known.Length)return new Info();var i=known[id];if(i!=null)return i;i=new Info();string name=b.GetBlockName()??"",tag;var values=b.Properties==null?null:b.Properties.Values;
   var growing=b as BlockPlantGrowing;if(growing!=null&&!growing.isPlantGrowingRandom&&!growing.nextPlant.isair){tag=null;if(values!=null)values.TryGetValue("IWE_Plant",out tag);i.Plant=FarmClimate.Kind(name,tag);string frost=null,crop=null;if(values!=null){values.TryGetValue("IWE_Frost",out frost);values.TryGetValue("IWE_Crop",out crop);}i.Profile=PlantProfile.Of(name,i.Plant,crop,frost);}
   CellDevice device;if(values!=null&&values.TryGetValue("IWE_Climate",out tag)&&Enum.TryParse(tag,true,out device)&&Enum.IsDefined(typeof(CellDevice),device))i.Device=device;else if(b is BlockGenerator)i.Device=CellDevice.Generator;else if(b is BlockForge)i.Device=CellDevice.Forge;else if(b is BlockCampfire)i.Device=CellDevice.Campfire;
   if(b is BlockPoweredLight){tag=null;if(values!=null)values.TryGetValue("IWE_Light",out tag);i.Lamp=LampType.Of(name,tag);}i.Ports=Touches(b,i.Device);
   var composite=b as BlockCompositeTileEntity;i.Door=composite!=null&&composite.CompositeData!=null&&composite.CompositeData.HasFeature<TEFeatureDoor>()||b is BlockPoweredDoor;i.Ground=b.shape!=null&&b.shape.IsTerrain();
   var material=b.blockMaterial;string m=material==null||material.id==null?"":material.id;i.Hull=i.Ground?CellHull.Earth:m.IndexOf("glass",StringComparison.OrdinalIgnoreCase)>=0?CellHull.Glass:CellHull.Solid;known[id]=i;return i;
  }
  /// <summary>
  /// Faces at which a pipe, duct or outlet can be connected: exactly those its model reaches with an opening in the middle. So two pipes that look
  /// connected are connected. All other devices have a port on every side.
  /// </summary>
  private static byte Touches(Block b,CellDevice device)
  {
   var shape=b.shape as BlockShapeNew;if(shape==null||shape.visualMeshes==null||!(Piping(device)||device==CellDevice.Outlet))return 63;int ports=0;
   for(int f=0;f<6;f++){var d=BlockFaceFlags.OffsetForFace((BlockFace)f);Vector3 low=Vector3.one*9,high=Vector3.one*-9;int n=0;foreach(var mesh in shape.visualMeshes)if(mesh!=null&&mesh.Vertices!=null)foreach(var v in mesh.Vertices){if(Vector3.Dot(v-Vector3.one*.5f,d)<.47f)continue;low=Vector3.Min(low,v);high=Vector3.Max(high,v);n++;}
    if(n<3)continue;var size=high-low;var middle=(high+low)*.5f-Vector3.one*.5f;bool good=true;for(int a=0;a<3;a++)if(Math.Abs(d[a])<.5f)good&=size[a]>.3f&&Math.Abs(middle[a])<.15f;if(good)ports|=1<<f;}
   return (byte)(ports==0?63:ports);
  }
  public static bool Piping(CellDevice d){return d==CellDevice.Pipe||d==CellDevice.InsulatedPipe||d==CellDevice.Duct||d==CellDevice.WaterPipe;}
  private static byte Turned(Block b,BlockValue v,byte ports)
  {
   if(ports==63||v.rotation==0)return ports;var q=b.shape.GetRotation(v);int result=0;for(int f=0;f<6;f++)if((ports&(1<<f))!=0){var d=q*BlockFaceFlags.OffsetForFace((BlockFace)f);for(int t=0;t<6;t++)if(Vector3.Dot(d,BlockFaceFlags.OffsetForFace((BlockFace)t))>.99f)result|=1<<t;}return (byte)result;
  }
  /// <summary>A block as a part of a network. A pipe below half of its strength leaks.</summary>
  public static NetPart Part(BlockValue v)
  {
   if(v.isair||v.Block==null)return new NetPart();var i=Of(v.Block);if(v.ischild)return i.Device==CellDevice.WaterTankLarge||i.Device==CellDevice.RainCollector?new NetPart{Kind=i.Device,Ports=63,Child=true}:new NetPart();if(!(WaterNetwork.Member(i.Device)||HeatNetwork.IsAir(i.Device)||HeatNetwork.IsWater(i.Device)||HeatNetwork.Blower(i.Device)))return new NetPart();return new NetPart{Kind=i.Device,Ports=Turned(v.Block,v,i.Ports),Damaged=(Piping(i.Device)||i.Device==CellDevice.WaterTank||i.Device==CellDevice.WaterTankLarge)&&v.damage*2>=v.Block.MaxDamage};
  }
  private static Dictionary<int,PlantCourse> courses;private static Block[] coursesOf;
  /// <summary>Stage of a planted plant on its way to ripeness, also for the ripe plant. Null for everything else, wild plants included.</summary>
  public static PlantCourse Course(Block b)
  {
   if(b==null)return null;if(courses==null||!ReferenceEquals(coursesOf,Block.list)){coursesOf=Block.list;var all=new List<CourseStage>();foreach(var x in Block.list){var g=x as BlockPlantGrowing;if(g!=null&&!g.isPlantGrowingRandom&&!g.nextPlant.isair)all.Add(new CourseStage{Block=g.blockID,Next=g.nextPlant.type,Ticks=g.GetTickRate(),Placeable=g.CreativeMode==EnumCreativeMode.Player||g.CreativeMode==EnumCreativeMode.All||Plant(g)!=PlantKind.Free});}courses=PlantCourse.Map(all);}
   PlantCourse c;return courses.TryGetValue(b.blockID,out c)?c:null;
  }
  /// <summary>What the species needs, from the table or the properties of its block.</summary>
  public static PlantProfile Profile(int id){var b=id<0||id>=Block.list.Length?null:Block.list[id];return b==null?null:Of(b).Profile;}
  public static LampType Lamp(Block b){return b==null?null:Of(b).Lamp;}
  /// <summary>Side to which a lamp shines: away from the side it is fixed to.</summary>
  public static byte Direction(BlockValue v){var d=Rotation(v)*-BlockFaceFlags.OffsetForFace(v.Block.HandleFace);for(int t=0;t<6;t++)if(Vector3.Dot(d,BlockFaceFlags.OffsetForFace((BlockFace)t))>.7f)return (byte)t;return 1;}
  private static Quaternion Rotation(BlockValue v){return v.Block.shape==null?Quaternion.identity:v.Block.shape.GetRotation(v);}
  public static PlantKind Plant(Block b){return b==null?PlantKind.Free:Of(b).Plant;}public static CellDevice Device(Block b){return b==null?CellDevice.None:Of(b).Device;}public static bool Door(Block b){return b!=null&&Of(b).Door;}
  /// <summary>True for plants, which neither close a room nor heat it.</summary>
  public static bool Harmless(BlockValue v){return !v.isair&&v.Block is BlockPlant;}
  public static ClimateCell Cell(World world,Vector3i at,BlockValue v)
  {
   if(v.isair)return new ClimateCell();var b=v.Block;if(b==null)return new ClimateCell();var i=Of(b);if(i.Ground)return new ClimateCell(ClimateCell.All,CellHull.Earth);if(Piping(i.Device))return new ClimateCell(ClimateCell.All,CellHull.Fixture,i.Device);
   if(i.Door)return new ClimateCell(Open(world,at,v)?(byte)0:ClimateCell.All,i.Hull,CellDevice.Door);return new ClimateCell((byte)((int)v.rotatedWaterFlowMask&ClimateCell.All),i.Hull,v.ischild?CellDevice.None:i.Device);
  }
  public static bool Open(World world,Vector3i at,BlockValue v)
  {
   if(v.ischild){at=new Vector3i(at.x+v.parentx,at.y+v.parenty,at.z+v.parentz);v=world.GetBlock(at);}var te=world.GetTileEntity(at) as TileEntityComposite;if(te!=null){var door=te.GetFeature<TEFeatureDoor>();return door!=null&&door.IsOpen();}return v.Block is BlockPoweredDoor&&BlockPoweredDoor.IsDoorOpen(v.meta);
  }
 }
#if IWE_TERRAIN_SERVER
 /// <summary>
 /// Seasonal farming in the real game. The game schedules every growing plant as one stored moment. Only these moments are moved here: the plant
 /// grows through the function of the game itself, with its light, ground and space rules, or it waits. Nothing is removed, and with the rules
 /// switched off both functions are those of the game.
 /// </summary>
 public static class NativeFarming
 {
  private const ulong StartWait=100;public static bool Installed{get;private set;}
  public static void Install(Harmony harmony)
  {
   Installed=false;Seasons.ConnectFarm=null;Seasons.AskFarm=null;Seasons.Bodies=null;if(!RuntimeGuard.Enabled(GameCapability.Seasons)||!AdvancedWorldAdapter.Enabled)return;const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
   var schedule=typeof(BlockPlantGrowing).GetMethod("addScheduledTick",all,null,new[]{typeof(WorldBase),typeof(Vector3i)},null);var grow=typeof(BlockPlantGrowing).GetMethod("UpdateTick",all,null,new[]{typeof(WorldBase),typeof(Vector3i),typeof(BlockValue),typeof(bool),typeof(ulong),typeof(GameRandom)},null);var change=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});
   foreach(var m in new[]{schedule,grow,change})RuntimeGuard.RequirePatchTarget(m);var here=typeof(NativeFarming);
   harmony.Patch(schedule,prefix:new HarmonyMethod(here.GetMethod("Scheduling")));harmony.Patch(grow,prefix:new HarmonyMethod(here.GetMethod("Growing")),postfix:new HarmonyMethod(here.GetMethod("Grown")),finalizer:new HarmonyMethod(here.GetMethod("Ended")));harmony.Patch(change,postfix:new HarmonyMethod(here.GetMethod("Changed")));
   Seasons.ConnectFarm=f=>{var w=GameManager.Instance.World;if(w!=null&&w.DuskHour>w.DawnHour){f.Surroundings.Dawn=w.DawnHour;f.Surroundings.Dusk=w.DuskHour;}f.Profiles=FarmBlocks.Profile;f.Attach(new NativeFarmWorld());};Seasons.Bodies=NativeBodies.Update;Seasons.AskFarm=Ask;Installed=true;GameLog.Info("IWE_FARMING_ARMED growth=true greenhouses=true light=true networks=true bodies=true water=true");
  }
  private static World Server(WorldBase w){var world=w as World;return world==null||world.IsRemote()||GameManager.Instance.IsEditMode()?null:world;}
  private static ulong Now{get{return GameTimer.Instance.ticks;}}
  /// <summary>The game is about to schedule the next stage.</summary>
  public static bool Scheduling(BlockPlantGrowing __instance,WorldBase __0,Vector3i __1)
  {
   var farm=Seasons.Farm;if(farm==null)return true;
   try{var world=Server(__0);if(world==null)return true;var kind=FarmBlocks.Plant(__instance);if(kind==PlantKind.Free)return true;ulong? delay=farm.Schedule(__1.x,__1.y,__1.z,__instance.blockID,kind,__instance.GetTickRate(),Now,world.worldTime);if(!delay.HasValue)return true;world.GetWBT().AddScheduledBlockUpdate(__1,__instance.blockID,delay.Value);return false;}
   catch(Exception e)when(FaultPolicy.Handleable(e)){farm.Fault("farm-schedule",e);return true;}
  }
  /// <summary>The moment of a plant has come. __state: the plant was released by the rules, the game may now grow it.</summary>
  public static bool Growing(BlockPlantGrowing __instance,WorldBase __0,Vector3i __1,BlockValue __2,bool __3,ref ulong __4,ref bool __result,out bool __state)
  {
   __state=false;var farm=Seasons.Farm;if(__3||farm==null&&!Seasons.FarmPending)return true;
   try
   {
    var world=Server(__0);if(world==null||__2.ischild)return true;var kind=FarmBlocks.Plant(__instance);if(kind==PlantKind.Free)return true;ulong delay=StartWait;
    if(farm!=null){bool active=farm.Active;if(farm.Due(__1.x,__1.y,__1.z,__instance.blockID,kind,__instance.GetTickRate(),__4,Now,world.worldTime,out delay)){__state=active;if(active)__4=0;if(active&&farm.Surroundings.LightActive){lit=__instance;litLevel=__instance.lightLevelGrow;__instance.lightLevelGrow=0;}return true;}}
    world.GetWBT().AddScheduledBlockUpdate(__1,__instance.blockID,delay);__result=true;return false;
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){if(farm!=null)farm.Fault("farm-growth",e);return true;}
  }
  // The formula has already judged sun and lamps. The light rule of the game knows only the sun and would stop a plant below a lamp, so it rests for
  // this one call.
  private static BlockPlantGrowing lit;private static int litLevel;
  public static void Ended(){var b=lit;if(b==null)return;lit=null;b.lightLevelGrow=litLevel;}
  public static void Grown(BlockPlantGrowing __instance,WorldBase __0,Vector3i __1,bool __state)
  {
   var farm=Seasons.Farm;if(!__state||farm==null)return;try{farm.Done(__1.x,__1.y,__1.z,__0.GetBlock(__1).type,__instance.blockID);}catch(Exception e)when(FaultPolicy.Handleable(e)){farm.Fault("farm-stage",e);}
  }
  public static void Changed(List<BlockChangeInfo> __1)
  {
   var farm=Seasons.Farm;if(farm==null||__1==null)return;var climate=farm.Surroundings;if(farm.Plants==0&&farm.Rooms.Count==0&&!climate.NetworksActive&&!climate.LightActive&&!farm.Water.Stored)return;
   try{var world=GameManager.Instance.World;foreach(var c in __1){Vector3i at;if(c==null||!c.bChangeBlockValue&&!c.bChangeDamage||!c.blockValueRef.TryGetBlockPos(out at))continue;var v=world.GetBlock(at);if(c.bChangeDamage&&FarmBlocks.Part(v).Kind!=CellDevice.None){if(climate.NetworksActive)climate.Damaged(at.x,at.y,at.z);farm.Water.Damaged(at.x,at.y,at.z);}if(!c.bChangeBlockValue)continue;farm.Changed(at.x,at.y,at.z,v.type,!FarmBlocks.Harmless(v));}}
   catch(Exception e)when(FaultPolicy.Handleable(e)){farm.Fault("farm-change",e);}
  }
  private static FarmAnswer? Ask(int x,int y,int z)
  {
   var farm=Seasons.Farm;var world=GameManager.Instance.World;if(farm==null||world==null)return null;var at=new Vector3i(x,y,z);if(world.GetChunkFromWorldPos(at)==null)return null;var v=world.GetBlock(at);if(v.ischild){at=new Vector3i(x+v.parentx,y+v.parenty,z+v.parentz);v=world.GetBlock(at);}
   var b=v.isair?null:v.Block;var growing=b as BlockPlantGrowing;var course=FarmBlocks.Course(b);if(course==null&&!farm.Active&&!farm.Surroundings.Active)return null;double target=growing==null?0:growing.GetTickRate();var kind=FarmBlocks.Plant(b);var a=farm.Ask(at.x,at.y,at.z,v.type,kind,target,world.worldTime,Now);
   if(course!=null)
   {
    if(growing!=null&&!a.Tracked)a.Grown=Scheduled(world,at,v.type,target);else if(growing!=null&&!farm.Active)a.Grown=farm.Left(at.x,at.y,at.z,v.type,target,Now)??a.Grown;a.Total=course.Total(a.Grown);
    if(growing!=null&&(!farm.Active||kind==PlantKind.Free))a.Growth=new Growth(1,a.Outside,GrowthCause.None);if(growing!=null&&a.Growth.Source==LightSource.Game&&a.Growth.Factor>0&&!Bright(world,at,growing)){a.Growth.Factor=0;a.Growth.Cause=GrowthCause.Dark;}
   }
   a.Device=FarmBlocks.Device(b);if(a.Device==CellDevice.Thermostat)a.Target=farm.Surroundings.Target(new PlantSpot(at.x,at.y,at.z));else if(a.Device==CellDevice.Valve)a.DeviceOn=!farm.Surroundings.Shut(new PlantSpot(at.x,at.y,at.z));else if(a.Device==CellDevice.WaterValve)a.DeviceOn=!farm.Water.Shut(new PlantSpot(at.x,at.y,at.z));else if(a.Device==CellDevice.WaterIntake)a.DeviceOn=new NativeFarmWorld().Wet(at.x,at.y,at.z);else if(a.Device==CellDevice.RainCollector)a.DeviceOn=!farm.Water.Roofed(at.x,at.y+2,at.z);else if(WaterNetwork.Member(a.Device)&&a.Device!=CellDevice.WaterPump)a.Target=Math.Min(1000,farm.Water.Level(new PlantSpot(at.x,at.y,at.z))/10);else if(a.Device==CellDevice.Exchanger)a.DeviceOn=a.Network.HasValue&&a.Network.Value.Fuel>=0||Beside(at);else if(a.Device!=CellDevice.None&&!FarmBlocks.Piping(a.Device)){bool present;a.DeviceOn=new NativeFarmWorld().Running(new RoomDevice{X=at.x,Y=at.y,Z=at.z,Kind=a.Device},out present);}return a;
  }
  /// <summary>Progress of a plant that the game grows alone: what is left until the moment it has stored for the next stage.</summary>
  private static double Scheduled(World world,Vector3i at,int block,double target)
  {
   WorldBlockTickerEntry e;var t=world.GetWBT();lock(t.lockObject)if(!t.scheduledTicksDict.TryGetValue(WorldBlockTickerEntry.ToHashCode(at,block),out e)||e.blockID!=block||e.worldPos!=at)return 1;ulong now=Now;return target<=0||e.scheduledTime<=now?1:Math.Max(0,1-(e.scheduledTime-now)/target);
  }
  /// <summary>The light and space rule of the game for the next stage.</summary>
  private static bool Bright(World world,Vector3i at,BlockPlantGrowing g){var up=at+Vector3i.up;return world.ChunkCache.GetLight(up,Chunk.LIGHT_TYPE.SUN)>=g.lightLevelGrow&&(g.isPlantGrowingIfAnythingOnTop||world.GetBlock(up).isair);}
  private static bool Beside(Vector3i at){var w=new NativeFarmWorld();bool present;foreach(var q in HeatNetwork.Around(new PlantSpot(at.x,at.y,at.z))){var d=w.Cell(q.X,q.Y,q.Z).Device;if((d==CellDevice.Campfire||d==CellDevice.Forge||d==CellDevice.Generator)&&w.Running(new RoomDevice{X=q.X,Y=q.Y,Z=q.Z,Kind=d},out present))return true;}return false;}
 }
 /// <summary>Loaded blocks, biomes, power and fire of the running world.</summary>
 internal sealed class NativeFarmWorld:IWaterWorld
 {
  private Chunk last;private static World World{get{return GameManager.Instance.World;}}
  private Chunk At(int x,int z){int cx=x>>4,cz=z>>4;var c=last;if(c!=null&&c.X==cx&&c.Z==cz&&!c.InProgressUnloading)return c;return last=World.GetChunkSync(cx,cz) as Chunk;}
  public bool Loaded(int x,int z){last=null;var c=At(x,z);return c!=null&&!c.NeedsDecoration&&!c.InProgressUnloading;}
  public ClimateCell Cell(int x,int y,int z){var c=At(x,z);return c==null||y<0||y>255?new ClimateCell():FarmBlocks.Cell(World,new Vector3i(x,y,z),c.GetBlock(x&15,y,z&15));}
  /// <summary>Highest block that is a roof. Plants are none: corn is three blocks high and would otherwise take itself for its own roof.</summary>
  public int Top(int x,int z){var c=At(x,z);if(c==null)return 0;int y=c.GetHeight(x&15,z&15);for(int n=0;n<48&&y>0&&FarmBlocks.Harmless(c.GetBlock(x&15,y,z&15));n++)y--;return y;}
  /// <summary>Radiated and unknown country counts as wasteland: nothing may wait there forever.</summary>
  public bool Biome(int x,int z,out SeasonBiome b){var d=World.GetBiome(x,z);b=SeasonBiome.Forest;if(d==null)return false;if(!NativeWeather.Biome(d.m_BiomeType,out b))b=SeasonBiome.Wasteland;return true;}
  public bool Running(RoomDevice d,out bool present)
  {
   var at=new Vector3i(d.X,d.Y,d.Z);var chunk=World.GetChunkSync(d.X>>4,d.Z>>4) as Chunk;present=true;if(d.Kind==CellDevice.Door){if(chunk==null)return d.Open;var v=World.GetBlock(at);present=FarmBlocks.Door(v.Block);return present&&FarmBlocks.Open(World,at,v);}if(chunk!=null&&FarmBlocks.Device(World.GetBlock(at).Block)!=d.Kind){present=false;return false;}
   if(d.Kind==CellDevice.Campfire||d.Kind==CellDevice.Forge){var spot=new PlantSpot(d.X,d.Y,d.Z);if(chunk==null){// The game lets a fire burn on with its fuel when the chunk comes back.
     ulong until;return burning.TryGetValue(spot,out until)&&GameTimer.Instance.ticks<until;}
    var stove=World.GetTileEntity(at) as TileEntityWorkstation;if(stove==null||!stove.IsBurning){burning.Remove(spot);return false;}burning[spot]=GameTimer.Instance.ticks+(ulong)(Math.Max(0,Math.Min(1e6f,stove.BurnTotalTimeLeft))*20);return true;}
   if(d.Kind==CellDevice.Generator){var g=PowerManager.Instance.GetPowerItemByWorldPos(at) as PowerGenerator;return g!=null&&g.IsOn&&g.CurrentFuel>0;}
   // The power network of the game also runs where no chunk is loaded.
   var item=PowerManager.Instance.GetPowerItemByWorldPos(at);return item!=null&&item.IsPowered;
  }
  private readonly Dictionary<PlantSpot,ulong> burning=new Dictionary<PlantSpot,ulong>();
  public NetPart Part(int x,int y,int z){var c=At(x,z);return c==null||y<0||y>255?new NetPart():FarmBlocks.Part(c.GetBlock(x&15,y,z&15));}
  public double Precipitation(SeasonBiome b){return NativeWeather.LiquidAt(b);}
  /// <summary>Water of the game in the block itself or on one of its sides. Nothing is taken out of it.</summary>
  public bool Wet(int x,int y,int z){if(World.IsWater(new Vector3i(x,y,z)))return true;foreach(var q in HeatNetwork.Around(new PlantSpot(x,y,z)))if(Loaded(q.X,q.Z)&&World.IsWater(new Vector3i(q.X,q.Y,q.Z)))return true;return false;}
  private static Chunk Ready(int cx,int cz){var c=World.GetChunkSync(cx,cz) as Chunk;return c==null||c.NeedsDecoration||c.InProgressUnloading?null:c;}
  public IList<Lamp> Lamps(int cx,int cz)
  {
   var c=Ready(cx,cz);if(c==null)return null;var found=new List<Lamp>();foreach(var te in c.GetTileEntities().list){if(!(te is TileEntityPowered))continue;var l=te.localChunkPos;var v=c.GetBlock(l.x,l.y,l.z);var type=v.isair?null:FarmBlocks.Lamp(v.Block);if(type!=null){var at=te.ToWorldPos();found.Add(new Lamp{At=new PlantSpot(at.x,at.y,at.z),Type=type,Direction=FarmBlocks.Direction(v)});}}return found;
  }
  public bool Shining(Lamp lamp,out bool present)
  {
   var at=new Vector3i(lamp.At.X,lamp.At.Y,lamp.At.Z);var c=Ready(at.x>>4,at.z>>4);present=c==null||FarmBlocks.Lamp(World.GetBlock(at).Block)!=null;if(!present)return false;var item=PowerManager.Instance.GetPowerItemByWorldPos(at);if(item==null||!item.IsPowered)return false;var button=item as PowerConsumerToggle;return button==null||button.IsToggled;
  }
  public int Sky(int x,int y,int z){var c=At(x,z);return c==null||c.NeedsLightCalculation?-1:y>255?15:c.GetLight(x&15,y,z&15,Chunk.LIGHT_TYPE.SUN);}
  public void Burning(int cx,int cz,List<RoomDevice> found)
  {
   var c=Ready(cx,cz);if(c==null)return;foreach(var te in c.GetTileEntities().list){var stove=te as TileEntityWorkstation;var source=te as TileEntityPowerSource;if(stove==null&&source==null||stove!=null&&!stove.IsBurning)continue;var at=te.ToWorldPos();var kind=FarmBlocks.Device(World.GetBlock(at).Block);if(kind!=CellDevice.Campfire&&kind!=CellDevice.Forge&&kind!=CellDevice.Generator)continue;var d=new RoomDevice{X=at.x,Y=at.y,Z=at.z,Kind=kind};bool present;if(stove!=null||Running(d,out present))found.Add(d);}
  }
  public double Fuel(RoomDevice d){if(d.Kind==CellDevice.Generator)return -1;var at=new Vector3i(d.X,d.Y,d.Z);var stove=World.GetTileEntity(at) as TileEntityWorkstation;return stove==null?-1:Math.Max(0,Math.Min(1e6f,stove.BurnTotalTimeLeft));}
 }
#endif
#if IWE_TERRAIN_CLIENT
 public static class FarmViewOptions
 {
  private static FarmViewSettings current;private static string path;public static bool SaveFailed{get;private set;}
  public static FarmViewSettings Current{get{if(current==null){path=System.IO.Path.Combine(GameIO.GetUserGameDataDir(),"IWE","client-farming.ini");current=new FarmViewSettings();try{if(System.IO.File.Exists(path))current=FarmViewSettings.Parse(System.IO.File.ReadAllText(path));}catch(Exception e)when(FaultPolicy.Handleable(e)){GameLog.Info("IWE_FARM_HUD_SETTINGS "+e.GetType().Name);}}return current;}}
  public static void Apply(bool hint,bool progress){var unused=Current;current=new FarmViewSettings{Hint=hint,Progress=progress};try{System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));AtomicFile.WriteText(path,current.Text());SaveFailed=false;}catch(Exception e)when(FaultPolicy.Handleable(e)){SaveFailed=true;GameLog.Info("IWE_FARM_HUD_SETTINGS "+e.GetType().Name);}}
 }
 /// <summary>
 /// Short text below the middle of the screen while the player looks at a planted block or a greenhouse device: season, temperature, growth and
 /// the reason if it does not grow. The server calculates it. Switch: options menu, farmHint in IWE/client-farming.ini, or Ctrl+F7. The short
 /// lines about the progress of a planted plant have their own switch and are off by default.
 /// </summary>
 public sealed class FarmHud:MonoBehaviour
 {
  private static FarmHud instance;private string text;private bool broken;private float next,nextAsk,lastAsk,answered;private Vector3i asked;private GUIStyle style;
  public static void Install(){if(instance!=null||!RuntimeGuard.Enabled(GameCapability.Seasons))return;var go=new GameObject("IWE Farming");DontDestroyOnLoad(go);instance=go.AddComponent<FarmHud>();}
  private void Awake(){IweFarmPackage.Received=Answer;BodyView.Connect();}
  private void Toggle(){var s=FarmViewOptions.Current;FarmViewOptions.Apply(!s.Hint,s.Progress);text=null;nextAsk=0;}
  private void Update()
  {
   try
   {
    IweFarmPackage.Pump();BodyView.Update();Operate();if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&Input.GetKeyDown(KeyCode.F7))Toggle();float now=Time.realtimeSinceStartup;if(text!=null&&now-answered>3)text=null;if(broken||now<next)return;next=now+.2f;
    var view=FarmViewOptions.Current;if(!view.Hint&&!view.Progress){text=null;return;}var world=GameManager.Instance==null?null:GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();if(player==null||!IweHelloPackage.IsValidated(null)){text=null;return;}bool hint=view.Hint&&Seasons.Now(world.worldTime)!=null;
    var hit=player.HitInfo;if(hit==null||!hit.bHitValid||hit.tag==null||hit.tag.StartsWith("E_",StringComparison.Ordinal)||hit.hit.distanceSq>36){text=null;return;}var at=hit.hit.blockPos;var b=world.GetBlock(at).Block;var course=view.Progress?FarmBlocks.Course(b):null;
    if(course!=null&&course.Ripe){asked=at;operated=CellDevice.None;text=FarmText.Progress(Name(course),new FarmAnswer{Total=1});answered=now;return;}
    if(course==null&&(!hint||FarmBlocks.Plant(b)==PlantKind.Free&&FarmBlocks.Device(b)==CellDevice.None)){operated=CellDevice.None;text=hint?BodyView.Lamp(FarmBlocks.Lamp(b)):null;answered=now;return;}
    // One question a second, and at most three a second while the view wanders over a field.
    if(at!=asked){asked=at;text=null;nextAsk=0;}if(now<nextAsk||now<lastAsk+.33f)return;lastAsk=now;nextAsk=now+1;SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<IweFarmPackage>().Setup(new FarmFrame{Question=true,X=at.x,Y=at.y,Z=at.z}),false);
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){broken=true;text=null;GameLog.Info("IWE_FARM_HUD_OFF "+e.GetType().Name);}
  }
  private static string Name(PlantCourse c){return Block.list[c.Seed].GetLocalizedBlockName();}
  private CellDevice operated;
  /// <summary>Page up and page down turn the thermostat or valve the player looks at. The server decides and answers with the new state.</summary>
  private void Operate()
  {
   if(text==null||operated==CellDevice.None||GameManager.Instance==null||GameManager.Instance.World==null||GUIUtility.keyboardControl!=0)return;int step=Input.GetKeyDown(KeyCode.PageUp)?1:Input.GetKeyDown(KeyCode.PageDown)?-1:0;if(step==0)return;
   SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<IweClimatePackage>().Setup(new ClimateFrame{Kind=ClimateFrame.OperateKind,X=asked.x,Y=asked.y,Z=asked.z,Step=step}),false);nextAsk=Time.realtimeSinceStartup+1;
  }
  private void Answer(FarmFrame f,ClientInfo sender)
  {
   if(sender!=null||f.X!=asked.x||f.Y!=asked.y||f.Z!=asked.z)return;var world=GameManager.Instance.World;var s=world==null?null:Seasons.Now(world.worldTime);operated=f.Active&&(f.Answer.Device==CellDevice.Thermostat||f.Answer.Device==CellDevice.Valve||f.Answer.Device==CellDevice.WaterValve)?f.Answer.Device:CellDevice.None;var view=FarmViewOptions.Current;string now=null;
   var course=world!=null&&view.Progress&&f.Answer.Total>=0?FarmBlocks.Course(world.GetBlock(asked).Block):null;if(course!=null)now=FarmText.Progress(Name(course),f.Answer);
   if(view.Hint&&f.Active&&s!=null)now=(now==null?"":now+"\n\n")+FarmText.Describe(s,f.Answer,FarmBlocks.Profile(world.GetBlock(asked).type))+(operated==CellDevice.Thermostat?"\n[Bild auf] wärmer · [Bild ab] kälter":operated==CellDevice.Valve||operated==CellDevice.WaterValve?"\n[Bild auf] öffnen · [Bild ab] schließen":"");text=now;answered=Time.realtimeSinceStartup;
  }
  private void OnGUI(){if(GameManager.Instance==null||GameManager.Instance.World==null||GameManager.Instance.IsPaused())return;if(!broken&&FarmViewOptions.Current.Hint)BodyView.Draw();if(text==null)return;if(style==null)style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,wordWrap=true};style.fontSize=Math.Max(12,Screen.height/72);var size=style.CalcSize(new GUIContent(text));GUI.Box(new Rect((Screen.width-size.x-24)/2,Screen.height*.62f,size.x+24,size.y+12),text,style);}
  private void OnDestroy(){if(instance==this)instance=null;}
 }
#endif
}
#if IWE_TERRAIN_CLIENT
/// <summary>Plants in the options menu: what this player wants to see. Nothing here changes the rules of the server.</summary>
public sealed class XUiC_IweFarmSettings:XUiController
{
 private XUiC_ComboBoxBool progress,hint;private bool loading;
 public override void Init(){base.Init();progress=Switch("iweFarmProgress");hint=Switch("iweFarmHint");}
 private XUiC_ComboBoxBool Switch(string id){var c=(XUiC_ComboBoxBool)GetChildById(id);c.OnValueChanged+=(sender,before,now)=>Changed();return c;}
 public override void OnOpen(){base.OnOpen();loading=true;try{var s=InfiniteWorld.Terrain.Experiment.FarmViewOptions.Current;progress.Value=s.Progress;hint.Value=s.Hint;}finally{loading=false;}IsDirty=true;}
 private void Changed(){if(loading)return;InfiniteWorld.Terrain.Experiment.FarmViewOptions.Apply(hint.Value,progress.Value);IsDirty=true;}
 public override bool GetBindingValueInternal(ref string value,string bindingName){if(bindingName=="iweFarmStatus"){value=Localization.Get(InfiniteWorld.Terrain.Experiment.FarmViewOptions.SaveFailed?"iweMapSaveFailed":"iweFarmNote");return true;}return base.GetBindingValueInternal(ref value,bindingName);}
}
#endif
