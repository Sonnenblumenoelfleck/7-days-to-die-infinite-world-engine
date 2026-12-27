#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
# Also in a fresh checkout, where nothing has been built yet.
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Protocol.dll InfiniteWorld.Protocol/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -r:artifacts/InfiniteWorld.Protocol.dll -out:artifacts/TestM8.exe InfiniteWorld.M8Tests/*.cs
mono artifacts/TestM8.exe
python3 tools/test-native-log-validation.py
