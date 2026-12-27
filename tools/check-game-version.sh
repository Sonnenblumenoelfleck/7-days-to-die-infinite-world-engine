#!/usr/bin/env bash
# Examine an installed game version before IWE is used with it. Reads only; starts neither game nor server.
#   tools/check-game-version.sh server|client GAME_DIRECTORY [MODS_DIRECTORY] [--approval CODE] [--json]
# MODS_DIRECTORY contains InfiniteWorldEngine and ZZ_InfiniteWorldTerrain; default is the last local build.
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:-}";game="${2:-}"
[[ ( "$role" == server || "$role" == client ) && -d "$game" ]] || { sed -n '2,5s/^# *//p' "$0" >&2; exit 2; }
shift 2
core="artifacts/mods/$role/InfiniteWorldEngine"
terrain=artifacts/mods/experiment/ZZ_InfiniteWorldTerrain;[[ "$role" == client ]] && terrain=artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain
if [[ $# -gt 0 && "$1" != --* ]]; then core="$1/InfiniteWorldEngine";terrain="$1/ZZ_InfiniteWorldTerrain";shift;fi
for folder in "$core" "$terrain";do [[ -d "$folder" ]] || { echo "Mod package missing: $folder" >&2; exit 2; };done
options=(--text);while (( $# ));do case "$1" in --json) options=();; --approval) options+=(--approval "${2:?approval code}");shift;; *) echo "Unknown option: $1" >&2;exit 2;; esac;shift;done
[[ -f artifacts/IWE.Compatibility.exe ]] || bash tools/build-compatibility.sh >&2
exec env MONO_PATH="$core" mono artifacts/IWE.Compatibility.exe check "$role" "$game" "$core" "$terrain" "${options[@]}"
