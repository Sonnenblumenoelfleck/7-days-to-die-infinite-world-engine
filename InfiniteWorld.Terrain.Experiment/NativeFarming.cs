using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Blocks of the game as plants, walls and devices. Which faces let air pass is taken from the rule of the game for flowing water: a house that
 /// holds water back holds warm air as well. Doors count as closed or open as they stand.
 /// </summary>
 internal static class FarmBlocks
 {
  private sealed class Info{public PlantKind Plant;public CellHull Hull;public CellDevice Device;public bool Door,Ground;}
  private static Info[] known;private static Block[] source;
  private static Info Of(Block b)
  {
   var list=Block.list;if(!ReferenceEquals(source,list)||known==null||known.Length!=list.Length){source=list;known=new Info[list.Length];}int id=b.blockID;if(id<0||id>=known.Length)return new Info();var i=known[id];if(i!=null)return i;i=new Info();string name=b.GetBlockName()??"",tag;var values=b.Properties==null?null:b.Properties.Values;
   var growing=b as BlockPlantGrowing;if(growing!=null&&!growing.isPlantGrowingRandom&&!growing.nextPlant.isair){tag=null;if(values!=null)values.TryGetValue("IWE_Plant",out tag);i.Plant=FarmClimate.Kind(name,tag);}
   CellDevice device;if(values!=null&&values.TryGetValue("IWE_Climate",out tag)&&Enum.TryParse(tag,true,out device)&&Enum.IsDefined(typeof(CellDevice),device))i.Device=device;else if(b is BlockForge)i.Device=CellDevice.Forge;else if(b is BlockCampfire)i.Device=CellDevice.Campfire;
   var composite=b as BlockCompositeTileEntity;i.Door=composite!=null&&composite.CompositeData!=null&&composite.CompositeData.HasFeature<TEFeatureDoor>()||b is BlockPoweredDoor;i.Ground=b.shape!=null&&b.shape.IsTerrain();
   var material=b.blockMaterial;string m=material==null||material.id==null?"":material.id;i.Hull=i.Ground?CellHull.Earth:m.IndexOf("glass",StringComparison.OrdinalIgnoreCase)>=0?CellHull.Glass:CellHull.Solid;known[id]=i;return i;
  }
  public static PlantKind Plant(Block b){return b==null?PlantKind.Free:Of(b).Plant;}public static CellDevice Device(Block b){return b==null?CellDevice.None:Of(b).Device;}public static bool Door(Block b){return b!=null&&Of(b).Door;}
  /// <summary>True for plants, which neither close a room nor heat it.</summary>
  public static bool Harmless(BlockValue v){return !v.isair&&v.Block is BlockPlant;}
  public static ClimateCell Cell(World world,Vector3i at,BlockValue v)
  {
   if(v.isair)return new ClimateCell();var b=v.Block;if(b==null)return new ClimateCell();var i=Of(b);if(i.Ground)return new ClimateCell(ClimateCell.All,CellHull.Earth);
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
   Installed=false;Seasons.ConnectFarm=null;Seasons.AskFarm=null;if(!RuntimeGuard.Enabled(GameCapability.Seasons)||!AdvancedWorldAdapter.Enabled)return;const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
   var schedule=typeof(BlockPlantGrowing).GetMethod("addScheduledTick",all,null,new[]{typeof(WorldBase),typeof(Vector3i)},null);var grow=typeof(BlockPlantGrowing).GetMethod("UpdateTick",all,null,new[]{typeof(WorldBase),typeof(Vector3i),typeof(BlockValue),typeof(bool),typeof(ulong),typeof(GameRandom)},null);var change=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});
   foreach(var m in new[]{schedule,grow,change})RuntimeGuard.RequirePatchTarget(m);var here=typeof(NativeFarming);
   harmony.Patch(schedule,prefix:new HarmonyMethod(here.GetMethod("Scheduling")));harmony.Patch(grow,prefix:new HarmonyMethod(here.GetMethod("Growing")),postfix:new HarmonyMethod(here.GetMethod("Grown")));harmony.Patch(change,postfix:new HarmonyMethod(here.GetMethod("Changed")));
   Seasons.ConnectFarm=f=>f.Attach(new NativeFarmWorld());Seasons.AskFarm=Ask;Installed=true;GameLog.Info("IWE_FARMING_ARMED growth=true greenhouses=true");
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
    if(farm!=null){bool active=farm.Active;if(farm.Due(__1.x,__1.y,__1.z,__instance.blockID,kind,__instance.GetTickRate(),__4,Now,world.worldTime,out delay)){__state=active;if(active)__4=0;return true;}}
    world.GetWBT().AddScheduledBlockUpdate(__1,__instance.blockID,delay);__result=true;return false;
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){if(farm!=null)farm.Fault("farm-growth",e);return true;}
  }
  public static void Grown(BlockPlantGrowing __instance,WorldBase __0,Vector3i __1,bool __state)
  {
   var farm=Seasons.Farm;if(!__state||farm==null)return;try{farm.Done(__1.x,__1.y,__1.z,__0.GetBlock(__1).type,__instance.blockID);}catch(Exception e)when(FaultPolicy.Handleable(e)){farm.Fault("farm-stage",e);}
  }
  public static void Changed(List<BlockChangeInfo> __1)
  {
   var farm=Seasons.Farm;if(farm==null||__1==null||farm.Plants==0&&farm.Rooms.Count==0)return;
   try{var world=GameManager.Instance.World;foreach(var c in __1){Vector3i at;if(c==null||!c.bChangeBlockValue||!c.blockValueRef.TryGetBlockPos(out at))continue;var v=world.GetBlock(at);farm.Changed(at.x,at.y,at.z,v.type,!FarmBlocks.Harmless(v));}}
   catch(Exception e)when(FaultPolicy.Handleable(e)){farm.Fault("farm-change",e);}
  }
  private static FarmAnswer? Ask(int x,int y,int z)
  {
   var farm=Seasons.Farm;var world=GameManager.Instance.World;if(farm==null||world==null||!farm.Active)return null;var at=new Vector3i(x,y,z);if(world.GetChunkFromWorldPos(at)==null)return null;var v=world.GetBlock(at);if(v.ischild){at=new Vector3i(x+v.parentx,y+v.parenty,z+v.parentz);v=world.GetBlock(at);}
   var b=v.isair?null:v.Block;var growing=b as BlockPlantGrowing;return farm.Ask(at.x,at.y,at.z,v.type,FarmBlocks.Plant(b),growing==null?0:growing.GetTickRate(),world.worldTime);
  }
 }
 /// <summary>Loaded blocks, biomes, power and fire of the running world.</summary>
 internal sealed class NativeFarmWorld:IFarmWorld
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
   if(d.Kind==CellDevice.Campfire||d.Kind==CellDevice.Forge){var stove=chunk==null?null:World.GetTileEntity(at) as TileEntityWorkstation;return stove!=null&&stove.IsBurning;}
   // The power network of the game also runs where no chunk is loaded.
   var item=PowerManager.Instance.GetPowerItemByWorldPos(at);return item!=null&&item.IsPowered;
  }
 }
