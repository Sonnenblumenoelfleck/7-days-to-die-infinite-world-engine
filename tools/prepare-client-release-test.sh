#!/usr/bin/env bash
# Build the matching server in the immutable release source snapshot, then
# use the existing native bootstrap pipeline to create NEW isolated test roots.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
python3 - "${1:?Usage: prepare-client-release-test.sh NEW_PREFIX}" <<'PY'
import json,os,pathlib,re,subprocess,sys
prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid fresh test prefix')
base=pathlib.Path('artifacts/releases/client').resolve()
latest=json.loads((base/'latest.json').read_text());archive=(base/latest['zip']).resolve()
if base not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source'
for role in ('server','client'):
 if (source/'artifacts/integration'/(prefix+'-'+role)).exists():sys.exit('Use a new test prefix; no existing world is overwritten')
env=os.environ.copy()
if not env.get('SERVER_DIR') or not env.get('CLIENT_DIR'):sys.exit('Set verified SERVER_DIR and CLIENT_DIR in config/local.env')
env.update(IWE_BUILD_ROLE='server',IWE_RELEASE_BUILD='1')
for script in ('build-mods.sh','build-terrain-experiment.sh','build-world-bootstrap.sh','build-world-manager.sh'):
 subprocess.run(['bash','tools/'+script],cwd=source,env=env,check=True)
built=json.loads((source/'artifacts/mods/server/InfiniteWorldEngine/IWE.Package.json').read_text())
if built['modBuild']!=latest['source_build']:sys.exit('Release snapshot source changed; build a new client release first')
subprocess.run(['bash','tools/run-iwe-m8.sh','prepare',prefix],cwd=source,env=env,check=True)
server=source/'artifacts/integration'/(prefix+'-server')
subprocess.run([sys.executable,'tools/export-client-world-profile.py',str(server),str(archive.parent/(prefix+'-public-world.json'))],cwd=source,env=env,check=True)
client=source/'artifacts/integration'/(prefix+'-client')
installer=source/'tools/install-private-amdvlk.py'
if installer.is_file():
 command=[sys.executable,str(installer),str(client/'runtime/IWE.Vulkan/amdvlk-2024.Q4.2-linux-x86_64')]
 if env.get('IWE_AMDVLK_ARCHIVE'):command+=['--archive',env['IWE_AMDVLK_ARCHIVE']]
 subprocess.run(command,cwd=source,env=env,check=True)
print('MATCHING_RELEASE_SOURCE='+str(source))
print('PUBLIC_WORLD_PROFILE='+str(archive.parent/(prefix+'-public-world.json')))
PY
