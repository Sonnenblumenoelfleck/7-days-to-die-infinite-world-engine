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
if [[ -z "$framework_reference_dir" && -d /usr/lib/mono/4.7.2-api ]]; then
    framework_reference_dir=/usr/lib/mono/4.7.2-api
fi
if [[ -d "$framework_reference_dir" ]]; then
    common+=(-nostdlib "-r:$framework_reference_dir/mscorlib.dll" "-r:$framework_reference_dir/System.dll" "-r:$framework_reference_dir/System.Core.dll" "-r:$framework_reference_dir/System.Data.dll")
    echo '.NET Framework 4.7.2 reference assemblies selected'
else
    common+=(-sdk:4.7.2)
fi

# Release metadata is generated only inside a fresh release source snapshot.
version_args=()
if [[ "${IWE_RELEASE_BUILD:-0}" == 1 ]]; then
    mkdir -p artifacts
    python3 - <<'VERSION'
import pathlib,re
text=pathlib.Path('InfiniteWorld.Core/Contracts.cs').read_text()
version=re.search(r'CurrentModVersion = "([0-9.]+)"',text)[1]
build=re.search(r'Id="([a-f0-9]+)"',pathlib.Path('InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text())[1]
pathlib.Path('artifacts/ReleaseVersion.cs').write_text('[assembly:System.Reflection.AssemblyMetadata("IWE.SourceBuild","'+build+'")]\n'+'[assembly:System.Reflection.AssemblyVersion("'+version+'.0")]\n[assembly:System.Reflection.AssemblyFileVersion("'+version+'.0")]\n')
VERSION
    version_args=(artifacts/ReleaseVersion.cs)
    common=(-langversion:7.2 -warnaserror+ -optimize+ "${version_args[@]}" "${common[@]:3}")
fi
