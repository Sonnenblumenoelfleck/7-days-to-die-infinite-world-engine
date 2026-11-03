#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/m8
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/PreviewM8.exe tools/PreviewM8.cs
mono artifacts/PreviewM8.exe "${1:-artifacts/analysis/m8/world-preview.svg}" "${2:-0}" "${3:-0}" "${4:-16384}"
