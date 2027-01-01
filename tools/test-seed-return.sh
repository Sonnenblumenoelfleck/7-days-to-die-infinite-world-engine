#!/usr/bin/env bash
# Which seed a destroyed plant gives back, without the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/seed-return-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -out:"$build/SeedReturnTests.exe" InfiniteWorld.Core/SeedReturn.cs tools/SeedReturnTests.cs
timeout 120 mono "$build/SeedReturnTests.exe"
