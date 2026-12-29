using System;using System.Diagnostics;using System.Collections;using System.Collections.Generic;using System.Linq;using System.Reflection;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static Entity Spawn(string kind,float x,float y,float z,EnumSpawnerSource source=EnumSpawnerSource.Unknown,long key=0,int hash=0){int id=EntityClass.FromString(kind);Require(EntityClass.GetEntityClass(id)!=null,"unknown entity "+kind);var e=EntityFactory.CreateEntity(id,new Vector3(x,y,z));Require(e!=null,"not created: "+kind);if(source!=EnumSpawnerSource.Unknown)e.SetSpawnerSource(source,key,hash);World.SpawnEntityInWorld(e);return e;}
 /// <summary>The six gameplay changes with the real functions of the game, far outside the finite start world.</summary>
 private IEnumerator Gameplay()
 {
  const int x=20008,z=-15992;yield return Go(x,z,3);
  // After a restart the chunks come from the disk and the place is not planned. An animal of the game must not make everybody wait for the plan.
  // Creating it reads the model of the game from the disk (0.2 to 0.3 s measured here). That is reported; the limit is for the rest, where a plan could be waited for.
  {var here=ChunkOf(x-5,z);var t=Stopwatch.StartNew();var first=EntityFactory.CreateEntity(EntityClass.FromString("animalStag"),new Vector3(x-5,here.GetTerrainHeight(3,8)+1.2f,z));Require(first!=null,"not created: animalStag");double model=t.Elapsed.TotalMilliseconds;data["firstAnimalModelMs"]=Math.Round(model);first.SetSpawnerSource(EnumSpawnerSource.Biome,here.Key,0);World.SpawnEntityInWorld(first);data["firstAnimalMs"]=Math.Round(t.Elapsed.TotalMilliseconds);double own=t.Elapsed.TotalMilliseconds-model;Require(own<250,"the first animal waits "+Math.Round(own)+" ms for its place in the world");World.RemoveEntity(first.entityId,EnumRemoveEntityReason.Despawned);}
  yield return Known(x,z);Vector3i min,max;World.GetWorldExtent(out min,out max);Require(max.x<x,"the finite extent must stay for all other callers");data["finiteExtent"]=min+".."+max;
  // Limits for backpacks and vehicles.
  var p=new Vector3(x,80,z);Require(!World.AdjustBoundsForPlayers(ref p,.2f)&&p.x==x&&p.z==z,"position was pulled back to the start world");p=new Vector3(900000,80,0);Require(World.AdjustBoundsForPlayers(ref p,.2f)&&p.x<=TraderPlanner.Reach,"no limit at the edge");
  // Ground for hordes.
  var horde=World.aiDirector.GetComponent<AIDirectorWanderingHordeComponent>();var g=new Vector3(x,200,z);Require(horde.FindOnGroundPos(ref g),"no ground for a horde");int height=Source.Column(x,z).Height;Require(g.x==x&&g.z==z&&g.y>height&&g.y<height+30,"horde ground wrong: "+g+" terrain "+height);
  // Water simulation.
  var chunk=ChunkOf(x,z);Require(WaterSimulationNative.Instance.IsChunkInWorldBounds(chunk),"water simulation leaves this chunk out");data["waterSimulationRunning"]=WaterSimulationNative.Instance.IsInitialized&&!WaterSimulationNative.Instance.IsPaused;
  // Entities. One is placed inside the ground on purpose.
  var zombie=(EntityAlive)Spawn("zombieBoe",x,height+1.2f,z);var buried=(EntityAlive)Spawn("zombieBoe",x+4,Source.Column(x+4,z).Height-6,z);Require(buried.position.y>Source.Column(x+4,z).Height-.5f,"entity stays in the ground at "+buried.position.y);
  var animal=(EntityAlive)Spawn("animalStag",x-5,Source.Column(x-5,z).Height+1.2f,z);Require(World.GetEntity(zombie.entityId)==zombie&&World.GetEntity(animal.entityId)==animal,"entity not in the world");int ticks=zombie.ticksExisted;
  // ticksExisted also counts for an entity that may not act; CanUpdateEntity is what the game asks before it calls the AI.
  yield return Act(zombie);
  yield return 5.0;data["zombieTicks"]=zombie.ticksExisted-ticks;Require(zombie.ticksExisted>ticks,"the game does not tick the entity");foreach(var e in new[]{zombie,buried,animal})if(World.GetEntity(e.entityId)==e){int gx=Mathf.FloorToInt(e.position.x),gz=Mathf.FloorToInt(e.position.z);Require(e.position.y>Source.Column(gx,gz).Height-1.5f,e.GetType().Name+" fell through the ground: "+e.position);}
  data["aliveAfter5s"]=new[]{zombie,buried,animal}.Count(e=>World.GetEntity(e.entityId)==e);data["aiTasks"]=zombie.aiManager!=null;
  // The AI of the game goes to a place it wants to look at, as after a noise. The target is a place, not a player.
  // World.EntityActivityUpdate grades the AI by the distance to the nearest player and leaves it off without one, so the probe sets that one value. The path grid
  // is requested as for a wandering horde (AstarManager.AddLocation). Choice of the task, path and steps are the work of the game.
  var walker=(EntityAlive)Spawn("zombieBoe",x,height+1.2f,z);yield return 2.0;var start=walker.position;var goal=new Vector3(x+10,Source.Column(x+10,z).Height+1,z);walker.aiActiveScale=1;AstarManager.Instance.AddLocation(start,64);yield return 4.0;walker.SetInvestigatePosition(goal,1200,true);data["aiActivatedByProbe"]=true;var until=DateTime.UtcNow.AddSeconds(40);bool path=false;float left=99;
  while(DateTime.UtcNow<until&&left>4){var to=walker.position-goal;to.y=0;left=Math.Min(left,to.magnitude);path|=walker.getNavigator()!=null&&!walker.getNavigator().noPath();yield return .1;}
  data["pathFound"]=path;data["walkedBlocks"]=Math.Round((walker.position-start).magnitude,1);data["leftToGoal"]=Math.Round(left,1);Require(path&&left<=5,"the zombie does not reach its goal: path="+path+" left="+left+" at "+walker.position+" asleep="+walker.IsSleeping+" tasks="+string.Join(",",walker.aiManager.tasks.executingTasks.Select(t=>t.action.GetType().Name).ToArray())+" "+Ground(walker));World.RemoveEntity(walker.entityId,EnumRemoveEntityReason.Despawned);
  // An impossible position is refused without harm. IWE reports it; the report is expected and named in the result.
  int before=World.Entities.list.Count;var lost=EntityFactory.CreateEntity(EntityClass.FromString("zombieBoe"),new Vector3(x,100,z));lost.position=new Vector3(float.NaN,100,z);World.SpawnEntityInWorld(lost);Require(World.Entities.list.Count==before,"impossible position accepted");data["expectedFaults"]="entity-spawn";
  // Spawning of the open country: the count of the game must return when IWE refuses an animal.
  var counts=chunk.GetChunkBiomeSpawnData();if(counts!=null){const int hash=77123;counts.IncCount(hash);var a=EntityFactory.CreateEntity(EntityClass.FromString("animalStag"),new Vector3(x,100,z));a.SetSpawnerSource(EnumSpawnerSource.Biome,chunk.Key,hash);a.position=new Vector3(float.NaN,100,z);World.SpawnEntityInWorld(a);Require(counts.entitesSpawned[hash].count==0,"refused animal still counted");counts.entitesSpawned.Remove(hash);data["spawnCountReturned"]=true;}else data["spawnCountReturned"]="no biome spawn data in this chunk";
  // Removal and unloading.
  foreach(var e in new[]{zombie,buried,animal})if(World.GetEntity(e.entityId)==e)World.RemoveEntity(e.entityId,EnumRemoveEntityReason.Despawned);yield return .5;Require(World.GetEntity(zombie.entityId)==null,"removed entity still there");
  // Blood moon: calculated by the game itself, no player so no party.
  var moon=World.aiDirector.BloodMoonComponent;moon.CalcNextDay(false);data["bloodMoonDay"]=moon.bmDay;Require(moon.bmDay>0,"no blood moon planned");data["openWithoutClient"]="chasing, path search near players, hordes and blood moon attacks";
 }
 /// <summary>Trader and quest buildings of a planned world, up to the lists from which the game takes its quests.</summary>
 private IEnumerator Traders()
 {
  var planner=Source.RuralPois.Traders;if(planner==null){data["skipped"]="world without planned traders";yield break;}
  var starter=planner.Starter;Require(starter!=null&&starter.Place!=null,"no first trader");var lot=starter.Place.Lot;long x=lot.X+8,z=lot.Z+8;data["prefab"]=lot.Building.Name;data["at"]=x+","+z;yield return Go(x,z,3);
  var end=DateTime.UtcNow.AddSeconds(60);PrefabInstance place=null;var known=new List<PrefabInstance>();
  while(DateTime.UtcNow<end){known.Clear();GameManager.Instance.GetDynamicPrefabDecorator().GetPOIPrefabs(known);place=known.FirstOrDefault(f=>f.prefab.PrefabName==lot.Building.Name&&Math.Abs(f.boundingBoxPosition.x-x)<200&&Math.Abs(f.boundingBoxPosition.z-z)<200);if(place!=null&&World.GetTraderAreaAt(Middle(place))!=null)break;yield return .2;}
  Require(place!=null,"trader building not registered");var center=Middle(place);int width=place.boundingBoxSize.x,depth=place.boundingBoxSize.z;var area=World.GetTraderAreaAt(center);Require(area!=null,"no trader area");Require(World.IsWithinTraderArea(center),"trader area without protection");Require(!World.IsWithinTraderArea(new Vector3i(center.x+width+40,center.y,center.z)),"protection has no end");data["areas"]=World.TraderAreas.Count;
  // The person comes from a block of the original building and needs loaded chunks around it.
  yield return Go(center.x,center.z,3);EntityTrader trader=null;end=DateTime.UtcNow.AddSeconds(60);while(DateTime.UtcNow<end){trader=World.Entities.list.OfType<EntityTrader>().FirstOrDefault(e=>Math.Abs(e.position.x-center.x)<width&&Math.Abs(e.position.z-center.z)<depth);if(trader!=null)break;yield return .2;}Require(trader!=null,"no trader in the building");yield return Act(trader);end=DateTime.UtcNow.AddSeconds(20);while(trader.traderArea==null&&DateTime.UtcNow<end)yield return .1;
  Require(trader!=null,"no trader in the building");Require(ReferenceEquals(trader.traderArea,World.GetTraderAreaAt(new Vector3i(trader.position))),"trader does not know his area: "+(trader.traderArea==null?"none":"another at "+trader.traderArea.Position)+" "+trader.position+" ticks="+trader.ticksExisted+" "+Ground(trader)+" questLists="+(trader.questDictionary==null?-1:trader.questDictionary.Count)+" dead="+trader.IsDead());data["trader"]=EntityClass.GetEntityClassName(trader.entityClass);Require(trader.TraderInfo!=null,"no goods");data["questLists"]=trader.questDictionary==null?0:trader.questDictionary.Count;
  end=DateTime.UtcNow.AddSeconds(20);while(DateTime.UtcNow<end&&(trader.questDictionary==null||trader.questDictionary.Count==0))yield return .2;Require(trader.questDictionary!=null&&trader.questDictionary.Count>0,"trader has no quest list");
  // The surroundings are registered while the server runs; the list of the game must follow.
  var quests=QuestEventManager.Current;end=DateTime.UtcNow.AddSeconds(90);int[] tiers=null;while(DateTime.UtcNow<end){tiers=Tiers(quests,area);if(tiers.Count(n=>n>0)>=3)break;yield return 1.0;}
  data["questPlacesByTier"]=string.Join("/",tiers.Select(n=>n.ToString()).ToArray());Require(tiers.Sum()>0,"no quest building for this trader");
  int chosen=0;var tag=FastTags<TagGroup.Global>.Parse("clear");var used=new List<Vector2>();PrefabInstance target=null;for(byte t=1;t<=5;t++){var q=DynamicPrefabDecorator.GetRandomPOINearTrader(trader,tag,t,used,-1,BiomeFilterTypes.SameBiome,"");if(q==null)q=DynamicPrefabDecorator.GetRandomPOINearTrader(trader,tag,t,used,-1,BiomeFilterTypes.AnyBiome,"");if(q!=null){chosen++;if(target==null)target=q;}}
  data["clearQuestTargets"]=chosen;Require(chosen>0,"the game finds no building for a clear quest");
  // The chosen building: really built, its sleepers known to the game, and restorable.
  yield return Go(target.boundingBoxPosition.x+target.boundingBoxSize.x/2,target.boundingBoxPosition.z+target.boundingBoxSize.z/2,3);data["target"]=target.prefab.PrefabName+" tier "+target.prefab.DifficultyTier;end=DateTime.UtcNow.AddSeconds(30);while(target.sleeperVolumes.Count==0&&DateTime.UtcNow<end)yield return .2;data["sleeperVolumes"]=target.sleeperVolumes.Count;Require(target.sleeperVolumes.Count>0,"sleepers of the quest building are not connected: "+Volumes(target));Require(target.sleeperVolumes.All(v=>ReferenceEquals(v.PrefabInstance,target)),"sleepers belong to another building");
  Require(World.GetPOIAtPosition(new Vector3(target.boundingBoxPosition.x+1,target.boundingBoxPosition.y+1,target.boundingBoxPosition.z+1),null,null)==target,"building not found at its place");yield return Reset(target);
  // Away and back: trader and area stay, without a second trader.
  yield return Go(center.x+4000,center.z,2);yield return 12.0;Require(World.GetTraderAreaAt(center)!=null,"trader area lost after leaving");yield return Go(center.x,center.z,3);yield return 6.0;int count=World.Entities.list.OfType<EntityTrader>().Count(e=>Math.Abs(e.position.x-center.x)<width&&Math.Abs(e.position.z-center.z)<depth);data["tradersAfterReturn"]=count;Require(count==1,count+" traders after the return");
 }
 private static string Volumes(PrefabInstance p){var all=new List<ValueTuple<int,SleeperVolume>>();World.GetAllSleeperVolumes(all);var min=p.boundingBoxPosition;var max=min+p.boundingBoxSize;var near=all.Where(v=>v.Item2.BoxMin.x>=min.x-8&&v.Item2.BoxMin.x<max.x+8&&v.Item2.BoxMin.z>=min.z-8&&v.Item2.BoxMin.z<max.z+8).Select(v=>v.Item2.BoxMin+"-"+v.Item2.BoxMax).ToArray();var l=p.prefab.SleeperVolumeList;return "world has "+all.Count+", here "+string.Join(" ",near)+", planned "+l.Count+(l.Count>0?" first "+(l.Get(0).startPos+min)+" size "+l.Get(0).size:"")+" at "+min;}
 private static Vector3i Middle(PrefabInstance p){return p.boundingBoxPosition+p.boundingBoxSize/2;}
 private static int[] Tiers(QuestEventManager q,TraderArea area){var n=new int[6];for(int t=1;t<=5;t++)for(int d=0;d<3;d++){var l=q.GetPrefabsForTrader(area,t,d,World.GetGameRandom());if(l!=null)n[t]+=l.Count;}return n;}
 /// <summary>The reset of the game for a quest: a removed block of the building must be there again.</summary>
 private IEnumerator Reset(PrefabInstance p)
 {
  Vector3i at=default(Vector3i);BlockValue was=default(BlockValue);bool found=false;for(int y=1;y<p.boundingBoxSize.y&&!found;y++)for(int z=2;z<p.boundingBoxSize.z-2&&!found;z++)for(int x=2;x<p.boundingBoxSize.x-2&&!found;x++){at=p.boundingBoxPosition+new Vector3i(x,y,z);was=World.GetBlock(at);found=!was.isair&&!was.isTerrain&&!was.ischild&&!was.Block.HasTileEntity&&!was.Block.isMultiBlock&&!was.Block.IsSleeperBlock&&was.type==p.prefab.GetBlock(x,y,z).type;}
  Require(found,"no plain block in the building");World.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(at),BlockValue.Air,MarchingCubes.DensityAir)});Require(World.GetBlock(at).isair,"block not removed");
  var step=p.ResetBlocksAndRebuild(World,FastTags<TagGroup.Global>.none,-1);while(step.MoveNext())yield return null;yield return 1.0;data["resetBlock"]=was.Block.GetBlockName();Require(World.GetBlock(at).type==was.type,"building not restored by the reset: "+World.GetBlock(at).Block.GetBlockName()+" instead of "+was.Block.GetBlockName());
 }
 /// <summary>Seasons on the real weather of the server: values that go to the clients, off again without a rest.</summary>
 private IEnumerator SeasonsProbe()
 {
  var c=Seasons.Server;Require(c!=null,"no season module");Require(NativeWeather.Installed,"weather not connected");bool was=c.Record.Enabled;data["enabledAtStart"]=was;data["cycleDaysAtStart"]=c.Record.CycleDays;data["revisionAtStart"]=c.Record.Revision;if(was)c.Configure(false,c.Record.CycleDays,c.Record.Revision,World.worldTime);
  var w=WeatherManager.Instance;Require(w!=null&&w.biomeWeather.Count>0,"no weather in the server");yield return 1.0;ulong time=World.worldTime;
  // The seasonal value is compared with the value the game would send at the same moment.
  foreach(var b in w.biomeWeather){b.FrameUpdate(true);}var normal=w.biomeWeather.ToDictionary(b=>b.biomeDefinition.m_sBiomeName,b=>b.parameterFinals.ToArray());c.Configure(true,28,c.Record.Revision,World.worldTime);Require(c.Active&&c.Record.CycleDays==28,"seasons not switched on");
  foreach(var b in w.biomeWeather)b.FrameUpdate(true);string shown="";int changed=0;foreach(var b in w.biomeWeather){var n=normal[b.biomeDefinition.m_sBiomeName];float d=b.parameterFinals[0]-n[0];shown+=b.biomeDefinition.m_sBiomeName+":"+n[0].ToString("F1")+">"+b.parameterFinals[0].ToString("F1")+" ";if(Math.Abs(d)>.05)changed++;Require(b.parameterFinals[0]>-60&&b.parameterFinals[0]<140,"impossible temperature");}
  data["fahrenheit"]=shown.Trim();data["season"]=c.Record.Season.ToString();Require(changed>0,"the seasons change nothing");w.CalcPackages();Require(w.weatherPackages[0].param[0]==w.biomeWeather[0].parameterFinals[0],"clients would get other values");
  c.Configure(false,28,c.Record.Revision,World.worldTime);foreach(var b in w.biomeWeather)b.FrameUpdate(true);foreach(var b in w.biomeWeather)Require(Math.Abs(b.parameterFinals[0]-normal[b.biomeDefinition.m_sBiomeName][0])<1.5f,"rest of the seasons after switching off");Require(WeatherManager.forceTemperature==-100&&WeatherManager.forceRain==-1,"override left behind");
  // Stays switched on for the next start, which must find it again.
  c.Configure(true,28,c.Record.Revision,World.worldTime);data["revisionAtEnd"]=c.Record.Revision;
 }
}
