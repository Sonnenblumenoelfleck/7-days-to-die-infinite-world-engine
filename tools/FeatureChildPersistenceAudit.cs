// Test-only auxiliary mod, installed only into an explicitly marked disposable root.
using InfiniteWorld.Bridge;using System;using System.IO;using System.Collections.Generic;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;
public sealed class FeatureChildPersistenceAudit:IModApi
{
 private string root;private bool started,finished;private List<PlannedDecoration> targets;private readonly HashSet<string> checkedIds=new HashSet<string>();
 public void InitMod(Mod mod){if(Environment.GetEnvironmentVariable("IWE_FEATURE_CHILD_AUDIT")!="1")return;root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata")))throw new InvalidOperationException("Disposable test root required");ModEvents.GameStartDone.RegisterHandler(Start);ModEvents.UnityUpdate.RegisterHandler(Update);}
 private void Start(ref ModEvents.SGameStartDoneData data){started=true;}
 private void Update(ref ModEvents.SUnityUpdateData data)
 {
  if(!started||finished||AdvancedWorldAdapter.Source==null||GameManager.Instance.World==null||GameManager.Instance.World.ChunkCache==null)return;
  try{
   if(targets==null){targets=new List<PlannedDecoration>();var ids=new HashSet<string>();for(int b=0;b<4;b++)ids.Add(File.ReadAllText(Path.Combine(root,"userdata/IWE/preview-felled-"+b)));var planner=new IweDecorationPlanner(AdvancedWorldAdapter.Source);for(int z=-8192;z<=8192&&targets.Count<4;z+=64)for(int x=-8192;x<=8192&&targets.Count<4;x+=64)foreach(var p in planner.Plan(x,z,32,32,DecorationLayer.Canopy))if(ids.Contains(p.Id))targets.Add(p);if(targets.Count!=4)throw new InvalidOperationException("Persisted probe anchor identities unavailable");}
   foreach(var p in targets){if(checkedIds.Contains(p.Id))continue;int cx=(int)CoordinateConverter.FloorDivide(p.X,16),cz=(int)CoordinateConverter.FloorDivide(p.Z,16);var chunk=GameManager.Instance.World.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(cx,cz));if(chunk==null||chunk.NeedsDecoration||chunk.InProgressRegeneration||chunk.InProgressUnloading)continue;int x=(int)(p.X-cx*16L),z=(int)(p.Z-cz*16L);var block=Block.GetBlockValue("IWE_"+p.BlockName,false);if(block.isair||!block.Block.isMultiBlock)throw new InvalidOperationException("Native multiblock fixture missing");foreach(var offset in block.Block.multiBlockPos.pos)if(!chunk.GetBlock(x,p.Y+offset.y,z).isair)throw new InvalidOperationException("Persisted orphan child at "+p.Id+" offset="+offset.y);checkedIds.Add(p.Id);}
   if(checkedIds.Count==4){finished=true;GameLog.Info("IWE_CHILD_PERSISTENCE_AUDIT sites=4 allNativeChildrenAir=true nativeReload=true graphicsTested=false");}
  }catch(Exception error){finished=true;new GameLog().Error("IWE_CHILD_PERSISTENCE_FAILED",error);}
 }
}
