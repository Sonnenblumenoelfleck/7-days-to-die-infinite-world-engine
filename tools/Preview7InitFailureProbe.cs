// Explicit negative integration fixture. Never included in the client ZIP.
using System;using System.IO;using HarmonyLib;using InfiniteWorld.Bridge;using InfiniteWorld.Terrain.Experiment;
public sealed class Preview7InitFailureProbe:IModApi
{
 public void InitMod(Mod mod){if(Environment.GetEnvironmentVariable("IWE_PP7_ABORT_TERRAIN")!="1")return;string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(root==null||!File.Exists(Path.Combine(root,".iwe-test-environment")))throw new InvalidOperationException("Isolated failure fixture required");new Harmony("iwe.test.pp7.abort.init").Patch(typeof(CoherentTerrainMod).GetMethod("InitMod"),prefix:new HarmonyMethod(typeof(Preview7InitFailureProbe),"Abort"));GameLog.Info("PP7_INIT_FAILURE_FIXTURE_ARMED expectedHandshakeRejection=true");}
 public static void Abort(){throw new InvalidOperationException("Intentional isolated terrain initialization failure");}
}
