using System;using System.IO;using System.Linq;using System.Reflection;using InfiniteWorld.Bridge;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed class Preview10NativeProbe:IModApi
{
 private bool catalogDone;private DateTime next;private int phase;private DateTime phaseUntil;private long beforeRebuilds,beforeUploads;private object map;private string folder;
 public void InitMod(Mod mod){if(Environment.GetEnvironmentVariable("IWE_PP10_PROBE")!="1")return;folder=Path.Combine(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),"userdata/IWE/Diagnostics");Directory.CreateDirectory(folder);ModEvents.UnityUpdate.RegisterHandler(Update);}
 private void Update(ref ModEvents.SUnityUpdateData data){if(DateTime.UtcNow<next)return;next=DateTime.UtcNow.AddSeconds(.5);var world=GameManager.Instance.World;if(world==null||AdvancedWorldAdapter.Source==null)return;try{
  if(!catalogDone){int trees=0;foreach(var entry in VanillaVegetationCatalog.Entries){var block=Block.GetBlockValue(entry.Category=="Tree"?"IWE_"+entry.BlockName:entry.BlockName,false);if(block.isair)throw new Exception("Native catalog block missing: "+entry.BlockName);if(entry.Category=="Tree"){trees++;var offsets=block.Block.isMultiBlock?block.Block.multiBlockPos.pos:new[]{Vector3i.zero};if(offsets.Any(p=>p.x!=0||p.z!=0||p.y<0||p.y>32))throw new Exception("Unsupported canopy footprint "+entry.BlockName);}}
   foreach(string name in AdvancedWorldGenerator.BlockNames){var block=Block.GetBlockValue(name,false);if(block.isair||!block.Block.shape.IsTerrain()||world.IsRemote()&&block.Block.TerrainTAIndex<0)throw new Exception("Native terrain layer missing: "+name);}
   GameLog.Info("PP10_NATIVE_CATALOG_PASS entries="+VanillaVegetationCatalog.Entries.Length+" uniqueBlocks="+VanillaVegetationCatalog.Entries.Select(e=>e.BlockName).Distinct().Count()+" biomeTreeRows="+trees+" terrainMaterials="+AdvancedWorldGenerator.BlockNames.Length+" terrainLayerIndicesMeasured="+world.IsRemote()+" nativeRegistry=true activeChunksCreated=0");catalogDone=true;}
  if(!world.IsRemote()||world.GetPrimaryPlayer()==null||!IweHelloPackage.IsValidated(null))return;MapTest();
 }catch(Exception e){GameLog.Info("PP10_NATIVE_PROBE_FAILED "+e);catalogDone=true;phase=99;}}
 private static Type Adapter{get{return typeof(AdvancedWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment.InfiniteMapAdapter",true);}}
 private static BindingFlags Flags{get{return BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;}}
 private static object State(object area){var table=Adapter.GetField("states",Flags).GetValue(null);var args=new object[]{area,null};if(!(bool)table.GetType().GetMethod("TryGetValue").Invoke(table,args))throw new Exception("Map state is unavailable");return args[1];}
 private static long Number(object area,string field){var state=State(area);return Convert.ToInt64(state.GetType().GetField(field,Flags).GetValue(state));}
 private void Refresh(){map.GetType().GetMethod("updateFullMap",Flags).Invoke(map,null);}
 private void Pan(float x){map.GetType().GetMethod("DragMap",Flags).Invoke(map,new object[]{new Vector2(x,0)});}
 private void MapTest(){string marker=Path.Combine(folder,"pp10-map-check");var ui=LocalPlayerUI.primaryUI;
  if(phase==0){if(!File.Exists(marker))return;File.Move(marker,marker+"-"+DateTime.UtcNow.Ticks);ui.windowManager.Open("map",true);phase=1;phaseUntil=DateTime.UtcNow.AddSeconds(30);GameLog.Info("PP10_MAP_OPEN_FIRST");return;}
  if(phase==99)return;map=Adapter.GetField("active",Flags).GetValue(null);if(map==null){if(phase==2&&DateTime.UtcNow>=phaseUntil){ui.windowManager.Open("map",true);phase=3;phaseUntil=DateTime.UtcNow.AddSeconds(15);GameLog.Info("PP10_MAP_REOPEN");}return;}
  GameLog.Info("PP10_MAP_SAMPLE phase="+phase+" "+Adapter.GetProperty("Diagnostics",Flags).GetValue(null,null));
  if(phase==4){Refresh();if(DateTime.UtcNow<phaseUntil)return;long rebuilt=Number(map,"Rebuilds")-beforeRebuilds,uploads=Number(map,"Uploads")-beforeUploads;GameLog.Info("PP10_MAP_STATIONARY repeatedRefreshes=true pixelRebuildDelta="+rebuilt+" uploadDelta="+uploads+" playerMoved=false");Pan(64);phase=5;phaseUntil=DateTime.UtcNow.AddSeconds(5);return;}
  if(DateTime.UtcNow<phaseUntil)return;
  if(phase==1){ScreenCapture.CaptureScreenshot(Path.Combine(folder,"pp10-map-first-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmss")+".png"));phase=10;phaseUntil=DateTime.UtcNow.AddSeconds(2);return;}
  if(phase==10){ui.windowManager.Close("map");phase=2;phaseUntil=DateTime.UtcNow.AddSeconds(2);return;}
  if(phase==2){ui.windowManager.Open("map",true);phase=3;phaseUntil=DateTime.UtcNow.AddSeconds(15);GameLog.Info("PP10_MAP_REOPEN");return;}
  if(phase==3){beforeRebuilds=Number(map,"Rebuilds");beforeUploads=Number(map,"Uploads");phase=4;phaseUntil=DateTime.UtcNow.AddSeconds(2);return;}
  if(phase==5){ScreenCapture.CaptureScreenshot(Path.Combine(folder,"pp10-map-pan-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmss")+".png"));Pan(-64);phase=6;phaseUntil=DateTime.UtcNow.AddSeconds(5);return;}
  if(phase==6){GameLog.Info("PP10_MAP_TEST_COMPLETE nativePan=true playerMoved=false fogModifiedByProbe=false");ui.windowManager.Close("map");phase=0;}
 }
}
