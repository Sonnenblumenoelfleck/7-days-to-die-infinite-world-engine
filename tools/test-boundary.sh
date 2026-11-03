#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" -r:/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll -out:artifacts/TestBoundaryClientLifecycle.exe tools/TestBoundaryClientLifecycle.cs
mono artifacts/TestBoundaryClientLifecycle.exe artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll
python3 tools/test-boundary-diagnostics.py
