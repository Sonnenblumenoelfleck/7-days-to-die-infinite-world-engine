using System;using System.Collections.Generic;using System.Linq;using System.Reflection;using System.Reflection.Emit;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 // Extend the existing authoritative spawn negotiation and native ring buffers.
 // No extra observers, synthetic requests, global preference override or new wire format.
 public static class NativeChunkStreaming
 {
  public static int Maximum(){return InfiniteNativeWorldAdapter.Enabled?NativeViewPolicy.Maximum:12;}
  public static int Rings(){return InfiniteNativeWorldAdapter.Enabled?NativeViewPolicy.Maximum+3:15;}
  public static void Install(Harmony harmony)
  {
   if(!InfiniteNativeWorldAdapter.Enabled)return;
   Patch(harmony,AccessTools.Method(typeof(GameManager),"RequestToSpawn"),"ClientCap");
   Patch(harmony,AccessTools.Method(typeof(GameManager),"RequestToSpawnPlayer"),"ServerCap");
   harmony.Patch(AccessTools.Method(typeof(GameManager),"RequestToSpawnPlayer"),prefix:new HarmonyMethod(typeof(NativeChunkStreaming),"Admit"));
   Patch(harmony,AccessTools.Constructor(typeof(ChunkManager),Type.EmptyTypes),"ManagerCapacity");
   Patch(harmony,AccessTools.Method(typeof(ChunkManager),"Init"),"RingCapacity");
   harmony.Patch(AccessTools.Method(typeof(GameManager),"PlayerId"),postfix:new HarmonyMethod(typeof(NativeChunkStreaming),"Granted"));
   GameLog.Info("IWE_NATIVE_VIEW_POLICY maximum="+NativeViewPolicy.Maximum+" ringCapacity="+Rings()+" negotiation=server-authoritative reconnectRequired=true nativeQueues=unchanged");
  }
  private static void Patch(Harmony h,MethodBase target,string handler){RuntimeGuard.RequirePatchTarget(target);h.Patch(target,transpiler:new HarmonyMethod(typeof(NativeChunkStreaming),handler));}
  private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> source,int old,string method,int expected)
  {
   var code=source.ToList();int count=0;foreach(var i in code)if(i.LoadsConstant(old)){i.opcode=OpCodes.Call;i.operand=AccessTools.Method(typeof(NativeChunkStreaming),method);count++;}
   if(count!=expected)throw new InvalidOperationException("Unknown b10 native view IL: "+method+" expected "+expected+" found "+count);return code;
  }
  public static IEnumerable<CodeInstruction> ClientCap(IEnumerable<CodeInstruction> source){return Replace(source,12,"Maximum",1);}
  public static IEnumerable<CodeInstruction> ServerCap(IEnumerable<CodeInstruction> source){return Replace(source,12,"Maximum",2);}
  public static IEnumerable<CodeInstruction> ManagerCapacity(IEnumerable<CodeInstruction> source){return Replace(source,15,"Rings",3);}
  public static IEnumerable<CodeInstruction> RingCapacity(IEnumerable<CodeInstruction> source){return Replace(source,15,"Rings",2);}
  public static void Admit(ClientInfo __0,ref int __1)
  {
   if(!InfiniteNativeWorldAdapter.Enabled||__0==null)return;
   var world=GameManager.Instance.World;if(world==null)return;int occupied=0,count=0;
   foreach(var player in world.Players.list){if(player.entityId==__0.entityId||player.ChunkObserver==null)continue;occupied+=NativeViewPolicy.ObserverSquareUpperBound(Math.Max(4,Math.Min(64,player.ChunkObserver.viewDim)));count++;}
   int slots=Math.Max(1,Math.Min(64,GamePrefs.GetInt(EnumGamePrefs.ServerMaxPlayerCount)));int reserved=Math.Max(0,slots-count-1)*NativeViewPolicy.ObserverSquareUpperBound(4),requested=__1;
   __1=NativeViewPolicy.Admit(requested,GamePrefs.GetInt(EnumGamePrefs.ServerMaxAllowedViewDistance),occupied,reserved);
   GameLog.Info("IWE_NATIVE_VIEW_ADMISSION requested="+requested+" admitted="+__1+" occupiedUpperBound="+occupied+" reservedMinimum="+reserved+" globalObserverBudget="+NativeViewPolicy.TotalObserverBudget);
  }
  public static void Granted(int __3){GameLog.Info("IWE_NATIVE_VIEW_GRANTED requested="+GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance)+" granted="+__3+" observer="+GameUtils.GetViewDistance()+" maximum="+NativeViewPolicy.Maximum);}
 }
}
