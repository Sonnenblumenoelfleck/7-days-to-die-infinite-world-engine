#!/usr/bin/env python3
"""Common source identity for both roles; generated source excludes itself."""
import hashlib,pathlib
root=pathlib.Path(__file__).resolve().parent.parent
files=sorted(p for pattern in ('InfiniteWorld.*/*.cs','Compatibility/game-profiles.json','Compatibility/*-methods.json','Packaging/*/*') for p in root.glob(pattern) if p.name!='BuildIdentity.Generated.cs')
h=hashlib.sha256()
for p in files:h.update(p.relative_to(root).as_posix().encode()+b'\0'+p.read_bytes()+b'\0')
identity=h.hexdigest()[:24]
advanced_id=hashlib.sha256(b''.join((root/p).read_bytes() for p in ['InfiniteWorld.Generation/AdvancedWorld.cs','InfiniteWorld.Terrain.Experiment/AdvancedWorldAdapter.cs','InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs','InfiniteWorld.Generation/IweWorldBootstrapper.cs'])).hexdigest()
terrain_id=hashlib.sha256((root/'InfiniteWorld.Generation/CoherentTerrain.cs').read_bytes()).hexdigest()
(root/'InfiniteWorld.Core/BuildIdentity.Generated.cs').write_text('namespace InfiniteWorld.Core { public static class BuildIdentity { public const string Id="'+identity+'"; public const string AdvancedGenerationId="'+advanced_id+'"; public const string TerrainAlgorithmId="'+terrain_id+'"; } }\n')
print('IWE source build '+identity)
