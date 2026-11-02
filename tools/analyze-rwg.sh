#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts/analysis
source tools/compiler-env.sh
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
for role in server client; do
 if [[ "$role" == server ]]; then root="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"; managed="$root/7DaysToDieServer_Data/Managed"; else root="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"; managed="$root/7DaysToDie_Data/Managed"; fi
 python3 tools/inspect_integration.py "$role" "$root"
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" 'WorldGenerationEngineFinal*' WorldGenerationFromXml ChunkProviderGenerateWorld ChunkProviderGenerateWorldFromRaw TerrainGeneratorWithBiomeResource ITerrainGenerator IBiomeProvider HeightMap Chunk WorldChunkCache HeightMapUtils TerrainFromRaw TerrainFromDTM DistantTerrain DynamicMeshThread MapChunkDatabaseByRegion > "artifacts/analysis/rwg-$role-api.txt"
 IWE_DUMP_IL=1 IWE_METHODS=GenerateTask,GenerateFromServer,MoveNext,GenerateTerrain,generateTerrain,GenerateSingleChunk,GetNextChunkToProvide,loadDTM,SerializeWater,serializeRWGTTW,GetWorldExtent,GetAt,CalcOffset,fillDensityInBlock,LoadHeightMapRAW \
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" 'WorldGenerationEngineFinal.WorldBuilder*' 'ChunkProviderGenerateWorld*' 'ChunkProviderGenerateWorldFromRaw*' TerrainGeneratorWithBiomeResource HeightMap HeightMapUtils World ChunkManager > "artifacts/analysis/rwg-$role-il.txt"
done
