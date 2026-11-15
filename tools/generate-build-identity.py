#!/usr/bin/env python3
"""Common source identity for both roles; generated source excludes itself."""
import hashlib,pathlib,os
root=pathlib.Path(__file__).resolve().parent.parent
files=sorted(p for pattern in ('tools/build-preview5-shader.py','InfiniteWorld.*/*.cs','Compatibility/game-profiles.json','Compatibility/*-methods.json','Packaging/**/*') for p in root.glob(pattern) if p.is_file() and p.name!='BuildIdentity.Generated.cs' and '__pycache__' not in p.parts and p.suffix not in ('.pyc','.pyo'))
files+=sorted(p for name in ('tools/production_sources.py','tools/release_policy.py','tools/build-terrain-experiment.sh','tools/build-mods.sh') for p in root.glob(name) if p.is_file())
flavor='release' if os.environ.get('IWE_RELEASE_BUILD')=='1' else 'development'
h=hashlib.sha256();h.update(('build-flavor:'+flavor+'\0').encode())
for p in files:h.update(p.relative_to(root).as_posix().encode()+b'\0'+p.read_bytes()+b'\0')
identity=h.hexdigest()[:24]
advanced_id=hashlib.sha256(b''.join((root/p).read_bytes() for p in ['InfiniteWorld.Generation/WorldgenOptions.cs','InfiniteWorld.Generation/VegetationEntry.cs','InfiniteWorld.Generation/VanillaVegetationCatalog.Generated.cs','InfiniteWorld.Generation/RuralPlanning.cs','InfiniteWorld.Generation/VanillaPrefabSelection.cs','InfiniteWorld.Generation/RegionalWorldSettings.cs','InfiniteWorld.Generation/RegionalRoads.cs','InfiniteWorld.Generation/AdvancedWorld.cs','InfiniteWorld.Generation/SettlementPlanning.cs','InfiniteWorld.Generation/VanillaPrefabDescriptor.cs','InfiniteWorld.Generation/VanillaPrefabCatalog.Generated.cs','InfiniteWorld.Terrain.Experiment/CityPoiRegistry.cs','InfiniteWorld.Terrain.Experiment/AdvancedWorldAdapter.cs','InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs','InfiniteWorld.Generation/IweWorldBootstrapper.cs','InfiniteWorld.Terrain.Experiment/NativeBiomeConsistency.cs','InfiniteWorld.Generation/CoherentWorldSource.cs','InfiniteWorld.Generation/PlayableWorldPlanning.cs','InfiniteWorld.Generation/DecorationPlanning.cs','InfiniteWorld.Terrain.Experiment/NativeFeatureDecorator.cs','InfiniteWorld.Terrain.Experiment/NativeVanillaPoi.cs','Packaging/TerrainShared/Config/blocks.xml'])).hexdigest()
terrain_id=hashlib.sha256((root/'InfiniteWorld.Generation/CoherentTerrain.cs').read_bytes()).hexdigest()
(root/'InfiniteWorld.Core/BuildIdentity.Generated.cs').write_text('namespace InfiniteWorld.Core { public static class BuildIdentity { public const string Id="'+identity+'"; public const string AdvancedGenerationId="'+advanced_id+'"; public const string TerrainAlgorithmId="'+terrain_id+'"; } }\n')
print('IWE source build '+identity)
