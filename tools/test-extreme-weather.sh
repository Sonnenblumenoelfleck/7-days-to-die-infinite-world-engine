#!/usr/bin/env bash
# Extreme weather events without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/extreme-weather-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/ExtremeWeatherTests.exe" tools/ExtremeWeatherTests.cs
timeout 300 mono "$build/ExtremeWeatherTests.exe" "$@"
