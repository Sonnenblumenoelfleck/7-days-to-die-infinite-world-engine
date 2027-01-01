#!/usr/bin/env bash
# Threads, worker budget, recycled arrays and look-ahead of the distant view, with made-up loads. Needs no game.
# Usage: tools/test-scheduling.sh [PARTS]   (workers writer arrays limits budget early processor pressure)
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/scheduling-tests
mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/SchedulingTests.exe" tools/SchedulingTests.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/TestPreview11.exe" tools/TestPreview11.cs
timeout 120 mono "$build/TestPreview11.exe"
timeout 120 mono "$build/SchedulingTests.exe" "$@"
