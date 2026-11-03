#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/m5b
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
for role in server client; do
 if [[ "$role" == server ]];then game="${SERVER_DIR:-$HOME/7dtd-development/server-b10}";managed="$game/7DaysToDieServer_Data/Managed";else game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}";managed="$game/7DaysToDie_Data/Managed";fi
 python3 tools/inspect_integration.py "$role" "$game"
 IWE_DUMP_IL=1 IWE_METHODS=ProcessPackage,CheckPosition,CheckForOutOfWorld,SetPosAndRotFromNetwork,SetPosAndQRotFromNetwork,OnUpdateLive,canEntityMove,WorldBoundsUpdate,IsChunkAreaCollidersLoaded,doCopyChunksToUnity,InBoundsForPlayersPercent,IsPositionInBounds,GetRadiationAt \
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" NetPackageEntityPosAndRot Entity EntityPlayer EntityPlayerLocal EntityVehicle World WorldBiomeProviderFromImage ChunkManager > "artifacts/analysis/m5b/$role.txt"
 sha256sum "$game/Data/Config/buffs.xml" > "artifacts/analysis/m5b/buffs-$role.sha256"
done
