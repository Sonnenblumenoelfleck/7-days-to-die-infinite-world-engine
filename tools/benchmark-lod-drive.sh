#!/usr/bin/env bash
# Main thread cost of the distant view while driving, without the game. Options as in tools/LodDriveBenchmark.cs, for example --workers 2 --radius 16384.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build="${IWE_DRIVE_BUILD:-artifacts/lod-drive}"
mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/LodDriveBenchmark.exe" tools/LodDriveBenchmark.cs
mono "$build/LodDriveBenchmark.exe" "$@"
