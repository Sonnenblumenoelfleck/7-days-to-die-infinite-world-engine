#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using InfiniteWorld.Bridge;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class Preview4ClientProbe
 {
  public static void Run()
  {
   if(!NativePoiSync.QuestTagsForMetadata("").IsEmpty||!NativePoiSync.PoiTagsForMetadata("").IsEmpty)throw new InvalidOperationException("Unspecified native tags must remain none");
   if(NativeTerrainRendering.BiomeIdFor(AdvancedBiome.Snow)!=1||NativeTerrainRendering.BiomeIdFor(AdvancedBiome.Forest)!=3)throw new InvalidOperationException("Native Snow/Pine fallback IDs differ from b10 definitions");if(NativeTerrainRendering.PatchedShader==null)throw new InvalidOperationException("PP5 patched terrain shader unavailable");bool was=NativeTerrainRendering.Active;try{
    var mesh=new VoxelMeshTerrain(0,0);var vertex=new Transvoxel.BuildVertex{texture=VoxelMeshTerrain.EncodeTexIds(10,10),bTopSoil=false};NativeTerrainRendering.Active=false;mesh.GetColorForTexId(ref vertex);if(Math.Abs(vertex.color.a-.8f)>.0001f)throw new InvalidOperationException("Reviewed native asphalt baseline changed");NativeTerrainRendering.Active=true;mesh.GetColorForTexId(ref vertex);if(vertex.color.a!=1)throw new InvalidOperationException("Scoped asphalt procedural leakage not removed");
    foreach(int cx in new[]{0,96,127,128,129,512,-129,-512}){var chunk=new Chunk(cx,0);for(int z=0;z<16;z++)for(int x=0;x<16;x++)chunk.SetBiomeId(x,z,3);var weights=NativeTerrainRendering.ReadBiomeMasks(chunk);if(weights[0]!=new Color(0,1,0,0)||weights[1]!=Color.clear)throw new InvalidOperationException("Biome mask depends on distance/bounds for identical forest data");}
    var decorator=new DynamicPrefabDecorator(new PrefabCache());int tested=0;foreach(var descriptor in VanillaPrefabCatalog.Entries.Where(d=>d.Rotation==0&&d.Tier>0).GroupBy(d=>d.Tier).Select(g=>g.First())){var p=new Prefab(new Vector3i(descriptor.Width,descriptor.Height,descriptor.Depth));p.DifficultyTier=(byte)descriptor.Tier;p.Tags=FastTags<TagGroup.Poi>.Parse(descriptor.Tags);p.questTags=FastTags<TagGroup.Global>.Parse(descriptor.QuestTags);p.location=PathAbstractions.PrefabsSearchPaths.GetLocation(descriptor.Name,null,null);var instance=new PrefabInstance(tested,p.location,new Vector3i(8192+tested*128,80,8192),0,p,0);var remote=instance.GetPOIMetadata().ToPrefabInstance(tested);decorator.AddWorldPrefab(remote,false);var position=new Vector3(remote.boundingBoxPosition.x+10,82,8202);if(decorator.GetPrefabAtPosition(position,null,null)!=remote||remote.prefab.DifficultyTier!=descriptor.Tier)throw new InvalidOperationException("Native client metadata/finder/tier roundtrip failed");tested++;}if(tested<3)throw new InvalidOperationException("Multiple native tiers not tested");GameLog.Info("PP4_CLIENT_NATIVE_PROBE shaderEncoding=true forestMaskPositions=8 nativeMetadataTiers="+tested+" nativeFinder=true syntheticNativeChunks=true realNetworkTested=false entryUiTested=false pixelsTested=false");
   }finally{NativeTerrainRendering.Active=was;}
  }
 }
}
#endif
