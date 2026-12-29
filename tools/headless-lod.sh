#!/usr/bin/env bash
# CPU-only view and cost of the distant landscape, and cost of native chunks. No game, GPU or Unity.
#   tools/headless-lod.sh render --x 3000 --z -2500 --yaw 45 --pitch -8 --up 70 --out view.png
#   tools/headless-lod.sh render ... --radius 2048 --reference 1     same view in full detail
#   tools/headless-lod.sh bench  --radius 4096 --quality Balanced
#   tools/headless-lod.sh render ... --trees FILE                    real tree pictures, see export-lod-view-assets.py
#   tools/headless-lod.sh region natural-v1 SEED CHUNKS_PER_SIDE THREADS
set -euo pipefail
cd "$(dirname "$0")/.."
command_name="${1:-}"
case "$command_name" in render|bench|sheet|region) shift ;; *) sed -n '2,7p' "$0"; exit 2 ;; esac
source tools/compiler-env.sh >/dev/null
build=artifacts/lod/bin
mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
tool=HeadlessLod; [[ "$command_name" != region ]] || tool=BenchmarkRegion
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/$tool.exe" "tools/$tool.cs"
if [[ "$command_name" == region ]]; then exec mono "$build/$tool.exe" "$@"; fi
arguments=("$@"); output=artifacts/lod/view.png
for ((i=0; i<${#arguments[@]}; i++)); do
    if [[ "$command_name" == render && "${arguments[i]}" == --out ]]; then output="${arguments[i+1]}"; arguments[i+1]="$output.ppm"; found=1; fi
done
if [[ "$command_name" == render ]]; then
    [[ ! -e "$output" ]] || { echo "Output already exists: $output" >&2; exit 1; }
    [[ -n "${found:-}" ]] || arguments+=(--out "$output.ppm")
fi
mono "$build/$tool.exe" "$command_name" "${arguments[@]}"
if [[ "$command_name" == render ]]; then
    python3 -c 'import sys; from PIL import Image; Image.open(sys.argv[1]+".ppm").save(sys.argv[1])' "$output"
    rm -f "$output.ppm"; echo "OUTPUT $(realpath "$output")"
fi
