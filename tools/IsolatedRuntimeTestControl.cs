// Development/bootstrap process lifetime only; never part of a production mod.
using System;using System.IO;using UnityEngine;
public sealed class IsolatedRuntimeTestControl:IModApi {
 private DateTime stop=DateTime.MaxValue;private int seconds;
 public void InitMod(Mod mod){string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(Environment.GetEnvironmentVariable("IWE_ISOLATED_TEST_CONTROL")!="1"||root==null||!File.Exists(Path.Combine(root,".iwe-test-environment"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata"))||!int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds)||seconds<10||seconds>300)throw new InvalidOperationException("Explicit marked isolated process control required");if(Environment.GetEnvironmentVariable("IWE_TEST_CONTROL_ROLE")=="client")stop=DateTime.UtcNow.AddSeconds(seconds);else ModEvents.GameStartDone.RegisterHandler(Started);ModEvents.UnityUpdate.RegisterHandler(Update);}
 private void Started(ref ModEvents.SGameStartDoneData data){stop=DateTime.UtcNow.AddSeconds(seconds);}
 private void Update(ref ModEvents.SUnityUpdateData data){if(DateTime.UtcNow<stop)return;stop=DateTime.MaxValue;UnityEngine.Debug.Log("IWE_ISOLATED_TEST_CONTROL nativeQuit=true");Application.Quit();}
}
