#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
# Also in a fresh checkout, where nothing has been built yet.
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
# Development executables only. Never installed into any runtime Mods directory.
for name in TestPrefabAccess TestPp14HydrologyProfiles TestHydrologyLodMesh TestHydrologyLodAuthority TestPp14BridgeContract TestSurfaceContracts; do
 "${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:"artifacts/$name.exe" "tools/$name.cs"
 mono "artifacts/$name.exe"
done
