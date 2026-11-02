#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
mkdir -p artifacts/analysis
server="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
for role in server client; do
    if [[ "$role" == server ]]; then managed="$server/7DaysToDieServer_Data/Managed"; else managed="$client/7DaysToDie_Data/Managed"; fi
    python3 tools/inspect_integration.py "$role" "$(dirname "$(dirname "$managed")")"
    IWE_DUMP_IL=1 IWE_METHODS=GetWorldExtent,GetWorldSize,IsPositionInBounds,InBoundsForPlayersPercent,GenerateSingleChunk,GenerateChunksThread,read,write,MakeChunkKey,extractX,extractZ,GetAt,getInterpolatedHeight,GetRegionCoords,DoReposition,UpdateLocalPlayer,GetChunkArray,GetSyncRoot,SendChunksToClients \
    mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" World ChunkProviderGenerateWorldFromRaw ChunkProviderGenerateWorld WorldChunkCache Chunk NetPackageChunk NetPackageEntityPosAndRot NetPackageMapPosition RegionFileSectorBased RegionFileAccessSectorBased RegionFileAccessMultipleChunks HeightMap Origin ChunkManager \
    > "artifacts/analysis/native-world-$role.txt"
done
