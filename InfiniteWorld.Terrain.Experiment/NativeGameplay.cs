using System;using System.Reflection;using System.Threading;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Some mechanics of the game ask for the size of the finite start world: ground for hordes, the position check of vehicles, the limits for
 /// players and the water simulation. Only while one of these runs does the game get the range in which IWE really generates. All other callers
 /// keep the finite size, because they use it for data that exists only there.
 /// </summary>
 public static class NativeGameplay
 {
  [ThreadStatic]private static int asking;private static long widened;public static long Widened{get{return Interlocked.Read(ref widened);}}public static bool Installed{get;private set;}
  public static void Install(Harmony harmony)
  {
   try{NativeStill.Install(harmony);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_FUEL_STILL_UNAVAILABLE",e);}
   try{NativeSeeds.Install(harmony);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEEDS_UNAVAILABLE",e);}
#if IWE_TERRAIN_SERVER
   try{NativeMoon.Install(harmony);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_BLOODMOON_UNAVAILABLE",e);}
#endif
   Installed=false;if(!RuntimeGuard.Enabled(GameCapability.Gameplay)||!InfiniteNativeWorldAdapter.Enabled||!AdvancedWorldAdapter.Enabled)return;
   const BindingFlags all=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;var extent=typeof(World).GetMethod("GetWorldExtent",all,null,new[]{typeof(Vector3i).MakeByRefType(),typeof(Vector3i).MakeByRefType()},null);
   var game=typeof(World).Assembly;var asks=new[]{typeof(World).GetMethod("AdjustBoundsForPlayers",all,null,new[]{typeof(Vector3).MakeByRefType(),typeof(float)},null),Method(game,"AIDirectorHordeComponent","FindOnGroundPos",typeof(Vector3).MakeByRefType()),Method(game,"EntityVehicle","CheckPosition"),Method(game,"WaterSimulationNative","IsChunkInWorldBounds",typeof(Chunk))};
   // All or nothing: a horde that finds ground while the limits of players still end would be worse than neither.
   RuntimeGuard.RequirePatchTarget(extent);foreach(var m in asks)RuntimeGuard.RequirePatchTarget(m);
   harmony.Patch(extent,postfix:Handler("Extent"));foreach(var m in asks)harmony.Patch(m,prefix:Handler("Begin"),finalizer:Handler("End"));
#if IWE_TERRAIN_SERVER
   var spawn=typeof(World).GetMethod("SpawnEntityInWorld",all,null,new[]{typeof(Entity)},null);RuntimeGuard.RequirePatchTarget(spawn);harmony.Patch(spawn,prefix:Handler("Spawning"));
   ServerHealth.Current.Gauge("spawnsEnemies",()=>Interlocked.Read(ref enemies));ServerHealth.Current.Gauge("spawnsAnimals",()=>Interlocked.Read(ref animals));ServerHealth.Current.Gauge("animalsAbsentBySeason",()=>Interlocked.Read(ref resting));ServerHealth.Current.Gauge("spawnsRaised",()=>Interlocked.Read(ref raised));ServerHealth.Current.Gauge("spawnsRefused",()=>Interlocked.Read(ref refused));ServerHealth.Current.Gauge("animalsMovedToHabitat",()=>Interlocked.Read(ref moved));
#endif
   Installed=true;GameLog.Info("IWE_GAMEPLAY_ARMED extentScopes="+asks.Length);
  }
  private static HarmonyMethod Handler(string name){return new HarmonyMethod(typeof(NativeGameplay).GetMethod(name));}
  private static MethodInfo Method(Assembly game,string type,string name,params Type[] args){var t=game.GetType(type,false);return t==null?null:t.GetMethod(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,args,null);}
  public static void Begin(){asking++;}
  // Runs after an exception as well, so that the thread never keeps the wide range.
  public static void End(){if(asking>0)asking--;}
  public static void Extent(ref Vector3i __0,ref Vector3i __1,ref bool __result)
  {
   if(asking==0||!__result||!InfiniteNativeWorldAdapter.DiagnosticScope)return;int reach=TraderPlanner.Reach;__0=new Vector3i(-reach,__0.y,-reach);__1=new Vector3i(reach,__1.y,reach);Interlocked.Increment(ref widened);
  }
#if IWE_TERRAIN_SERVER
  private static long resting,raised,refused,moved,enemies,animals;
  // Which part of the game created the entity. Unknown counts as "not a wild animal", and nothing is moved.
  private static bool Wild(Entity e){return e.GetSpawnerSource()==EnumSpawnerSource.Biome;}
  // The game has already counted an entity of the open country. Without this step the place would stay occupied for ever. It counts as killed, so the usual time passes before the next one.
  private static void Drop(World world,Entity e)
  {
   try{var chunk=Wild(e)?world.GetChunkSync(e.GetSpawnerSourceChunkKey())as Chunk:null;var count=chunk==null?null:chunk.GetChunkBiomeSpawnData();if(count!=null)count.DecCount(e.GetSpawnerSourceBiomeIdHash(),true);}
   finally{UnityEngine.Object.Destroy(e.gameObject);}
  }
  private static int Floor(float v){return (int)Math.Floor((double)v);}
  /// <summary>One wrong position must neither end the server nor leave an entity below the ground. Players and vehicles are not touched.</summary>
  public static bool Spawning(World __instance,Entity __0)
  {
   if(__0==null)return true;if(!InfiniteNativeWorldAdapter.DiagnosticScope||!(__0 is EntityAlive)||__0 is EntityPlayer||__0 is EntityVehicle)return true;
   try
   {
    var p=__0.position;int x=Floor(p.x),y=Floor(p.y),z=Floor(p.z);bool loaded=!float.IsNaN(p.x)&&!float.IsNaN(p.z)&&Math.Abs(p.x)<TraderPlanner.Reach&&Math.Abs(p.z)<TraderPlanner.Reach&&__instance.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(x>>4,z>>4))!=null;
    bool solid=loaded&&y>0&&y<255&&__instance.GetBlock(new Vector3i(x,y,z)).isTerrain;var verdict=SpawnGuard.Check(p.x,p.y,p.z,TraderPlanner.Reach,solid);
    if(verdict==SpawnVerdict.Refuse){Interlocked.Increment(ref refused);ServerHealth.Current.Report(new FaultContext("entity-spawn","type:"+__0.GetType().Name,"not-spawned"),new InvalidOperationException("Spawn position is outside the playable range"));Drop(__instance,__0);return false;}
    if(verdict==SpawnVerdict.Raise&&loaded){Move(__instance,__0,x,z);Interlocked.Increment(ref raised);}
    if(__0 is EntityAnimal)
    {
     bool wild=Wild(__0);if(wild&&loaded&&!NativeSeasons.Appears(__instance,__0)){Interlocked.Increment(ref resting);Drop(__instance,__0);return false;}
     Interlocked.Increment(ref animals);var source=AdvancedWorldAdapter.Source;long nx=x,nz=z;
     // Only animals the game places in the open near a player. Those of buildings and quests have a purpose at their place.
     if(loaded&&__instance.GetPOIAtPosition(p,null,null)==null&&wild&&PlanKnown(source,x,z)&&Habitats.Better(source,ref nx,ref nz,(ax,az)=>Open(__instance,ax,az))){Move(__instance,__0,(int)nx,(int)nz);Interlocked.Increment(ref moved);}
    }
    else Interlocked.Increment(ref enemies);
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.Report(new FaultContext("entity-spawn-check","type:"+__0.GetType().Name,"native-position-kept"),e);}
   return true;
  }
  private static AdvancedWorldGenerator plannedFor;private static PlannedPlaces places;
  // Only on the game thread. Until the place is planned the animal stays where the game has put it.
  private static bool PlanKnown(AdvancedWorldGenerator source,long x,long z)
  {
   if(!object.ReferenceEquals(plannedFor,source)){plannedFor=source;places=new PlannedPlaces((ax,az)=>Habitats.Score(source,ax,az),e=>ServerHealth.Current.Report(new FaultContext("animal-habitat-planning",recovery:"native-position-kept"),e));}
   return places.Ready(x,z,ServerHealth.ProcessClock());
  }
  private static void Move(World world,Entity e,int x,int z){e.SetPosition(new Vector3(x+.5f,world.GetHeightAt(x,z)+1.1f,z+.5f));}
  private static bool Open(World world,long x,long z)
  {
   if(Math.Abs(x)>=TraderPlanner.Reach||Math.Abs(z)>=TraderPlanner.Reach)return false;var chunk=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey((int)x>>4,(int)z>>4));if(chunk==null||chunk.NeedsDecoration)return false;foreach(var p in world.Players.list)if(Math.Abs(p.position.x-x)<28&&Math.Abs(p.position.z-z)<28)return false;
   var at=new Vector3i((int)x,Floor(world.GetHeightAt((int)x,(int)z))+1,(int)z);return !world.IsWithinTraderArea(at)&&world.GetBlock(at).isair&&world.GetPOIAtPosition(new Vector3(x,at.y,z),null,null)==null;
  }
#endif
 }
}
