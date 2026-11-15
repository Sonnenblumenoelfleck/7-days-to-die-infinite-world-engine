#!/usr/bin/env bash
# Run manually outside a socket/GPU-restricted sandbox. Always use an isolated marked runtime.
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?Usage: run-m3-multiplayer.sh server|client TEST_DIRECTORY [vulkan|opengl]}"
test_root="$(realpath "${2:?Test directory required}")"
[[ -f "$test_root/.iwe-test-environment" ]] || { echo 'Not a marked test environment' >&2; exit 1; }
mkdir -p "$test_root/home/.config" "$test_root/home/.local/share"
log="$test_root/logs/manual-${role}-$(date +%Y%m%d-%H%M%S).log"
launcher_dir="$PWD/tools"
cd "$test_root/runtime"
if [[ "$role" == server ]]; then
    executable=./7DaysToDieServer.x86_64
    args=(-quit -batchmode -nographics -dedicated "-configfile=$test_root/runtime/serverconfig.xml")
elif [[ "$role" == client ]]; then
    # Policy is validated before process creation; Vulkan starts windowed without
    # modifying persistent preferences. Fullscreen/native remain explicit diagnostics.
    exec python3 "$launcher_dir/client_graphics.py" launch "$test_root" "${3:-vulkan}"
else
    echo 'Unknown role' >&2; exit 1
fi
printf 'Log: %s\nNo automatic test shutdown. Connect using the original client UI; shut the server down with its native shutdown command.\n' "$log"
# Preserve the real HOME for the running Steam client. Saves and Unity/XDG preferences remain isolated.
exec env -u IWE_TEST_SHUTDOWN_SECONDS IWE_TEST_ROOT="$test_root" \
    XDG_CONFIG_HOME="$test_root/home/.config" XDG_DATA_HOME="$test_root/home/.local/share" LD_LIBRARY_PATH="$PWD" \
    "$executable" "${args[@]}" -logfile "$log" "-UserDataFolder=$test_root/userdata"
