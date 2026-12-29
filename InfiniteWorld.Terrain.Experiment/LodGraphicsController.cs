#if IWE_TERRAIN_CLIENT
using System;
using InfiniteWorld.Generation;
using InfiniteWorld.Terrain.Experiment;

// Resolved through b10 ReflectionHelpers.GetTypeWithPrefix and assembly qualification.
public sealed class XUiC_IweLodSettings : XUiController
{
 private string statusKey="iweLodNote";private bool loading;private LodGraphicsSettings draft;
 private XUiC_ComboBoxList<string> profile,radius,geometry,material,workers,uploads,cache,tiles,objects,nativeDistance,targetFps,buildings,shadows,transition,haze,nearDetail;
 private XUiC_ComboBoxBool enabled;private int nativeDraft;
 public override void Init()
 {
  base.Init();nativeDraft=GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance);enabled=(XUiC_ComboBoxBool)GetChildById("iweEnabled");
  profile=Combo("iweProfile");radius=Combo("iweRadius");geometry=Combo("iweGeometry");material=Combo("iweMaterial");workers=Combo("iweWorkers");uploads=Combo("iweUploads");cache=Combo("iweCache");tiles=Combo("iweTiles");objects=Combo("iweObjects");nativeDistance=Combo("iweNativeDistance");targetFps=Combo("iweTargetFps");buildings=Combo("iweBuildings");shadows=Combo("iweShadows");transition=Combo("iweTransition");haze=Combo("iweHaze");nearDetail=Combo("iweNearDetail");
  nativeDistance.OnValueChanged+=(sender,oldValue,newValue)=>{if(loading)return;nativeDraft=NativeViewPolicy.Validate(nativeDistance.SelectedIndex+NativeViewPolicy.Minimum);var entry=NativeViewEntry();if(entry!=null)entry.CurrentValue=nativeDistance.SelectedIndex;};
  profile.OnValueChanged+=(sender,oldValue,newValue)=>{if(loading)return;if(newValue!="Custom"){bool on=enabled.Value;draft=LodGraphicsSettings.Preset(newValue);draft.Enabled=on;Populate();}};
  foreach(var combo in new[]{radius,geometry,material,uploads,cache,tiles,objects,buildings,shadows,transition,nearDetail})combo.OnValueChanged+=(sender,oldValue,newValue)=>{if(!loading){loading=true;profile.SelectedIndex=4;loading=false;}};
  ((XUiC_SimpleButton)GetChildById("iweRegenerate")).OnPressed+=(sender,button)=>{ProceduralDistantRenderer.RegenerateLoaded();IsDirty=true;};
  ((XUiC_SimpleButton)GetChildById("iweApply")).OnPressed+=(sender,button)=>{
   try{Read();LodClientSettings.Apply(draft);var nativeEntry=NativeViewEntry();if(nativeEntry!=null)nativeEntry.ApplySelection();GamePrefs.Set(EnumGamePrefs.OptionsGfxViewDistance,NativeViewPolicy.Validate(nativeDraft));GamePrefs.Instance.Save();NativeViewChange.Request(nativeDraft);statusKey="iweLodSaved";IsDirty=true;Populate();}
   catch(Exception error){statusKey="iweLodSaveFailed";IsDirty=true;new InfiniteWorld.Bridge.GameLog().Error("IWE_LOD_SETTINGS_SAVE_FAILED",error);}
  };
 }
 private XUiC_OptionEntryGamePrefIntIndex NativeViewEntry(){return WindowGroup.Controller.GetChildById("ViewDistance") as XUiC_OptionEntryGamePrefIntIndex;}
 private XUiC_ComboBoxList<string> Combo(string id){return (XUiC_ComboBoxList<string>)GetChildById(id);}
 public override void Update(float dt){base.Update(dt);IsDirty=true;}
 public override void OnOpen(){base.OnOpen();draft=LodClientSettings.Current;nativeDraft=GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance);Populate();}
 private void Populate()
 {
  loading=true;try{
   nativeDistance.SelectedIndex=Math.Max(0,Math.Min(NativeViewPolicy.Maximum-NativeViewPolicy.Minimum,nativeDraft-NativeViewPolicy.Minimum));
   enabled.Value=draft.Enabled;profile.SelectedIndex=Array.IndexOf(new[]{"Performance","Balanced","Quality","Ultra","Custom"},draft.Profile);
   radius.SelectedIndex=Array.IndexOf(new[]{1024,2048,4096,8192,16384},draft.Radius);
   geometry.SelectedIndex=draft.Geometry;material.SelectedIndex=draft.Material;
   targetFps.SelectedIndex=Array.IndexOf(new[]{30,60,90,120,144},draft.TargetFps);if(targetFps.SelectedIndex<0)targetFps.SelectedIndex=5;
   workers.SelectedIndex=draft.AutoWorkers?draft.GenerationPerformance:draft.Workers+3;uploads.SelectedIndex=draft.Uploads-1;
   cache.SelectedIndex=Array.IndexOf(new[]{32,64,128,192,256,512},draft.CacheTiles);
   tiles.SelectedIndex=draft.TileBudget==128?0:1;objects.SelectedIndex=draft.Objects;buildings.SelectedIndex=draft.Buildings;shadows.SelectedIndex=draft.Shadows;transition.SelectedIndex=draft.Transition;haze.SelectedIndex=draft.Haze;nearDetail.SelectedIndex=draft.NearDetail;
  }finally{loading=false;}
 }
 public override bool GetBindingValueInternal(ref string value,string bindingName)
 {
  if(bindingName=="iweStatus"){value="Native requested="+GamePrefs.GetInt(EnumGamePrefs.OptionsGfxViewDistance)+" activeObserver="+(GameManager.Instance!=null&&GameManager.Instance.World!=null&&GameManager.Instance.World.GetPrimaryPlayer()!=null&&GameManager.Instance.World.GetPrimaryPlayer().ChunkObserver!=null?GameManager.Instance.World.GetPrimaryPlayer().ChunkObserver.viewDim.ToString():"not joined")+" granted="+(GameManager.Instance!=null&&GameManager.Instance.World!=null&&GameManager.Instance.World.GetPrimaryPlayer()!=null?GameUtils.GetViewDistance().ToString():"not joined")+" supported=4..64 (the server decides; applies at once in an IWE world). Larger radius increases CPU/RAM/chunk requests quadratically | "+ProceduralDistantRenderer.RegenerationStatus+" | "+Localization.Get(LodClientSettings.DebugOverrides?"iweLodDebug":statusKey);return true;}
  return base.GetBindingValueInternal(ref value,bindingName);
 }
 private void Read()
 {
  draft=new LodGraphicsSettings{Enabled=enabled.Value,Profile=profile.Value,
   Radius=new[]{1024,2048,4096,8192,16384}[radius.SelectedIndex],Geometry=geometry.SelectedIndex,Material=material.SelectedIndex,
   AutoWorkers=workers.SelectedIndex<4,GenerationPerformance=workers.SelectedIndex<4?workers.SelectedIndex:1,TargetFps=targetFps.SelectedIndex<5?new[]{30,60,90,120,144}[targetFps.SelectedIndex]:draft.TargetFps,Workers=workers.SelectedIndex<4?2:workers.SelectedIndex-3,Uploads=uploads.SelectedIndex+1,CacheTiles=new[]{32,64,128,192,256,512}[cache.SelectedIndex],TileBudget=tiles.SelectedIndex==0?128:256,Objects=objects.SelectedIndex,Buildings=buildings.SelectedIndex,Shadows=shadows.SelectedIndex,Transition=transition.SelectedIndex,Haze=haze.SelectedIndex,NearDetail=nearDetail.SelectedIndex};draft.Validate();
 }
}
#endif
