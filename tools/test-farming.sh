#!/usr/bin/env bash
# Seasonal farming and greenhouses without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/farming-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/FarmingTests.exe" tools/FarmingTests.cs
timeout 300 mono "$build/FarmingTests.exe" "$@"
