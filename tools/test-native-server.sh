#!/usr/bin/env bash
# Starts the real dedicated server with IWE in a folder of its own, checks it and stops it again. See: tools/test-native-server.sh --help
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then set -a; source config/local.env; set +a; fi
exec python3 tools/native_server.py "$@"
