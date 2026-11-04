#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts
python3 tools/generate-game-profiles.py
python3 tools/generate-build-identity.py
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -target:library -out:artifacts/InfiniteWorld.Core.dll InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Server.dll InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Persistence.dll InfiniteWorld.Persistence/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -r:artifacts/InfiniteWorld.Persistence.dll "-r:${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" -out:artifacts/InfiniteWorld.Tests.exe InfiniteWorld.Tests/*.cs
mono artifacts/InfiniteWorld.Tests.exe
