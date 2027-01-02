#!/usr/bin/env bash
# Can this build read a saved world? Without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/world-feature-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/WorldFeatureTests.exe" tools/WorldFeatureTests.cs
timeout 300 mono "$build/WorldFeatureTests.exe"
