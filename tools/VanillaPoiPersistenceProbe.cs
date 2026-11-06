// Explicit disposable-world DamageBlock API audit, not normal mouse gameplay.
using System;using System.IO;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Bridge;using InfiniteWorld.Terrain.Experiment;
public sealed class VanillaPoiPersistenceProbe:IModApi
{
 private bool started,done;private string root;
 public void InitMod(Mod mod){if(Environment.GetEnvironmentVariable("IWE_PP3_POI_PERSISTENCE")!="1")return;root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");if(root==null||!File.Exists(Path.Combine(root,".iwe-test-environment")))throw new InvalidOperationException("Disposable root required");ModEvents.GameStartDone.RegisterHandler(Start);ModEvents.UnityUpdate.RegisterHandler(Update);}
 private void Start(ref ModEvents.SGameStartDoneData d){started=true;}
 private void Update(ref ModEvents.SUnityUpdateData d)
 {
  if(!started||done)return;var world=GameManager.Instance.World;if(world==null||world.ChunkCache==null||InfiniteNativeWorldAdapter.Current==null)return;
  var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;if(provider==null)return;PrefabInstance poi;lock(provider.prefabDecorator.listsLock)poi=provider.prefabDecorator.allPrefabs.FirstOrDefault(p=>p.location.Name=="remnant_oldwest_03");if(poi==null)return;
  var model=InfiniteNativeWorldAdapter.Current.Model;var center=IweInfiniteWorld.ChunkAt(new WorldPosition(poi.boundingBoxPosition.x+4,poi.boundingBoxPosition.z+4));if(model==null||!model.NeighborhoodReady(center,2))return;
  try{string marker=Path.Combine(root,"userdata/IWE/pp3-poi-destroyed.txt");if(File.Exists(marker)){var v=File.ReadAllText(marker).Split(',');var pos=new Vector3i(int.Parse(v[0]),int.Parse(v[1]),int.Parse(v[2]));if(!world.GetBlock(pos).isair)throw new InvalidOperationException("Destroyed original prefab block regenerated");done=true;GameLog.Info("PP3_POI_PERSISTENCE restoredAir=true nativeFinder=true normalMouseInteraction=false pos="+pos);return;}
   int tileBlocks=0,tileEntities=0,lootBlocks=0;Vector3i? target=null;
   for(int z=0;z<poi.boundingBoxSize.z;z++)for(int x=0;x<poi.boundingBoxSize.x;x++)for(int y=0;y<poi.boundingBoxSize.y;y++){var pos=poi.boundingBoxPosition+new Vector3i(x,y,z);var b=world.GetBlock(pos);if(b.isair||b.ischild)continue;if(b.Block.HasTileEntity){tileBlocks++;if(world.GetTileEntity(pos)!=null)tileEntities++;}if(b.Block.GetType().Name.IndexOf("Loot",StringComparison.OrdinalIgnoreCase)>=0)lootBlocks++;if(target==null&&!b.isTerrain&&!b.Block.HasTileEntity&&!b.Block.isMultiBlock&&b.Block.MaxDamage>0&&b.Block.blockMaterial.CanDestroy&&b.type==poi.prefab.GetBlock(x,y,z).type)target=pos;}
   if(tileBlocks!=tileEntities)throw new InvalidOperationException("Native prefab tile entity missing");if(target==null)throw new InvalidOperationException("No destructible original prefab block fixture");var block=world.GetBlock(target.Value);block.Block.DamageBlock(world,new BlockValueRef(target.Value),block,block.Block.MaxDamage+1,-1,null,false,false);if(!world.GetBlock(target.Value).isair)throw new InvalidOperationException("Original prefab DamageBlock did not destroy block");provider.SaveAll();File.WriteAllText(marker,target.Value.x+","+target.Value.y+","+target.Value.z);done=true;GameLog.Info("PP3_POI_PERSISTENCE destroyed=true api=DamageBlock saved=true normalMouseInteraction=false pos="+target.Value+" actualTileBlocks="+tileBlocks+" actualTileEntities="+tileEntities+" actualLootBlocks="+lootBlocks);
  }catch(Exception e){done=true;new GameLog().Error("PP3_POI_PERSISTENCE_FAILED",e);}
 }
}
