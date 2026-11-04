#!/usr/bin/env bash
# New worlds only. Original M8A profile remains selectable through run-iwe-m8.sh.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
export IWE_WORLD_FEATURES=1
exec bash tools/run-iwe-m8.sh "${1:?prepare|server|client|dashboard|offline PREFIX}" "${2:?Fresh preview prefix required}"
