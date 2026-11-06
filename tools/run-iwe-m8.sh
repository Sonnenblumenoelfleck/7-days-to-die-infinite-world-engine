#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|offline|validate PREFIX}"
prefix="${2:?Fresh M8 prefix required}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_ADVANCED_WORLD=1
if [[ "$role" == offline ]];then
 export IWE_M8_PROBE=1
 bash tools/run-iwe-m7.sh offline "$prefix"
 exec python3 tools/validate-m8.py "artifacts/integration/$prefix-server" "artifacts/integration/$prefix-client"
fi
if [[ "$role" == validate ]];then exec python3 tools/validate-m8.py "artifacts/integration/$prefix-server" "artifacts/integration/$prefix-client";fi
exec bash tools/run-iwe-m7.sh "$role" "$prefix" "${3:-vulkan}"
