// Development only. Names the functions behind a long frame of the main thread. Never part of a package.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Reflection;using System.Threading;using HarmonyLib;using InfiniteWorld.Terrain.Experiment;
public static class MainThreadProbe
{
 private sealed class Call{public MethodBase Method;public long Start;}
 private static int main;private static readonly Stack<Call> open=new Stack<Call>();private static readonly Dictionary<string,double> slowest=new Dictionary<string,double>();
 private static readonly string[] Names={"GameManager:gmUpdate","GameManager:UpdateTick","GameManager:updateTimeOfDay","GameManager:ReportUnusedAssets","MemoryPools:Cleanup","ThreadManager:UpdateMainThreadTasks","ChunkManager:DetermineChunksToLoad","ChunkManager:CopyChunksToUnity","ChunkManager:GroundAlignFrameUpdate",
  "ChunkManager:RemoveChunkObserver","ChunkManager:AddChunkObserver","World:OnUpdateTick","World:TickEntities","World:TickSleeperVolumes","World:updateChunkAddedRemovedCallbacks","World:GetHeight","World:SpawnEntityInWorld","EntityFactory:CreateEntity","AIDirector:Tick","DecoManager:UpdateTick","MultiBlockManager:MainThreadUpdate","WeatherManager:FrameUpdate","DynamicMeshManager:Update",
  "SpawnManagerBiomes:Update","ChunkCluster:AddChunkSync","ChunkCluster:RemoveChunk","Chunk:OnLoad","Chunk:OnUnload","AstarManager:UpdateGraphs","WaterSimulationNative:Update","WaterEvaporationManager:UpdateEvaporation"};
 public static void Install()
 {
  main=Thread.CurrentThread.ManagedThreadId;var h=new Harmony("iwe.native.probe.mainthread");int n=0;var pre=new HarmonyMethod(typeof(MainThreadProbe),"Begin");var post=new HarmonyMethod(typeof(MainThreadProbe),"End");
  IEnumerable<MethodInfo> targets=Names.Select(s=>{var p=s.Split(':');var t=AccessTools.TypeByName(p[0]);return t==null?null:AccessTools.GetDeclaredMethods(t).Where(m=>m.Name==p[1]&&!m.IsAbstract).ToArray();}).Where(m=>m!=null).SelectMany(m=>m)
   .Concat(AccessTools.GetDeclaredMethods(typeof(CoherentTerrainMod)).Where(m=>m.Name=="Update")).Concat(AccessTools.GetDeclaredMethods(typeof(AdvancedWorldAdapter)).Where(m=>m.Name=="BeginChunk")).Concat(AccessTools.GetDeclaredMethods(typeof(InfiniteNativeWorldAdapter)).Where(m=>m.Name=="Update"));
  // Not the generator: its functions run millions of times and the measurement itself would slow them down.
  targets=targets.Concat(new[]{typeof(InfiniteWorld.Core.IweInfiniteWorld)}.SelectMany(t=>AccessTools.GetDeclaredMethods(t)).Where(m=>!m.IsAbstract&&!m.IsSpecialName&&!m.IsGenericMethod))
   .Concat(AccessTools.GetDeclaredMethods(typeof(NativeServerProbe)).Where(m=>new[]{"Compare","Built","Mark","Spawn","Ground"}.Contains(m.Name)));
  // Everything the main update calls directly, and every mod function that the game calls once per frame.
  targets=targets.Concat(PatchProcessor.ReadMethodBody(AccessTools.Method(typeof(GameManager),"gmUpdate")).Select(p=>p.Value as MethodInfo).Where(m=>m!=null&&m.DeclaringType.Assembly==typeof(GameManager).Assembly&&!m.IsAbstract&&!m.IsGenericMethod&&!m.DeclaringType.IsGenericType&&!m.IsSpecialName))
   .Concat(AppDomain.CurrentDomain.GetAssemblies().Where(a=>a.GetName().Name.StartsWith("InfiniteWorld.")||a==typeof(MainThreadProbe).Assembly).SelectMany(a=>AccessTools.GetTypesFromAssembly(a)).SelectMany(t=>AccessTools.GetDeclaredMethods(t)).Where(m=>!m.IsAbstract&&m.GetParameters().Any(q=>q.ParameterType.IsByRef&&q.ParameterType.GetElementType().DeclaringType==typeof(ModEvents)))).Distinct();
  foreach(var m in targets){try{h.Patch(m,prefix:pre,finalizer:post);n++;}catch(Exception e){UnityEngine.Debug.Log("NATIVE_PROBE_TIMING skipped "+m.Name+" "+e.GetType().Name);}}
  UnityEngine.Debug.Log("NATIVE_PROBE_TIMING functions="+n);
 }
 public static void Begin(MethodBase __originalMethod,out bool __state){__state=Thread.CurrentThread.ManagedThreadId==main;if(__state)open.Push(new Call{Method=__originalMethod,Start=Stopwatch.GetTimestamp()});}
 public static void End(bool __state)
 {
  if(!__state)return;var c=open.Pop();double ms=(Stopwatch.GetTimestamp()-c.Start)*1000.0/Stopwatch.Frequency;if(ms<40&&open.Count>0||ms<20)return;string path=string.Join(">",open.Reverse().Select(o=>Name(o.Method)).Concat(new[]{Name(c.Method)}).ToArray());double old;
  if(!slowest.TryGetValue(path,out old)||ms>old)slowest[path]=ms;if(ms>250)UnityEngine.Debug.Log("NATIVE_PROBE_LONG ms="+ms.ToString("F0")+" "+path);
 }
 private static string Name(MethodBase m){return m.DeclaringType.Name+"."+m.Name;}
 /// <summary>The slowest functions since the last call.</summary>
 public static string Take(){string s=string.Join(" | ",slowest.OrderByDescending(p=>p.Value).Take(6).Select(p=>p.Key+"="+p.Value.ToString("F0")).ToArray());slowest.Clear();return s;}
}
