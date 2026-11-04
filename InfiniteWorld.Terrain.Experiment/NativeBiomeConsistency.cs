using System;using System.Reflection;using HarmonyLib;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Chunk voxel metadata is authoritative, including persisted chunks. Vanilla's
 // uninitialized atmosphere channel must not label native snow as pine forest.
 public static class NativeBiomeConsistency
 {
  public static void Install(Harmony harmony){if(!AdvancedWorldAdapter.Enabled)return;var method=typeof(Chunk).GetMethod("GetBiomeIntensity",new[]{typeof(int),typeof(int)});RuntimeGuard.RequirePatchTarget(method);harmony.Patch(method,prefix:new HarmonyMethod(typeof(NativeBiomeConsistency).GetMethod("Intensity")));}
  public static bool Intensity(Chunk __instance,int __0,int __1,ref BiomeIntensity __result)
  {
   if(!AdvancedWorldAdapter.Enabled||!InfiniteNativeWorldAdapter.DiagnosticScope||__0<0||__0>15||__1<0||__1>15)return true;
   var world=GameManager.Instance.World;if(world==null||!object.ReferenceEquals(world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(__instance.X,__instance.Z)),__instance))return true;
   byte id=__instance.GetBiomeId(__0,__1);if(id!=1&&id!=3&&id!=5&&id!=8)return true;
   __result=new BiomeIntensity(id);return false;
  }
 }
}
