#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts
server_dir="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
client_dir="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
case "${IWE_BUILD_ROLE:-both}" in
 server) roles=(server);; client) roles=(client);; both) roles=(server client);; *) echo 'IWE_BUILD_ROLE must be server, client or both' >&2; exit 1;;
esac
for role in "${roles[@]}"; do
 if [[ "$role" == server ]]; then install_root="$server_dir"; else install_root="$client_dir"; fi
 python3 tools/inspect_integration.py "$role" "$install_root" "artifacts/$role-integration-metadata.json"
done
python3 tools/generate-game-profiles.py
python3 tools/generate-build-identity.py
source tools/compiler-env.sh
python3 - "${roles[@]}" <<'CLEAN'
import pathlib,shutil,sys
for role in sys.argv[1:]:
 path=pathlib.Path('artifacts/mods')/role/'InfiniteWorldEngine'
 if path.exists():shutil.rmtree(path)
 path.mkdir(parents=True)
CLEAN
# Build existing modules from their original sources, without altering game assemblies.
"${compiler[@]}" "${common[@]}" -target:library -out:artifacts/InfiniteWorld.Core.dll InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Server.dll InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Persistence.dll InfiniteWorld.Persistence/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Hosting.dll InfiniteWorld.Hosting/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Protocol.dll InfiniteWorld.Protocol/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/IWE.Compatibility.exe tools/GameCompatibility.cs
serialization=System.Runtime.Serialization; xml=System.Xml
if [[ -d "$framework_reference_dir" ]]; then serialization="$framework_reference_dir/System.Runtime.Serialization.dll"; xml="$framework_reference_dir/System.Xml.dll"; fi
"${compiler[@]}" "${common[@]}" -target:library "-r:$serialization" "-r:$xml" -out:artifacts/InfiniteWorld.Admin.Core.dll InfiniteWorld.Admin.Core/*.cs
for role in "${roles[@]}"; do
    if [[ "$role" == server ]]; then install_dir="$server_dir"; else install_dir="$client_dir"; fi
    if [[ "$role" == server ]]; then game_dir="$server_dir/7DaysToDieServer_Data/Managed"; else game_dir="$client_dir/7DaysToDie_Data/Managed"; fi
    package="artifacts/mods/$role/InfiniteWorldEngine"
    game_common=(-langversion:7.2 -warnaserror+ "${version_args[@]}" -nostdlib "-r:$game_dir/mscorlib.dll" "-r:$game_dir/System.dll" "-r:$game_dir/System.Core.dll" "-r:$game_dir/System.Data.dll")
    refs=("-r:$game_dir/netstandard.dll" "-r:$game_dir/Assembly-CSharp.dll" "-r:$game_dir/UnityEngine.CoreModule.dll" "-r:$game_dir/LogLibrary.dll" "-r:$game_dir/System.Xml.dll" "-r:$game_dir/System.Runtime.Serialization.dll")
    "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Protocol.dll -out:"$package/InfiniteWorld.Bridge.dll" InfiniteWorld.Bridge/*.cs
    cp artifacts/InfiniteWorld.Core.dll artifacts/InfiniteWorld.Protocol.dll "$package/"
    client_sources=(InfiniteWorld.Bridge.Client/*.cs)
    server_sources=(InfiniteWorld.Bridge.Server/*.cs)
    if [[ "${IWE_RELEASE_BUILD:-0}" == 1 ]]; then
        mapfile -t client_sources < <(python3 tools/production_sources.py artifacts/production-sources/bridge-client "${client_sources[@]}")
        mapfile -t server_sources < <(python3 tools/production_sources.py artifacts/production-sources/bridge-server "${server_sources[@]}")
        [[ "${#client_sources[@]}" -gt 0 && "${#server_sources[@]}" -gt 0 ]] || exit 1
    fi
    if [[ "$role" == server ]]; then
        "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:"$package/InfiniteWorld.Bridge.dll" -r:artifacts/InfiniteWorld.Hosting.dll -r:artifacts/InfiniteWorld.Server.dll -r:artifacts/InfiniteWorld.Persistence.dll -r:artifacts/InfiniteWorld.Admin.Core.dll "-r:${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" -out:"$package/InfiniteWorld.Bridge.Server.dll" "${server_sources[@]}"
        cp artifacts/InfiniteWorld.Server.dll artifacts/InfiniteWorld.Persistence.dll artifacts/InfiniteWorld.Hosting.dll artifacts/InfiniteWorld.Admin.Core.dll "$package/"
        cp Packaging/Server/IWE.Admin.json "$package/"
        cp "${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" "$package/"
        cp Packaging/Server/ModInfo.xml "$package/"
        # The installed Linux Mono provider imports sqlite3. Map to Ubuntu's actual soname in Unity Mono too.
        cat > "$package/Mono.Data.Sqlite.dll.config" <<'XML'
<configuration><dllmap dll="sqlite3" target="libsqlite3.so.0" os="linux" /></configuration>
XML
    else
        "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:"$package/InfiniteWorld.Bridge.dll" -out:"$package/InfiniteWorld.Bridge.Client.dll" "${client_sources[@]}"
        cp Packaging/Client/ModInfo.xml "$package/"
    fi
    # Greenhouse devices, their recipes and texts: the same files on both sides.
    mkdir -p "$package/Config"; cp Packaging/Shared/Config/{blocks.xml,recipes.xml,progression.xml,buffs.xml,Localization.csv} "$package/Config/"
    mkdir -p "$package/Config/XUi_InGame"; cp Packaging/Shared/Config/XUi_InGame/{xui.xml,windows.xml} "$package/Config/XUi_InGame/"
    if [[ "${IWE_RELEASE_BUILD:-0}" == 1 ]]; then python3 tools/release_policy.py "$package"; fi
    python3 tools/package-profile.py write "$role" "$install_dir" "$package"
    # The contract describes the reviewed game this package was built from, so that later game versions can be compared with it.
    mono artifacts/IWE.Compatibility.exe record "$role" "$install_dir" "$package"
    mono artifacts/IWE.Compatibility.exe check "$role" "$install_dir" "$package" --as-unreviewed --text
    python3 tools/package_manifest.py write "$package"
done
printf '%s\n' 'Built reviewed role-specific packages in artifacts/mods/. Use check-b10-pair.py to verify the installed multiplayer pair; mismatched builds are refused.'
