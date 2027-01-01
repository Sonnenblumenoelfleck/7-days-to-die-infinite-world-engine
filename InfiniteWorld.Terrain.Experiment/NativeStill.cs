using System;using System.Collections.Generic;using System.Linq;using System.Reflection;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Fuel still: a workstation of the game with its queue, fuel, tools (the module slots) and output. Only two things differ, and only for this block:
 /// the fire burns and the queue works no longer than there is work with a place for its product, and a destroyed still gives back the material of its queue.
 /// </summary>
 public static class NativeStill
 {
  private static int block=-1;private static int slow;private static readonly List<StillBatch> batches=new List<StillBatch>();
  public static bool Installed{get;private set;}
  public static void Install(Harmony harmony)
  {
   Installed=false;block=-1;if(!RuntimeGuard.Enabled(GameCapability.FuelStill))return;
   const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;var t=typeof(TileEntityWorkstation);
   var fuel=t.GetMethod("HandleFuel",all,null,new[]{typeof(World),typeof(float)},null);var work=t.GetMethod("HandleRecipeQueue",all,null,new[]{typeof(float)},null);var gone=t.GetMethod("ReplacedBy",all,null,new[]{typeof(BlockValue),typeof(BlockValue),typeof(TileEntity)},null);
   foreach(var m in new[]{fuel,work,gone})RuntimeGuard.RequirePatchTarget(m);
   harmony.Patch(fuel,prefix:Handler("Burn"));harmony.Patch(work,prefix:Handler("Work"));harmony.Patch(gone,prefix:Handler("Gone"));Installed=true;GameLog.Info("IWE_FUEL_STILL_ARMED");
  }
  private static HarmonyMethod Handler(string name){return new HarmonyMethod(typeof(NativeStill).GetMethod(name));}
  /// <summary>Looked up again until the blocks are loaded; the numbers of blocks belong to the world.</summary>
  private static bool Is(BlockValue v){if(v.isair)return false;var b=v.Block;return b!=null&&(b.blockID==block||b.GetBlockName()==FuelStill.Block&&(block=b.blockID)==b.blockID);}
  private static bool Is(TileEntityWorkstation te){var w=GameManager.Instance==null?null:GameManager.Instance.World;return w!=null&&Is(w.GetBlock(te.ToWorldPos()));}
  private static double Needed(TileEntityWorkstation te,double limit)
  {
   // The last place of the queue is the one in work.
   batches.Clear();var q=te.queue;if(q==null||te.output==null)return 0;
   for(int i=q.Length-1;i>=0;i--){var r=q[i];if(r==null||r.Recipe==null||r.Multiplier<=0)continue;var c=ItemClass.GetForId(r.Recipe.itemValueType);if(c==null)continue;batches.Add(new StillBatch(r.CraftingTimeLeft,r.OneItemCraftTime,r.Multiplier,r.Recipe.itemValueType,r.Recipe.count,c.Stacknumber.Value));}
   if(batches.Count==0)return 0;var o=new StillSlot[te.output.Length];for(int i=0;i<o.Length;i++)if(te.output[i]!=null&&!te.output[i].IsEmpty())o[i]=new StillSlot(te.output[i].itemValue.type,te.output[i].count);
   return FuelStill.Needed(batches,o,limit);
  }
  public static bool Burn(TileEntityWorkstation __instance,ref float _timePassed,ref bool __result)
  {
   if(!__instance.isBurning||!Is(__instance))return true;
   try
   {
    double need=Needed(__instance,_timePassed);if(need<=0){__result=false;return false;}
    var e=StillModules.Known==0?StillEffect.None:StillModules.Of(__instance.tools.Where(s=>s!=null&&!s.IsEmpty()&&s.itemValue.ItemClass!=null).Select(s=>s.itemValue.ItemClass.GetItemName()));_timePassed=(float)(need*e.Fuel);
   }
   catch(Exception x)when(FaultPolicy.Handleable(x)){if(slow++==0)new GameLog().Error("IWE_FUEL_STILL_FIRE",x);}
   return true;
  }
  public static void Work(TileEntityWorkstation __instance,ref float _timePassed)
  {
   // Without this limit a still with a full output would finish many batches at once later, for which no fuel was burned.
   if(!__instance.isBurning||!Is(__instance))return;try{_timePassed=(float)Needed(__instance,_timePassed);}catch(Exception x)when(FaultPolicy.Handleable(x)){if(slow++==0)new GameLog().Error("IWE_FUEL_STILL_WORK",x);}
  }
  public static void Gone(TileEntityWorkstation __instance,BlockValue _bvOld,TileEntity _teNew)
  {
   if(_teNew is TileEntityWorkstation||!Is(_bvOld)||__instance.queue==null||__instance.fuel==null)return;
   try
   {
    // The game drops fuel, modules and products, but forgets the queue. Its material goes the same way, once: the queue is empty afterwards.
    var back=new List<ItemStack>();foreach(var r in __instance.queue)if(r!=null&&r.Recipe!=null&&r.Multiplier>0)foreach(var i in r.Recipe.ingredients){var c=i.itemValue.ItemClass;if(c!=null)foreach(int n in FuelStill.Stacks((long)i.count*r.Multiplier,c.Stacknumber.Value))back.Add(new ItemStack(i.itemValue.Clone(),n));}
    if(back.Count==0)return;foreach(var r in __instance.queue)if(r!=null)r.Clear();__instance.fuel=__instance.fuel.Concat(back).ToArray();
   }
   catch(Exception x)when(FaultPolicy.Handleable(x)){new GameLog().Error("IWE_FUEL_STILL_GONE",x);}
  }
 }
}
