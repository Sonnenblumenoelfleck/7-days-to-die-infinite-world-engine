#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
server="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
case "${IWE_BUILD_ROLE:-both}" in
 server) roles=(server);; client) roles=(client);; both) roles=(server client);; *) exit 1;;
esac
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
for role in "${roles[@]}"; do
 if [[ "$role" == server ]]; then
  game="$server"; managed="$game/7DaysToDieServer_Data/Managed"; out=artifacts/mods/experiment/ZZ_InfiniteWorldTerrain; define=IWE_TERRAIN_SERVER; sources=(InfiniteWorld.Terrain.Experiment/LinuxFullscreenCoordinator.cs InfiniteWorld.Terrain.Experiment/VanillaTerrainMap.cs InfiniteWorld.Terrain.Experiment/StaticObjectLod.cs InfiniteWorld.Terrain.Experiment/InfiniteMapAdapter.cs InfiniteWorld.Terrain.Experiment/BuildingLodOwnership.cs InfiniteWorld.Terrain.Experiment/StaticTerrainVolume.cs InfiniteWorld.Terrain.Experiment/StaticMeshCache.cs InfiniteWorld.Terrain.Experiment/VanillaLodMaterials.cs InfiniteWorld.Terrain.Experiment/StaticBlockProxies.cs InfiniteWorld.Terrain.Experiment/StaticBlockSource.cs InfiniteWorld.Terrain.Experiment/StaticBlockLodService.cs InfiniteWorld.Terrain.Experiment/Preview4NativeProbe.cs InfiniteWorld.Terrain.Experiment/NativePoiSync.cs InfiniteWorld.Terrain.Experiment/CityPoiRegistry.cs InfiniteWorld.Terrain.Experiment/NativeVanillaPoi.cs InfiniteWorld.Terrain.Experiment/DamageNativeProbe.cs InfiniteWorld.Terrain.Experiment/PlayableNativeProbe.cs InfiniteWorld.Terrain.Experiment/NativeFeatureDecorator.cs InfiniteWorld.Terrain.Experiment/TerrainMod.cs InfiniteWorld.Terrain.Experiment/DamageDiagnostics.cs InfiniteWorld.Terrain.Experiment/NativeBiomeConsistency.cs InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs InfiniteWorld.Terrain.Experiment/ExpansionNativeProbe.cs InfiniteWorld.Terrain.Experiment/PlayableCorridorAdapter.cs InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs InfiniteWorld.Terrain.Experiment/BoundaryDiagnostics.cs InfiniteWorld.Terrain.Experiment/PlayerPositionDiagnostics.cs InfiniteWorld.Terrain.Experiment/AdvancedWorldAdapter.cs InfiniteWorld.Terrain.Experiment/InfiniteNativeProbe.cs InfiniteWorld.Terrain.Experiment/AdvancedNativeProbe.cs)
 else
  game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"; managed="$game/7DaysToDie_Data/Managed"; out=artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain; define=IWE_TERRAIN_CLIENT; sources=(InfiniteWorld.Terrain.Experiment/LinuxFullscreenCoordinator.cs InfiniteWorld.Terrain.Experiment/VanillaTerrainMap.cs InfiniteWorld.Terrain.Experiment/StaticObjectLod.cs InfiniteWorld.Terrain.Experiment/InfiniteMapAdapter.cs InfiniteWorld.Terrain.Experiment/BuildingLodOwnership.cs InfiniteWorld.Terrain.Experiment/StaticTerrainVolume.cs InfiniteWorld.Terrain.Experiment/StaticMeshCache.cs InfiniteWorld.Terrain.Experiment/VanillaLodMaterials.cs InfiniteWorld.Terrain.Experiment/StaticBlockProxies.cs InfiniteWorld.Terrain.Experiment/StaticBlockSource.cs InfiniteWorld.Terrain.Experiment/StaticBlockLodService.cs InfiniteWorld.Terrain.Experiment/Preview4ClientProbe.cs InfiniteWorld.Terrain.Experiment/NativePoiSync.cs InfiniteWorld.Terrain.Experiment/NativeTerrainRendering.cs InfiniteWorld.Terrain.Experiment/IweDebugHud.cs InfiniteWorld.Terrain.Experiment/LodUiProbe.cs InfiniteWorld.Terrain.Experiment/LodClientSettings.cs InfiniteWorld.Terrain.Experiment/LodGraphicsController.cs InfiniteWorld.Terrain.Experiment/DamageDiagnostics.cs InfiniteWorld.Terrain.Experiment/NativeBiomeConsistency.cs InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs InfiniteWorld.Terrain.Experiment/CoherentDistantAdapter.cs InfiniteWorld.Terrain.Experiment/ProceduralDistantRenderer.cs InfiniteWorld.Terrain.Experiment/ExpansionNativeProbe.cs InfiniteWorld.Terrain.Experiment/PlayableCorridorAdapter.cs InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs InfiniteWorld.Terrain.Experiment/BoundaryDiagnostics.cs InfiniteWorld.Terrain.Experiment/PlayerPositionDiagnostics.cs InfiniteWorld.Terrain.Experiment/AdvancedWorldAdapter.cs InfiniteWorld.Terrain.Experiment/InfiniteNativeProbe.cs InfiniteWorld.Terrain.Experiment/AdvancedNativeProbe.cs)
 fi
 if [[ "${IWE_RELEASE_BUILD:-0}" == 1 ]]; then
  mapfile -t sources < <(python3 tools/production_sources.py "artifacts/production-sources/terrain-$role" "${sources[@]}")
  [[ "${#sources[@]}" -gt 0 ]] || exit 1
 fi
 python3 tools/inspect_integration.py "$role" "$game"
 mkdir -p "$out"
 if [[ "$role" == client ]]; then
  "${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:"$out/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/BoundaryHeightFixture.cs InfiniteWorld.Generation/TerrainPlanning.cs InfiniteWorld.Generation/WorldgenOptions.cs InfiniteWorld.Generation/CoherentTerrain.cs InfiniteWorld.Generation/LodTileCache.cs InfiniteWorld.Generation/WorldExpansionWindow.cs InfiniteWorld.Generation/CoherentWorldSource.cs InfiniteWorld.Generation/ProceduralLod.cs InfiniteWorld.Generation/LodSurfaceStore.cs InfiniteWorld.Generation/LodRefinementStore.cs InfiniteWorld.Generation/AdvancedWorld.cs InfiniteWorld.Generation/PlayableWorldPlanning.cs InfiniteWorld.Generation/VegetationEntry.cs InfiniteWorld.Generation/VanillaVegetationCatalog.Generated.cs InfiniteWorld.Generation/DecorationPlanning.cs InfiniteWorld.Generation/LodWorkBudget.cs InfiniteWorld.Generation/LodQuality.cs InfiniteWorld.Generation/DebugHudSettings.cs InfiniteWorld.Generation/LodSeams.cs InfiniteWorld.Generation/LodCoverage.cs InfiniteWorld.Generation/GlobalMapViewport.cs InfiniteWorld.Generation/BuildingLodCoverage.cs InfiniteWorld.Generation/LodRebuildTracker.cs InfiniteWorld.Generation/StaticBlockSnapshot.cs InfiniteWorld.Generation/StaticRevisionIndex.cs InfiniteWorld.Generation/VoxelSurface.cs InfiniteWorld.Generation/RegionalWorldSettings.cs InfiniteWorld.Generation/RuralPlanning.cs InfiniteWorld.Generation/RegionalRoads.cs InfiniteWorld.Generation/SettlementPlanning.cs InfiniteWorld.Generation/PoiSpatialIndex.cs InfiniteWorld.Generation/VanillaPrefabSelection.cs InfiniteWorld.Generation/VanillaPrefabDescriptor.cs InfiniteWorld.Generation/VanillaPrefabCatalog.Generated.cs InfiniteWorld.Generation/LodGraphicsSettings.cs InfiniteWorld.Generation/IweWorldBootstrapper.cs
 else cp artifacts/InfiniteWorld.Generation.dll "$out/"; fi
 "${compiler[@]}" -langversion:7.2 -warnaserror+ "${version_args[@]}" -target:library -nostdlib "-define:$define" \
  "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/MemoryPack.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/UnityEngine.JSONSerializeModule.dll" "-r:$managed/UnityEngine.TerrainModule.dll" "-r:$managed/UnityEngine.AssetBundleModule.dll" "-r:$managed/UnityEngine.IMGUIModule.dll" "-r:$managed/UnityEngine.InputLegacyModule.dll" "-r:$managed/Assembly-CSharp.dll" \
  "-r:$game/Mods/0_TFP_Harmony/0Harmony.dll" -r:artifacts/InfiniteWorld.Core.dll "-r:$out/InfiniteWorld.Generation.dll" "-r:artifacts/mods/$role/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" \
  -out:"$out/InfiniteWorld.Terrain.Experiment.dll" "${sources[@]}"
 cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZ_InfiniteWorldTerrain"/><DisplayName value="IWE Terrain Experiment (isolated only)"/><Description value="Disabled unless explicitly enabled in a marked disposable world."/><Author value="IWE"/><Version value="0.1.0"/><SkipWithAntiCheat value="true"/></xml>
XML
 mkdir -p "$out/Config"
 cp Packaging/TerrainShared/Config/blocks.xml "$out/Config/blocks.xml"
 if [[ "$role" == client ]]; then
  cp -R Packaging/TerrainClient/Config "$out/"
  "${IWE_ASSET_PYTHON:-/tmp/iwe-pp4-assets-env/bin/python}" tools/build-preview5-shader.py "$game" "$out/Rendering/terrain.bundle"
  "${IWE_ASSET_PYTHON:-/tmp/iwe-pp4-assets-env/bin/python}" tools/build-lod-forward-shader.py "$game" "$out/Rendering/lod-forward.bundle"
 fi
 if [[ "${IWE_RELEASE_BUILD:-0}" == 1 ]]; then python3 tools/release_policy.py "$out"; fi
 python3 tools/package-profile.py write "$role" "$game" "$out"
 python3 tools/package_manifest.py write "$out"
done
