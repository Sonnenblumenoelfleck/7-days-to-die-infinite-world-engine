#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Protocol.dll InfiniteWorld.Protocol/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -r:artifacts/InfiniteWorld.Protocol.dll -out:artifacts/InfiniteWorld.CoherentTests.exe InfiniteWorld.CoherentTests/*.cs
mono artifacts/InfiniteWorld.CoherentTests.exe
