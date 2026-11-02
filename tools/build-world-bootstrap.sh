#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/InfiniteWorld.Bootstrap.exe InfiniteWorld.Bootstrap/*.cs

"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/VerifyBootstrapSource.exe tools/VerifyBootstrapSource.cs
