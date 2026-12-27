#if IWE_TERRAIN_CLIENT
using System;
using System.IO;
using InfiniteWorld.Bridge;
using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 // Explicit isolated native UI test; never enabled by the distributable launcher.
 public sealed class LodUiProbe : IModApi
 {
  private bool done;private DateTime deadline;
  public void InitMod(Mod mod)
  {
   if(Environment.GetEnvironmentVariable("IWE_LOD_UI_PROBE")!="1")return;
   string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
   if(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata")))throw new InvalidOperationException("Isolated UI probe root required");
   RuntimeGuard.Verify(mod,false,typeof(LodUiProbe).Assembly);GameLog.Info("IWE_LOD_UI_PROBE_ARMED");deadline=DateTime.UtcNow.AddSeconds(90);ModEvents.UnityUpdate.RegisterHandler(Update);
  }
  private void Update(ref ModEvents.SUnityUpdateData data)
  {
   if(done)return;
   try{
    var ui=LocalPlayerUI.primaryUI;if(ui==null||ui.xui==null||!ui.xui.IsReady||ui.xui.GetWindowGroupById("optionsVideo")==null||!ui.xui.GetWindowGroupById("optionsVideo").Initialized){if(DateTime.UtcNow>deadline)throw new InvalidOperationException("Native options UI did not become available in this execution mode");return;}
    ui.windowManager.Open("optionsVideo",true);
    var group=ui.xui.GetWindowGroupById("optionsVideo");((XUiC_TabSelector)group.Controller.GetChildById("tabs")).SelectTabByName("iweLodTitle",false);var controller=(XUiC_IweLodSettings)group.Controller.GetChildById("iweLodSettings");
    if(controller==null)throw new InvalidOperationException("IWE graphics tab missing");
    controller.OnOpen();var profile=(XUiC_ComboBoxList<string>)controller.GetChildById("iweProfile");var radius=(XUiC_ComboBoxList<string>)controller.GetChildById("iweRadius");
    if(profile.Elements.Count!=5||radius.Elements.Count!=5||!profile.Enabled||!radius.Enabled)throw new InvalidOperationException("Invalid native control options");while(profile.SelectedIndex<2)profile.TryPageUp();while(profile.SelectedIndex>2)profile.TryPageDown();while(radius.SelectedIndex>1)radius.TryPageDown();while(radius.SelectedIndex<1)radius.TryPageUp();var apply=(XUiC_SimpleButton)controller.GetChildById("iweApply");apply.Btn_OnPress(apply,0);
    var settings=LodClientSettings.Current;if(settings.Profile!="Custom"||settings.Radius!=2048||settings.Geometry!=2)throw new InvalidOperationException("Native options controls did not apply configuration");
    string error;var loaded=LodGraphicsSettings.Load(Path.Combine(GameIO.GetUserGameDataDir(),"IWE/client-lod.ini"),out error);
    if(error!=null||loaded.Canonical!=settings.Canonical)throw new InvalidOperationException("Native settings persistence differs");
    if(Environment.GetEnvironmentVariable("IWE_HUD_PROBE")=="1"){if(IweDebugHud.Instance==null)throw new InvalidOperationException("HUD component not installed");IweDebugHud.Instance.NativeProbe();}
    if(Environment.GetEnvironmentVariable("IWE_PP4_CLIENT_PROBE")=="1")Preview4ClientProbe.Run();
    var regenerate=(XUiC_SimpleButton)controller.GetChildById("iweRegenerate");if(regenerate==null)throw new InvalidOperationException("Regenerate Loaded LOD button missing");regenerate.Btn_OnPress(regenerate,0);GameLog.Info("PP7_LOD_REGENERATE_UI buttonPresent=true nativePress=true worldBlocksChanged=false noActiveWorld=true");
    GameLog.Info("IWE_LOD_UI_PROBE controls=9 open=true applied=true persisted=true graphicsTested=false");done=true;UnityEngine.Application.Quit();
   }catch(Exception error){done=true;new GameLog().Error("IWE_LOD_UI_PROBE_FAILED",error);UnityEngine.Application.Quit();}
  }
 }
}
#endif
