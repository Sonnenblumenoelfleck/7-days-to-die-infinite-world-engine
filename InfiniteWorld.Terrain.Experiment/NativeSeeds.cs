using System;using System.Collections.Generic;using System.Linq;using System.Reflection;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// A player who destroys a growing plant gets back exactly the seed it came from. The server decides when it changes the block, so two players who strike at the
 /// same time, a repeated message or an unloaded chunk cannot give a second one. Ripe plants, explosions, zombies and plants that lose their ground stay as in the game.
 /// </summary>
 public static class NativeSeeds
 {
  private const float Lifetime=600;private static Block[] source;private static Dictionary<int,int> seeds;private static readonly Dictionary<int,Dictionary<EnumDropEvent,List<Block.SItemDropProb>>> without=new Dictionary<int,Dictionary<EnumDropEvent,List<Block.SItemDropProb>>>();
  public static bool Installed{get;private set;}public static long Given{get;private set;}
  public static void Install(Harmony harmony)
  {
   Installed=false;SeedOffice.Serving=false;if(!RuntimeGuard.Enabled(GameCapability.SeedReturn))return;var here=typeof(NativeSeeds);
   if(RuntimeGuard.Current.Role=="server"){var change=typeof(GameManager).GetMethod("ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)});RuntimeGuard.RequirePatchTarget(change);harmony.Patch(change,prefix:new HarmonyMethod(here.GetMethod("Changing")),postfix:new HarmonyMethod(here.GetMethod("Changed")));SeedOffice.Serving=true;}
   else{var harvest=typeof(GameUtils).GetMethod("HarvestOnAttack",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(ItemActionData),typeof(Dictionary<string,ItemActionAttack.Bonuses>)},null);RuntimeGuard.RequirePatchTarget(harvest);harmony.Patch(harvest,prefix:new HarmonyMethod(here.GetMethod("Harvesting")));}
   Installed=true;GameLog.Info("IWE_SEEDS_ARMED role="+RuntimeGuard.Current.Role);
  }
  /// <summary>Block number of the seed, or 0. Read from the blocks of the world once.</summary>
  public static int SeedOf(BlockValue v)
  {
   if(v.isair||v.ischild)return 0;var list=Block.list;if(!ReferenceEquals(list,source)||seeds==null)Read(list);int s;return seeds.TryGetValue(v.type,out s)?s:0;
  }
  private static void Read(Block[] list)
  {
   var ids=new Dictionary<string,int>(StringComparer.Ordinal);var stages=new List<PlantStage>();
   foreach(var b in list)
   {
    if(b==null)continue;string name=b.GetBlockName();if(string.IsNullOrEmpty(name))continue;ids[name]=b.blockID;var g=b as BlockPlantGrowing;if(g==null||g.nextPlant.isair||g.nextPlant.Block==null)continue;
    List<Block.SItemDropProb> gone,crop;string tag=null;b.itemsToDrop.TryGetValue(EnumDropEvent.Destroy,out gone);b.itemsToDrop.TryGetValue(EnumDropEvent.Harvest,out crop);var seed=Real(gone);if(b.Properties!=null)b.Properties.Values.TryGetValue("IWE_Seed",out tag);
    stages.Add(new PlantStage(name,g.nextPlant.Block.GetBlockName(),seed.Count==1?seed[0].name:null,Real(crop).Count>0,b.CreativeMode==EnumCreativeMode.Player||b.CreativeMode==EnumCreativeMode.All,tag));
   }
   var map=new Dictionary<int,int>();foreach(var m in SeedReturn.Map(stages)){int seed;if(ids.TryGetValue(m.Value,out seed))map[ids[m.Key]]=seed;else GameLog.Info("IWE_SEED_UNKNOWN stage="+m.Key+" seed="+m.Value);}
   seeds=map;source=list;without.Clear();GameLog.Info("IWE_SEEDS_READ stages="+map.Count+" seeds="+map.Values.Distinct().Count());
  }
  /// <summary>Blocks inherit entries without an item or with the count 0 from their templates.</summary>
  private static List<Block.SItemDropProb> Real(List<Block.SItemDropProb> l){return l==null?new List<Block.SItemDropProb>():l.Where(d=>!string.IsNullOrEmpty(d.name)&&d.maxCount>0).ToList();}
  public static IEnumerable<KeyValuePair<int,int>> Known(){SeedOf(new BlockValue(1));return seeds;}
  /// <summary>Server, before the blocks change: which growing plants does this player take away?</summary>
  public static void Changing(PlatformUserIdentifierAbs __0,List<BlockChangeInfo> __1,ref List<KeyValuePair<Vector3i,int>> __state)
  {
   __state=null;if(__0==null||__1==null||!SeedOffice.Told(__0))return;
   try
   {
    var world=GameManager.Instance.World;if(world==null||GameManager.Instance.IsEditMode())return;
    for(int i=0;i<__1.Count;i++)
    {
     var c=__1[i];Vector3i p;if(c==null||!c.bChangeBlockValue||!c.blockValue.isair||!c.blockValueRef.TryGetBlockPos(out p))continue;int seed=SeedOf(world.GetBlock(p));if(seed==0)continue;
     if(__state==null)__state=new List<KeyValuePair<Vector3i,int>>();bool twice=false;foreach(var s in __state)twice|=s.Key==p;if(!twice)__state.Add(new KeyValuePair<Vector3i,int>(p,seed));
    }
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEED_LOOK",e);}
  }
  /// <summary>Server, afterwards: one seed for every plant that is really gone.</summary>
  public static void Changed(List<KeyValuePair<Vector3i,int>> __state)
  {
   if(__state==null)return;
   foreach(var s in __state)try
   {
    var world=GameManager.Instance.World;if(!world.GetBlock(s.Key).isair)continue;
    GameManager.Instance.ItemDropServer(new ItemStack(new BlockValue((uint)s.Value).ToItemValue(),1),s.Key.ToVector3()+new Vector3(.5f,.4f,.5f),Vector3.zero,-1,Lifetime,false);Given++;
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEED_DROP",e);}
  }
  /// <summary>Client: the seed comes from the server, so the game gives none itself. An empty list, because without any entry the game would give the block.</summary>
  public static void Harvesting(ItemActionData __0)
  {
   if(!SeedOffice.Served||__0==null||__0.attackDetails==null||__0.attackDetails.itemsToDrop==null||!__0.attackDetails.bBlockHit)return;
   try{var v=__0.attackDetails.blockBeingDamaged;if(SeedOf(v)!=0)__0.attackDetails.itemsToDrop=Without(v.Block);}catch(Exception e)when(FaultPolicy.Handleable(e)){new GameLog().Error("IWE_SEED_HARVEST",e);}
  }
  public static Dictionary<EnumDropEvent,List<Block.SItemDropProb>> Without(Block b)
  {
   Dictionary<EnumDropEvent,List<Block.SItemDropProb>> d;if(without.TryGetValue(b.blockID,out d))return d;d=new Dictionary<EnumDropEvent,List<Block.SItemDropProb>>(b.itemsToDrop);d[EnumDropEvent.Destroy]=new List<Block.SItemDropProb>();without[b.blockID]=d;return d;
  }
 }
}
