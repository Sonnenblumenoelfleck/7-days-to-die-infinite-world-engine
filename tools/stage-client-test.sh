#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
python3 - "${1:?Client installation}" "${2:?Test directory}" <<'PY'
import pathlib,shutil,sys,os
source=pathlib.Path(sys.argv[1]).resolve();dest=pathlib.Path(sys.argv[2]).resolve()
if pathlib.Path('artifacts/integration').resolve() not in dest.parents or dest.exists():sys.exit('Choose a new test directory inside artifacts/integration/.')
runtime=dest/'runtime';runtime.mkdir(parents=True)
for p in source.iterdir():
 if p.name in ('Mods','Data','7DaysToDie_Data'):continue
 if p.is_file():shutil.copy2(p,runtime/p.name)
assets=runtime/'Data';assets.mkdir()
for p in (source/'Data').iterdir():
 if p.name!='Worlds':(assets/p.name).symlink_to(p,target_is_directory=p.is_dir())
worlds=assets/'Worlds';worlds.mkdir()
if os.environ.get('IWE_STAGE_NO_WORLDS')!='1':
 for name in ('Navezgane','Empty','Playtesting'):
  if (source/'Data/Worlds'/name).exists():shutil.copytree(source/'Data/Worlds'/name,worlds/name)
# Application.dataPath/../Mods must resolve inside the staged runtime, not through a directory symlink.
game_data=runtime/'7DaysToDie_Data';game_data.mkdir()
for p in (source/'7DaysToDie_Data').iterdir():(game_data/p.name).symlink_to(p,target_is_directory=p.is_dir())
mods=runtime/'Mods';mods.mkdir();shutil.copytree(source/'Mods/0_TFP_Harmony',mods/'0_TFP_Harmony')
for name in ('home','userdata','logs'):(dest/name).mkdir()
(dest/'.iwe-test-environment').write_text(str(source)+'\n')
(runtime/'platform.cfg').write_text('platform=Local\ncrossplatform=None\nserverplatforms=\n')
print(dest)
PY
