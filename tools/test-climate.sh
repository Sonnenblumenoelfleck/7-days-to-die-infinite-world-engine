#!/usr/bin/env bash
# Light, heating networks, room climate and body temperature without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/climate-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/ClimateTests.exe" tools/ClimateTests.cs
timeout 300 mono --debug "$build/ClimateTests.exe" "$@"
