#!/usr/bin/env bash
# Unpack Mono, its C# compiler and Mono.Cecil into one folder, without root and without changing the system.
#   tools/setup-local-mono.sh NEW_DIRECTORY [DEB_DIRECTORY]
# Packages come from the distribution (apt-get download, checked by apt) or from DEB_DIRECTORY for offline use.
# Afterwards: source NEW_DIRECTORY/env.sh
set -euo pipefail
target="${1:-}";debs="${2:-}"
[[ -n "$target" && ! -e "$target" ]] || { sed -n '2,5s/^# *//p' "$0" >&2; echo 'A new directory is required.' >&2; exit 2; }
command -v dpkg-deb >/dev/null || { echo 'dpkg-deb required (Debian/Ubuntu).' >&2; exit 1; }
packages=(mono-runtime mono-libraries mono-devel libgdiplus)
mkdir -p "$target/debs" "$target/root" "$target/bin";target="$(realpath "$target")"
if [[ -n "$debs" ]]; then for p in "${packages[@]}";do cp "$debs/$p"_*.deb "$target/debs/";done
else (cd "$target/debs" && apt-get download "${packages[@]}");fi
(cd "$target/debs" && sha256sum ./*.deb >SHA256SUMS)
for file in "$target"/debs/*.deb;do dpkg-deb -x "$file" "$target/root";done
root="$target/root";cecil="$(find "$root/usr/lib/mono/gac/Mono.Cecil" -name Mono.Cecil.dll | sort -V | tail -1)"
[[ -x "$root/usr/bin/mono-sgen" && -f "$root/usr/lib/mono/4.5/mcs.exe" && -d "$root/usr/lib/mono/4.7.2-api" && -n "$cecil" ]] || { echo 'The packages do not contain the expected files.' >&2; exit 1; }
printf '#!/bin/sh\nexec "%s" "$@"\n' "$root/usr/bin/mono-sgen" >"$target/bin/mono"
printf '#!/bin/sh\nexec "%s" "%s" "$@"\n' "$root/usr/bin/mono-sgen" "$root/usr/lib/mono/4.5/mcs.exe" >"$target/bin/mcs"
chmod +x "$target/bin/mono" "$target/bin/mcs"
cat >"$target/env.sh" <<ENV
export PATH="$target/bin:\$PATH"
export LD_LIBRARY_PATH="$root/usr/lib:$root/usr/lib/x86_64-linux-gnu\${LD_LIBRARY_PATH:+:\$LD_LIBRARY_PATH}"
export MONO_GAC_PREFIX="$root/usr" MONO_CFG_DIR="$root/etc"
export FRAMEWORK_REFERENCE_DIR="$root/usr/lib/mono/4.7.2-api"
export SQLITE_PROVIDER_DLL="$root/usr/lib/mono/4.5/Mono.Data.Sqlite.dll"
export MONO_CECIL_DLL="$cecil"
ENV
# Prove that compiler and runtime work together before anything relies on them.
(source "$target/env.sh";printf 'class P{static void Main(){System.Console.WriteLine("ok");}}' >"$target/check.cs";mcs -out:"$target/check.exe" "$target/check.cs";[[ "$(mono "$target/check.exe")" == ok ]];rm "$target/check.cs" "$target/check.exe")
echo "Ready: source $target/env.sh"
