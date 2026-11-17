#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
if [[ -z "${IWE_ASSET_PYTHON:-}" && -x "$PWD/artifacts/tools/pp7-assets-env/bin/python" ]]; then export IWE_ASSET_PYTHON="$PWD/artifacts/tools/pp7-assets-env/bin/python"; fi
if [[ "${1:-}" != --package-only ]]; then
 IWE_RELEASE_BUILD=1 bash tools/build-mods.sh
 IWE_RELEASE_BUILD=1 bash tools/build-terrain-experiment.sh
else shift; fi
exec python3 tools/multiplayer_client.py "$@"
