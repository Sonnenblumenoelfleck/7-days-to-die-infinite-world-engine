#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/InfiniteWorld.M7Tests.exe InfiniteWorld.M7Tests/*.cs
mono artifacts/InfiniteWorld.M7Tests.exe
bash tools/test-m7-coverage.sh
