#!/usr/bin/env bash
# Prints the Python that can build the shader bundles of the client (UnityPy and lz4), or says how to get one. Installs nothing.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -n "${IWE_ASSET_PYTHON:-}" ]]; then candidates=("$IWE_ASSET_PYTHON"); else candidates=("$PWD/artifacts/tools/pp7-assets-env/bin/python" /tmp/iwe-pp4-assets-env/bin/python python3); fi
for python in "${candidates[@]}"; do
 if command -v "$python" >/dev/null && "$python" -c 'import UnityPy,lz4.block' >/dev/null 2>&1; then command -v "$python"; exit 0; fi
done
cat >&2 <<TEXT
The shader bundles of the client need Python with UnityPy and lz4. Tried: ${candidates[*]}
Create the environment once in this folder, then start the build again:
  python3 -m venv artifacts/tools/pp7-assets-env
  artifacts/tools/pp7-assets-env/bin/pip install UnityPy lz4
Or set IWE_ASSET_PYTHON to an existing one.
TEXT
exit 1
