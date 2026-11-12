#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
if [[ -z "${IWE_ASSET_PYTHON:-}" && -x "$PWD/artifacts/tools/pp7-assets-env/bin/python" ]]; then
 export IWE_ASSET_PYTHON="$PWD/artifacts/tools/pp7-assets-env/bin/python"
fi
exec python3 tools/client_release.py build "$@"
