#!/usr/bin/env bash
# Prepare, do not launch a network session or enable unverified boundary patches.
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?Usage: prepare-m3-test.sh server|client NEW_TEST_DIRECTORY}"
dest="${2:?Choose a fresh artifacts/integration directory}"
if [[ "$role" == server ]]; then
    bash tools/stage-test-runtime.sh "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$dest"
elif [[ "$role" == client ]]; then
    bash tools/stage-client-test.sh "${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}" "$dest"
    # Real multiplayer uses the original platform configuration, not the headless probe's Local mode.
    cp "${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}/platform.cfg" "$dest/runtime/platform.cfg"
else
    echo 'Unknown role' >&2; exit 1
fi
bash tools/install-mod.sh "$role" "$dest/runtime"
printf '%s\n' 'Prepared isolated runtime. No native-world expansion is enabled. See MILESTONE_3_VALIDATION.md for manual multiplayer steps.'
