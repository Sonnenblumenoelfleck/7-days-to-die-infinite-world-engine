#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
python3 tools/inspect_integration.py client "$game"
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/TestM7Coverage.exe tools/TestM7Coverage.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/TestAdvancedColumnCache.exe tools/TestAdvancedColumnCache.cs
python3 - "$game" <<'PY'
from pathlib import Path
import sys
source=Path(sys.argv[1])/'7DaysToDie_Data/Managed';target=Path('artifacts/analysis/m7/managed-test-refs');target.mkdir(parents=True,exist_ok=True)
# Never put Unity's mscorlib/System libraries on the standalone Mono runtime search path.
for p in source.glob('*.dll'):
 if p.name.startswith(('System.','mscorlib','Mono.')):continue
 q=target/p.name
 if q.is_symlink():q.unlink()
 q.symlink_to(p.resolve())
PY
MONO_PATH="$PWD/artifacts/mods/client/InfiniteWorldEngine:$PWD/artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain:$PWD/artifacts/analysis/m7/managed-test-refs:$game/Mods/0_TFP_Harmony" \
 mono artifacts/TestM7Coverage.exe artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll
MONO_PATH="$PWD/artifacts/mods/client/InfiniteWorldEngine:$PWD/artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain:$PWD/artifacts/analysis/m7/managed-test-refs:$game/Mods/0_TFP_Harmony" \
 mono artifacts/TestAdvancedColumnCache.exe artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll
