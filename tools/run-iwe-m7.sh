#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|offline|validate PREFIX}"
prefix="${2:?Fresh isolated M7 prefix required}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_PLAYER_DIAGNOSTICS=1 IWE_PROCEDURAL_LOD=1
export IWE_M7_LOD_PROBE=1
export IWE_LOD_RADIUS="${IWE_LOD_RADIUS:-2048}"
case "$role" in
 prepare) bash tools/run-iwe-infinite.sh prepare "$prefix"
  # Native serialization probe is optional; copy a profile fixture from a MARKED test root only.
  if [[ -n "${IWE_M7_FIXTURE_ROOT:-}" ]]; then
   [[ -f "$IWE_M7_FIXTURE_ROOT/.iwe-test-environment" ]] || { echo 'Marked fixture test root required' >&2; exit 1; }
   python3 - "$IWE_M7_FIXTURE_ROOT" "artifacts/integration/$prefix-server" <<'PY'
import pathlib,shutil,sys
source,target=map(pathlib.Path,sys.argv[1:]);files=list((source/'userdata/Saves').glob('*/*/Player/*.ttp'))
if len(files)!=1:sys.exit('Exactly one native test-profile fixture required')
(target/'fixtures').mkdir();shutil.copyfile(files[0],target/'fixtures/player.ttp')
PY
  fi;;
 server|client|dashboard) exec bash tools/run-iwe-infinite.sh "$role" "$prefix" "${3:-vulkan}";;
 offline) [[ -f "artifacts/integration/$prefix-server/fixtures/player.ttp" ]] && export IWE_M7_PLAYER_PROBE=1
  exec bash tools/run-iwe-infinite.sh offline "$prefix";;
 validate) exec python3 tools/validate-m7.py "artifacts/integration/$prefix-server" "artifacts/integration/$prefix-client";;
 *) exit 1;;
esac