#endif
#if IWE_TERRAIN_CLIENT
 /// <summary>
 /// Short text below the middle of the screen while the player looks at a planted block or a greenhouse device: season, temperature, growth and
 /// the reason if it does not grow. The server calculates it. Switch: farmHint in IWE/client-farming.ini, or Ctrl+F7.
 /// </summary>
 public sealed class FarmHud:MonoBehaviour
 {
  private static FarmHud instance;private string path,text;private bool shown=true;private float next,answered;private Vector3i asked;private GUIStyle style;
  public static void Install(){if(instance!=null||!RuntimeGuard.Enabled(GameCapability.Seasons))return;var go=new GameObject("IWE Farming");DontDestroyOnLoad(go);instance=go.AddComponent<FarmHud>();}
  private void Awake(){path=System.IO.Path.Combine(GameIO.GetUserGameDataDir(),"IWE/client-farming.ini");try{shown=!System.IO.File.Exists(path)||!System.IO.File.ReadAllText(path).Contains("farmHint=0");}catch(Exception e)when(FaultPolicy.Handleable(e)){GameLog.Info("IWE_FARM_HUD_SETTINGS "+e.GetType().Name);}IweFarmPackage.Received=Answer;}
  private void Toggle(){shown=!shown;text=null;try{System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));AtomicFile.WriteText(path,"farmHint="+(shown?1:0)+"\n");}catch(Exception e)when(FaultPolicy.Handleable(e)){GameLog.Info("IWE_FARM_HUD_SETTINGS "+e.GetType().Name);}}
  private void Update()
  {
   try
   {
    IweFarmPackage.Pump();if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&Input.GetKeyDown(KeyCode.F7))Toggle();float now=Time.realtimeSinceStartup;if(text!=null&&now-answered>3)text=null;if(!shown||now<next)return;next=now+.5f;
    var world=GameManager.Instance==null?null:GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();if(player==null||!IweHelloPackage.IsValidated(null)||Seasons.Now(world.worldTime)==null){text=null;return;}
    var hit=player.HitInfo;if(hit==null||!hit.bHitValid||hit.tag==null||hit.tag.StartsWith("E_",StringComparison.Ordinal)||hit.hit.distanceSq>36){text=null;return;}var at=hit.hit.blockPos;var b=world.GetBlock(at).Block;if(FarmBlocks.Plant(b)==PlantKind.Free&&FarmBlocks.Device(b)==CellDevice.None){text=null;return;}
    if(at!=asked){asked=at;text=null;}next=now+1;SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<IweFarmPackage>().Setup(new FarmFrame{Question=true,X=at.x,Y=at.y,Z=at.z}),false);
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){shown=false;text=null;GameLog.Info("IWE_FARM_HUD_OFF "+e.GetType().Name);}
  }
  private void Answer(FarmFrame f,ClientInfo sender){if(sender!=null||f.X!=asked.x||f.Y!=asked.y||f.Z!=asked.z)return;var world=GameManager.Instance.World;var s=world==null?null:Seasons.Now(world.worldTime);text=f.Active&&s!=null?FarmText.Describe(s,f.Answer):null;answered=Time.realtimeSinceStartup;}
  private void OnGUI(){if(text==null||GameManager.Instance==null||GameManager.Instance.IsPaused())return;if(style==null)style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,wordWrap=true};style.fontSize=Math.Max(12,Screen.height/72);var size=style.CalcSize(new GUIContent(text));GUI.Box(new Rect((Screen.width-size.x-24)/2,Screen.height*.62f,size.x+24,size.y+12),text,style);}
  private void OnDestroy(){if(instance==this)instance=null;}
 }
#endif
}
