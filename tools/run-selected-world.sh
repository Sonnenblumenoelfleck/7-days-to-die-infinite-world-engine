#!/usr/bin/env bash
# Normal gameplay: resolve Dashboard selected.json on each invocation.
# No world creation, migration, save copying or server shutdown is performed.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
role="${1:?Usage: run-selected-world.sh server|dashboard|check|client [opengl|vulkan]}"
renderer="${2:-opengl}"
[[ $# -le 2 ]] || { echo 'Too many arguments' >&2; exit 1; }
exec python3 tools/run-managed-world.py "$role" "" "$renderer"
