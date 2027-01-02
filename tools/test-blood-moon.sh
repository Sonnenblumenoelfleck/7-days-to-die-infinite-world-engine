#!/usr/bin/env bash
# Plan of the blood moon without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/blood-moon-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/BloodMoonTests.exe" tools/BloodMoonTests.cs
timeout 300 mono "$build/BloodMoonTests.exe"
