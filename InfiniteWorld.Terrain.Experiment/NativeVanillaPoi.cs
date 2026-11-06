#if IWE_TERRAIN_SERVER
using System;using System.IO;using System.Globalization;using System.Collections.Generic;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Sparse discovery ledger. Global identities never narrow to native IDs.
 // The latter are allocated by the native decorator and checked on restore.
 // Native chunk persistence, not this metadata ledger, owns block changes.
 internal static class NativeVanillaPoi
 {
  internal const string PrefabName=IweVanillaPoiPlan.PrefabName;
  internal static string Identity(IweRoadSegment s){return IweVanillaPoiPlan.From(s).Id;}
  internal static PrefabInstance Find(IweRoadSegment s){return CityPoiRegistry.Find(Identity(s));}
  internal static Prefab LoadOriginal()
  {
   var p=new Prefab();if(!p.Load(PrefabName,false,false,false,false))throw new InvalidOperationException("Verified original prefab missing: "+PrefabName);
   if(p.size.x!=8||p.size.y!=7||p.size.z!=8||p.yOffset!=-1||p.DifficultyTier!=0||p.bTraderArea||!p.questTags.IsEmpty)throw new InvalidOperationException("Original preview prefab metadata changed; refusing unsafe placement");
   for(int z=0;z<8;z++)for(int x=0;x<8;x++){string expected=IweVanillaPoiPlan.OriginalAsphalt(x,z)?"terrAsphalt":"terrainFiller";if(p.GetBlock(x,0,z).Block.GetBlockName()!=expected)throw new InvalidOperationException("Original prefab terrain summary differs at "+x+","+z);for(int y=1;y<7;y++)if(p.GetBlock(x,y,z).isTerrain)throw new InvalidOperationException("Original prefab terrain height summary changed");}
   GameLog.Info("PP3_PREFAB_LOADED name="+PrefabName+" size="+p.size+" tier="+p.DifficultyTier+" tags="+p.tags+" tileEntities="+p.tileEntities.Count+" questEligible=false");return p;
  }
  internal static void Restore(ChunkProviderGenerateWorld provider){}
  internal static void Prepare(ChunkProviderGenerateWorld provider,Chunk chunk){CityPoiRegistry.Prepare(provider,chunk.X*16L,chunk.Z*16L);}
 }
}
#endif
