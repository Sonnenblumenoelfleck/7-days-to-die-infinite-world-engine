#!/usr/bin/env bash
# Server interest model with 16 distant players, random teleports and disconnects. No game, no network.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/server-streaming-tests
mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/ServerStreamingTests.exe" tools/ServerStreamingTests.cs
mono "$build/ServerStreamingTests.exe"
