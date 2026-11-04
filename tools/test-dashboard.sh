#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
bash tools/build-dashboard.sh
mono artifacts/InfiniteWorld.Admin.Tests.exe
python3 -m unittest discover -s InfiniteWorld.Admin.Server/tests -v
if command -v node >/dev/null 2>&1 && node --version >/dev/null 2>&1; then
    node --check InfiniteWorld.Admin.Server/web/app.js
elif ldconfig -p 2>/dev/null | rg -q 'libjavascriptcoregtk'; then
    python3 tools/check-dashboard-js.py
else
    echo 'JavaScript syntax check unavailable: install Node or JavaScriptCore on the test host.' >&2
fi
