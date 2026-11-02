#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
server_dir="${SERVER_DIR:-$HOME/7dtd-development/server}"
client_dir="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
python3 tools/inspect_integration.py server "$server_dir" Documentation/server-integration-metadata.json
python3 tools/inspect_integration.py client "$client_dir" Documentation/client-integration-metadata.json
source tools/compiler-env.sh
python3 - <<'CLEAN'
import pathlib,shutil
for role in ('server','client'):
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
serialization=System.Runtime.Serialization; xml=System.Xml
if [[ -d "$framework_reference_dir" ]]; then serialization="$framework_reference_dir/System.Runtime.Serialization.dll"; xml="$framework_reference_dir/System.Xml.dll"; fi
"${compiler[@]}" "${common[@]}" -target:library "-r:$serialization" "-r:$xml" -out:artifacts/InfiniteWorld.Admin.Core.dll InfiniteWorld.Admin.Core/*.cs
for role in server client; do
    if [[ "$role" == server ]]; then game_dir="$server_dir/7DaysToDieServer_Data/Managed"; else game_dir="$client_dir/7DaysToDie_Data/Managed"; fi
    package="artifacts/mods/$role/InfiniteWorldEngine"
    game_common=(-langversion:7.2 -warnaserror+ -debug -nostdlib "-r:$game_dir/mscorlib.dll" "-r:$game_dir/System.dll" "-r:$game_dir/System.Core.dll" "-r:$game_dir/System.Data.dll")
    refs=("-r:$game_dir/netstandard.dll" "-r:$game_dir/Assembly-CSharp.dll" "-r:$game_dir/UnityEngine.CoreModule.dll" "-r:$game_dir/LogLibrary.dll" "-r:$game_dir/System.Xml.dll" "-r:$game_dir/System.Runtime.Serialization.dll")
    "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Protocol.dll -out:"$package/InfiniteWorld.Bridge.dll" InfiniteWorld.Bridge/*.cs
    cp artifacts/InfiniteWorld.Core.dll artifacts/InfiniteWorld.Protocol.dll "$package/"
    if [[ "$role" == server ]]; then
        "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:"$package/InfiniteWorld.Bridge.dll" -r:artifacts/InfiniteWorld.Hosting.dll -r:artifacts/InfiniteWorld.Server.dll -r:artifacts/InfiniteWorld.Persistence.dll -r:artifacts/InfiniteWorld.Admin.Core.dll "-r:${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" -out:"$package/InfiniteWorld.Bridge.Server.dll" InfiniteWorld.Bridge.Server/*.cs
        cp artifacts/InfiniteWorld.Server.dll artifacts/InfiniteWorld.Persistence.dll artifacts/InfiniteWorld.Hosting.dll artifacts/InfiniteWorld.Admin.Core.dll "$package/"
        cp Packaging/Server/IWE.Admin.json "$package/"
        cp "${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" "$package/"
        cp Packaging/Server/ModInfo.xml "$package/"
        # The installed Linux Mono provider imports sqlite3. Map to Ubuntu's actual soname in Unity Mono too.
        cat > "$package/Mono.Data.Sqlite.dll.config" <<'XML'
<configuration><dllmap dll="sqlite3" target="libsqlite3.so.0" os="linux" /></configuration>
XML
    else
        "${compiler[@]}" "${game_common[@]}" -target:library "${refs[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:"$package/InfiniteWorld.Bridge.dll" -out:"$package/InfiniteWorld.Bridge.Client.dll" InfiniteWorld.Bridge.Client/*.cs
        cp Packaging/Client/ModInfo.xml "$package/"
    fi
    python3 tools/package_manifest.py write "$package"
done
printf '%s\n' 'Built exact-profile Server and Client packages in artifacts/mods/'
