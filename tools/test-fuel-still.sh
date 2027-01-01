#!/usr/bin/env bash
# Fuel still without the game: rules, recipe, window.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
python3 tools/test-fuel-still-config.py
build=artifacts/fuel-still-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/FuelStillTests.exe" tools/FuelStillTests.cs
timeout 300 mono "$build/FuelStillTests.exe"
