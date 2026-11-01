#!/usr/bin/env bash
# Source from build scripts; no files are changed.
if command -v mcs >/dev/null 2>&1; then
    compiler=(mcs)
else
    compiler_path="${MCS_PATH:-}"
    if [[ -z "$compiler_path" ]]; then
        for candidate in "$HOME"/.steam/debian-installation/steamapps/common/Proton*/files/share/wine/mono/wine-mono-*/lib/mono/4.5/mcs.exe; do
            if [[ -f "$candidate" ]]; then compiler_path="$candidate"; break; fi
        done
    fi
    if [[ ! -f "$compiler_path" ]]; then
        echo 'C# compiler missing. Install mcs or set MCS_PATH to a regular mcs.exe.' >&2
        exit 1
    fi
    compiler=(mono "$compiler_path")
fi
"${compiler[@]}" --version
common=(-langversion:7.2 -warnaserror+ -debug)
framework_reference_dir="${FRAMEWORK_REFERENCE_DIR:-}"
if [[ -z "$framework_reference_dir" && -n "${compiler_path:-}" ]]; then
    framework_reference_dir="$(dirname "$compiler_path")/../4.7.2-api"
fi
if [[ -d "$framework_reference_dir" ]]; then
    common+=(-nostdlib "-r:$framework_reference_dir/mscorlib.dll" "-r:$framework_reference_dir/System.dll" "-r:$framework_reference_dir/System.Core.dll" "-r:$framework_reference_dir/System.Data.dll")
    echo '.NET Framework 4.7.2 reference assemblies selected'
else
    common+=(-sdk:4.7.2)
fi
