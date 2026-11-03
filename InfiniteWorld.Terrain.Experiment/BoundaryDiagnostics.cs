using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using InfiniteWorld.Bridge;
using InfiniteWorld.Core;
using UnityEngine;

namespace InfiniteWorld.Terrain.Experiment
{
 // Observers never modify arguments, return values or execution of an engine method.
 internal static class BoundaryDiagnostics
 {
  private sealed class Counter { public long Calls,Next; }
  private static readonly Dictionary<string,Counter> counters=new Dictionary<string,Counter>();
  private static readonly object gate=new object();
  private static readonly Stopwatch clock=Stopwatch.StartNew();
  public static bool Enabled{get;private set;}
  public static void Trace(string key,Func<string> details)
  {
   if(!Enabled||key!="update"&&!InfiniteNativeWorldAdapter.DiagnosticWorldIdentity)return;long count;
   lock(gate){Counter c;if(!counters.TryGetValue(key,out c)){if(counters.Count>=32)return;c=new Counter();counters.Add(key,c);}count=++c.Calls;if(clock.ElapsedMilliseconds<c.Next)return;c.Next=clock.ElapsedMilliseconds+2000;}
   // A failed observer must not alter the original operation.
   try{GameLog.Info("BOUNDARY_DIAG role="+RuntimeGuard.Current.Role+" event="+key+" calls="+count+" "+details());}catch{ }
  }
  public static void Audit(MethodBase target,MethodInfo expected)
  {
   var info=Harmony.GetPatchInfo(target);
   if(info==null||!info.Prefixes.Concat(info.Postfixes).Any(p=>p.owner=="iwe.coherent.v2"&&p.PatchMethod==expected))throw new InvalidOperationException("Boundary patch installation missing: "+target);
   GameLog.Info("BOUNDARY_PATCH role="+RuntimeGuard.Current.Role+" build="+BuildIdentity.Id+" guard=verified target="+target.DeclaringType.FullName+"."+target.Name+" token=0x"+target.MetadataToken.ToString("x8")+" prefixes="+Describe(info.Prefixes)+" postfixes="+Describe(info.Postfixes)+" transpilers="+Describe(info.Transpilers));
  }
  private static string Describe(IEnumerable<Patch> patches){return string.Join(",",patches.Select(p=>p.owner+":"+p.PatchMethod.DeclaringType.FullName+"."+p.PatchMethod.Name).ToArray());}
  private static string Hash(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
  public static void Install(string root,IweWorldDefinition definition,Harmony harmony)
  {
   // Install is called only after the marked, independent b10 IWE world and experiment have passed their guards.
   foreach(var assembly in new[]{typeof(BoundaryDiagnostics).Assembly,typeof(IwePlayablePackage).Assembly,typeof(IweInfiniteWorld).Assembly})GameLog.Info("BOUNDARY_BINARY role="+RuntimeGuard.Current.Role+" build="+BuildIdentity.Id+" path="+assembly.Location+" sha256="+Hash(assembly.Location)+" mvid="+assembly.ManifestModule.ModuleVersionId);
   foreach(string name in new[]{"InfiniteWorldEngine","ZZ_InfiniteWorldTerrain"}){string path=Path.Combine(root,"runtime/Mods",name,"ModInfo.xml");GameLog.Info("BOUNDARY_MODINFO role="+RuntimeGuard.Current.Role+" path="+path+" sha256="+Hash(path));}
   GameLog.Info("BOUNDARY_CONTEXT role="+RuntimeGuard.Current.Role+" root="+root+" world="+definition.Id+" profile="+definition.ProfileFingerprint);
   Enabled=Environment.GetEnvironmentVariable("IWE_BOUNDARY_DIAGNOSTICS")=="1";
   if(!Enabled)return;
   Observe(harmony,typeof(World),"CanPlaceBlockAt",new[]{typeof(Vector3i),typeof(PersistentPlayerData),typeof(bool)},"WorldPlacement",false);
   Observe(harmony,typeof(Block),"CanPlaceBlockAt",new[]{typeof(WorldBase),typeof(Vector3i),typeof(BlockValue),typeof(bool)},"BlockPlacement",false);
   Observe(harmony,typeof(World),"SetBlocksRPC",new[]{typeof(List<BlockChangeInfo>)},"WorldRpc",true);
   Observe(harmony,typeof(NetPackageSetBlock),"ProcessPackage",new[]{typeof(World),typeof(GameManager)},"Invocation",true);
   Observe(harmony,typeof(GameManager),"ChangeBlocks",new[]{typeof(PlatformUserIdentifierAbs),typeof(List<BlockChangeInfo>)},"BlockMutation",false);
   Observe(harmony,typeof(EntityPlayer),"CheckPosition",Type.EmptyTypes,"PositionBefore",true);
   Observe(harmony,typeof(EntityPlayer),"CheckPosition",Type.EmptyTypes,"PositionAfter",false);
   Observe(harmony,typeof(NetPackageEntityPosAndRot),"ProcessPackage",new[]{typeof(World),typeof(GameManager)},"Invocation",true);
#if IWE_TERRAIN_CLIENT
   Observe(harmony,typeof(BlockToolSelection),"ExecuteUseAction",new[]{typeof(ItemInventoryData),typeof(bool),typeof(GameManager).Assembly.GetType("PlayerActionsLocal",true)},"Decision",false);
   Observe(harmony,typeof(BlockToolSelection),"PlaceBlock",new[]{typeof(ItemInventoryData),typeof(BlockPlacement.Result),typeof(ItemInventoryData),typeof(Block),typeof(BlockValue)},"Decision",false);
   Observe(harmony,typeof(ItemActionPlaceAsBlock),"ExecuteAction",new[]{typeof(ItemActionData),typeof(bool)},"Invocation",true);
   Observe(harmony,typeof(GameManager),"ShowTooltip",new[]{typeof(EntityPlayerLocal),typeof(string),typeof(bool),typeof(bool),typeof(float)},"Tooltip",true);
   Observe(harmony,typeof(vp_FPController),"AddForce",new[]{typeof(float),typeof(float),typeof(float)},"Force",true);
#endif
   GameLog.Info("BOUNDARY_DIAGNOSTICS_ENABLED role="+RuntimeGuard.Current.Role+" decisionsUnchanged=true intervalMs=2000 maxCounters=32");
  }
  private static void Observe(Harmony h,Type type,string name,Type[] args,string handler,bool prefix)
  {
   var target=type.GetMethod(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,args,null);RuntimeGuard.RequirePatchTarget(target);
   var method=typeof(BoundaryDiagnostics).GetMethod(handler,BindingFlags.Public|BindingFlags.Static);var patch=new HarmonyMethod(method);h.Patch(target,prefix:prefix?patch:null,postfix:prefix?null:patch);Audit(target,method);
  }
  private static string Context(){var w=GameManager.Instance.World;var p=w==null?null:w.GetPrimaryPlayer();return "owned="+InfiniteNativeWorldAdapter.DiagnosticScope+" player="+(p==null?"unavailable":p.position.ToString());}
  private static string Changes(List<BlockChangeInfo> changes){return "count="+(changes==null?0:changes.Count)+" first="+(changes==null||changes.Count==0?"none":changes[0].blockValueRef.BlockPosition.ToString());}
  public static void WorldRpc(List<BlockChangeInfo> __0){Trace("World.SetBlocksRPC",()=>Changes(__0)+" "+Context());}
  public static void BlockMutation(List<BlockChangeInfo> __1){Trace("GameManager.ChangeBlocks",()=>Changes(__1)+" stage=returned-original-body "+Context());}
  public static void Invocation(MethodBase __originalMethod){Trace(__originalMethod.DeclaringType.Name+"."+__originalMethod.Name,()=>Context());}
  public static void Decision(MethodBase __originalMethod,bool __result){Trace(__originalMethod.DeclaringType.Name+"."+__originalMethod.Name,()=>"accepted="+__result+" "+Context());}
  public static void WorldPlacement(Vector3i __0,bool __result){Trace("world-placement",()=>"position="+__0+" accepted="+__result+" "+Context());}
  public static void BlockPlacement(Vector3i __1,bool __result){Trace("block-placement",()=>"position="+__1+" accepted="+__result+" "+Context());}
  public static void PositionBefore(EntityPlayer __instance,out Vector3 __state){__state=__instance.position;}
  public static void PositionAfter(EntityPlayer __instance,Vector3 __state){if(__instance.position!=__state)Trace("position-correction",()=>"before="+__state+" after="+__instance.position+" "+Context());}
#if IWE_TERRAIN_CLIENT
  public static void Tooltip(string __1){if(__1==Localization.Get("ttWorldEnd"))Trace("end-of-world-tooltip",()=>"key=ttWorldEnd "+Context());}
  public static void Force(){Trace("force",()=>"boundaryCaller="+new StackTrace().GetFrames().Any(f=>f.GetMethod().DeclaringType==typeof(EntityPlayerLocal)&&f.GetMethod().Name=="WorldBoundsUpdate")+" "+Context());}
#endif
 }
}
