#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/boundary
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/DumpMetadata.exe tools/DumpMetadata.cs
for role in server client; do
 if [[ "$role" == server ]]; then game="${SERVER_DIR:-$HOME/7dtd-development/server-b10}";data=7DaysToDieServer_Data;else game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}";data=7DaysToDie_Data;fi
 python3 tools/inspect_integration.py "$role" "$game"
 IWE_DUMP_IL=1 IWE_METHODS=LateUpdate,WorldBoundsUpdate,canEntityMove,OnUpdateLive,GetRadiationAt,InBoundsForPlayersPercent,CanPlaceBlockAt,ExecuteUseAction,PlaceBlock,ExecuteAction,ProcessPackage,ChangeBlocks,SetBlocksRPC,CheckPosition,ShowTooltip,AddForce,StartAsClient,get_World,MoveNext \
 mono artifacts/DumpMetadata.exe "$game/$data/Managed/Assembly-CSharp.dll" World Block BlockToolSelection ItemActionPlaceAsBlock NetPackageSetBlock NetPackageEntityPosAndRot GameManager EntityPlayer EntityPlayerLocal WorldBiomeProviderFromImage vp_FPController 'GameManager/<startGameCo>d__139' 'GameManager/<createWorld>d__216' > "artifacts/analysis/boundary/$role-il.txt"
done
