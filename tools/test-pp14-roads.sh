#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
mkdir -p artifacts/analysis/pp14
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/analysis/pp14/TestPp14RoadDeck.exe tools/TestPp14RoadDeck.cs
MONO_PATH="$PWD/artifacts" mono artifacts/analysis/pp14/TestPp14RoadDeck.exe
