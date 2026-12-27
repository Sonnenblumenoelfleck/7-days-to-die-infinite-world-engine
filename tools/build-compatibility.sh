#!/usr/bin/env bash
# Offline compatibility program. Needs no game files.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts
source tools/compiler-env.sh
[[ -f artifacts/InfiniteWorld.Core.dll ]] || "${compiler[@]}" "${common[@]}" -target:library -out:artifacts/InfiniteWorld.Core.dll InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/IWE.Compatibility.exe tools/GameCompatibility.cs
