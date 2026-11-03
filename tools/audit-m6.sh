#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/m6
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/AuditNativeWorld.exe tools/AuditNativeWorld.cs
for role in server client; do
 if [[ "$role" == server ]];then game="${SERVER_DIR:-$HOME/7dtd-development/server-b10}";managed="$game/7DaysToDieServer_Data/Managed";else game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}";managed="$game/7DaysToDie_Data/Managed";fi
 python3 tools/inspect_integration.py "$role" "$game"
 mono artifacts/AuditNativeWorld.exe "$managed/Assembly-CSharp.dll" > "artifacts/analysis/m6/$role.tsv"
 IWE_DUMP_IL=1 IWE_METHODS=CanPlaceBlockAt,CanPlaceLandProtectionBlockAt,ExecuteAction,ExecuteUseAction,PlaceBlock,SetBlock,SetBlocksRPC,SetBlockRPC,ProcessPackage,WorldBoundsUpdate,canEntityMove,GetWorldExtent,GetRegionCoords,BuildAroundPos,CreateAndConfigureTerrain \
 mono artifacts/DumpMetadata.exe "$managed/Assembly-CSharp.dll" World WorldBase Block BlockToolSelection ItemActionPlaceAsBlock ItemActionRepair EntityPlayerLocal NetPackageSetBlock NetPackageSetBlockPackage NetPackageBlockEntitySpawn NetPackageTileEntity RegionFileAccessSectorBased UnityDistantTerrain > "artifacts/analysis/m6/$role-il.txt"
done
