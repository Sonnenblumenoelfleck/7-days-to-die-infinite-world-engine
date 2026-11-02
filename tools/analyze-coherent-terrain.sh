#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
for role in server client; do
 if [[ "$role" == server ]]; then root="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"; managed="$root/7DaysToDieServer_Data/Managed"; else root="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"; managed="$root/7DaysToDie_Data/Managed"; fi
 python3 tools/inspect_integration.py "$role" "$root"
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" 'UnityDistantTerrain*' WorldEnvironment 'ITileArea`1' TileAreaConfig TerrainFromRaw WorldBiomeProviderFromImage World ChunkProviderGenerateWorld > "artifacts/analysis/coherent-$role-api.txt"
 IWE_DUMP_IL=1 IWE_METHODS=LoadTerrain,MoveNext,Init,GetHeight,GetTerrainHeightAt,GetTerrainHeightByteAt,GetDensityAt,fillDensityInBlock,GetBiomeAt,GetBiomeOrSubAt,GetRadiationAt,GetTopmostBlockValue,WorldBoundsUpdate,IsPositionRadiated,IsPositionInBounds,InBoundsForPlayersPercent,CreateLevelBorderBox,RebuildTerrain,GenerateTerrain,generateTerrain,CreateAndConfigureTerrain,UpdateChunkHeights,BuildAroundPos,get_ChunkWorldSize,AddTerrainAndWaterToCache \
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" 'World/<LoadWorld>*' 'UnityDistantTerrain*' WorldEnvironment TerrainFromRaw WorldBiomeProviderFromImage World EntityPlayerLocal ChunkProviderGenerateWorld > "artifacts/analysis/coherent-$role-il.txt"
done
