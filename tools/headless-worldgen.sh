#!/usr/bin/env bash
# CPU-only maps, measurements and benchmarks of the world generator; no game,
# GPU or Unity. Results go to a new directory below artifacts/worldgen/.
#   tools/headless-worldgen.sh render  [options]   maps, profile, 3D view, metadata
#   tools/headless-worldgen.sh compare [options]   release and natural-v1 side by side
#   tools/headless-worldgen.sh measure [options]   landscape metrics as JSON
#   tools/headless-worldgen.sh play    [options]   drivable ground, roads, settlements, POIs
#   tools/headless-worldgen.sh bench   [options]   time and memory
# Options: --shape A[,B] --seeds N,.. --x N --z N --size N --resolution N
#          --options key:value,.. --vegetation 0|1 --roads 0|1
set -euo pipefail
cd "$(dirname "$0")/.."
command_name="${1:-}"
case "$command_name" in render|compare|measure|play|bench) shift ;; *) sed -n '2,11p' "$0"; exit 2 ;; esac
output="${IWE_WORLDGEN_OUTPUT:-artifacts/worldgen/$(date +%Y%m%d-%H%M%S)-$command_name-$$}"
if [[ -e "$output" ]]; then echo "Output already exists: $output" >&2; exit 1; fi
build="artifacts/worldgen/bin"
source tools/compiler-env.sh >/dev/null
mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/HeadlessWorldgen.exe" tools/HeadlessWorldgen.cs
if [[ "$command_name" == compare ]]; then command_name=render; set -- --shape balanced-v2,natural-v1 "$@"; fi
mono "$build/HeadlessWorldgen.exe" "$command_name" "$output" "$@"
echo "OUTPUT $(realpath "$output")"
