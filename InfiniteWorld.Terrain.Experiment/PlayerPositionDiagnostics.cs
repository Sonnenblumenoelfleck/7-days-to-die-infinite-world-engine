using System;
using System.Reflection;
using System.IO;
using HarmonyLib;
using InfiniteWorld.Bridge;
using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 // The native player file remains the single authoritative position store.
 public static class PlayerPositionDiagnostics
 {
  private static bool enabled;private static readonly object gate=new object();private static readonly System.Collections.Generic.Dictionary<string,long> next=new System.Collections.Generic.Dictionary<string,long>();
  public static void Install(Harmony harmony)
  {
   enabled=Environment.GetEnvironmentVariable("IWE_PLAYER_DIAGNOSTICS")=="1";
   if(!enabled)return;
   foreach(string name in new[]{"Load","Save","FromPlayer","ToPlayer"}){
    var target=typeof(PlayerDataFile).GetMethod(name,BindingFlags.Instance|BindingFlags.Public);RuntimeGuard.RequirePatchTarget(target);
    var handler=typeof(PlayerPositionDiagnostics).GetMethod("Observe");harmony.Patch(target,postfix:new HarmonyMethod(handler));BoundaryDiagnostics.Audit(target,handler);
   }
  }
  public static void Probe(World world)
  {
   string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(Environment.GetEnvironmentVariable("IWE_M7_PLAYER_PROBE")!="1")return;
   string input=Path.Combine(root,"fixtures/player.ttp");if(!File.Exists(input))throw new InvalidOperationException("M7 native profile probe requires a copied, isolated player fixture.");
   string path=Path.Combine(root,"userdata/IWE/M7PlayerProbe");Directory.CreateDirectory(path);File.Copy(input,Path.Combine(path,"probe.ttp"),true);
   var data=new PlayerDataFile();data.Load(path,"probe");if(!data.bLoaded)throw new InvalidOperationException("Native player fixture did not load.");
   foreach(float x in new[]{2050f,3000f,6144f,-6144f}){var p=new Vector3(x,100.25f,-3000.5f);data.ecd.pos=p;data.ecd.rot=new Vector3(0,123.5f,0);data.Save(path,"probe");var read=new PlayerDataFile();read.Load(path,"probe");if(!read.bLoaded||read.ecd.pos!=p||read.ecd.rot!=data.ecd.rot||world.ClampToValidWorldPos(p)!=p)throw new InvalidOperationException("M7 native position/rotation roundtrip or scoped clamp failed.");}
   foreach(float y in new[]{-10f,300f,1024f}){var airborne=new Vector3(-12000,y,14000);var restored=world.ClampToValidWorldPos(airborne);if(restored.x!=airborne.x||restored.z!=airborne.z||restored.y<1||restored.y>254)throw new InvalidOperationException("Airborne spawn lost horizontal region");}
   GameLog.Info("M7_PLAYER_NATIVE_PROBE positions=4 nativeSaveLoad=true orientation=true clamp=true realRejoin=false");
  }
  public static void Observe(PlayerDataFile __instance,MethodBase __originalMethod)
  {if(__instance.ecd!=null)Note("native-profile-"+__originalMethod.Name,__instance.ecd.pos);}
  public static void Note(string stage,Vector3 position)
  {string world=InfiniteNativeWorldAdapter.BoundWorldId;if(!enabled||world==null)return;lock(gate){long tick;if(next.TryGetValue(stage,out tick)&&DateTime.UtcNow.Ticks<tick)return;next[stage]=DateTime.UtcNow.AddSeconds(2).Ticks;}GameLog.Info("M7_PLAYER stage="+stage+" world="+world+" position="+position.ToString("F3")+" storage=native-float32 globalMapping=identity orientation=native-unchanged");}
 }
}
