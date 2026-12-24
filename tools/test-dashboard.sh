#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
bash tools/build-dashboard.sh
bash tools/build-world-bootstrap.sh
bash tools/build-world-manager.sh
mono artifacts/InfiniteWorld.Admin.Tests.exe
python3 -m unittest discover -s InfiniteWorld.Admin.Server/tests -v
if command -v node >/dev/null 2>&1 && node --version >/dev/null 2>&1; then
    for script in InfiniteWorld.Admin.Server/web/*.js; do node --check "$script"; done
elif ldconfig -p 2>/dev/null | grep -q 'libjavascriptcoregtk'; then
    python3 tools/check-dashboard-js.py
else
    echo 'JavaScript syntax check unavailable: install Node or JavaScriptCore on the test host.' >&2
fi
