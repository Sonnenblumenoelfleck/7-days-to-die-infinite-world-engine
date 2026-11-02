#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/m5
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/BoundaryCallers.exe tools/BoundaryCallers.cs
for role in server client; do
 if [[ "$role" == server ]]; then game="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"; managed="$game/7DaysToDieServer_Data/Managed";else game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}";managed="$game/7DaysToDie_Data/Managed";fi
 python3 tools/inspect_integration.py "$role" "$game"
 IWE_DUMP_IL=1 IWE_METHODS=GetWorldExtent,GetWorldSize,IsPositionInBounds,InBoundsForPlayersPercent,WorldBoundsUpdate,GetRadiationAt,IsPositionRadiated,GenerateSingleChunk,DetermineChunksToLoad,BuildAroundPos,CreateAndConfigureTerrain,CreateLevelBorderBox,MakeChunkKey,extractX,extractZ,read,write,GetRegionCoords \
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" World WorldBiomeProviderFromImage EntityPlayerLocal UnityDistantTerrain WorldEnvironment WorldChunkCache Chunk ChunkManager ChunkProviderGenerateWorld ChunkProviderGenerateWorldFromRaw NetPackageChunk NetPackageEntityPosAndRot RegionFileAccessSectorBased > "artifacts/analysis/m5/boundaries-$role.txt"
 mono artifacts/BoundaryCallers.exe "$managed/Assembly-CSharp.dll" GetRadiationAt IsPositionRadiated InBoundsForPlayersPercent IsPositionInBounds > "artifacts/analysis/m5/boundary-callers-$role.txt"
done
