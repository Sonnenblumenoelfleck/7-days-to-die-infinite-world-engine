#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source_dir="${1:?Usage: stage-test-runtime.sh SERVER_DIR TEST_DIRECTORY}"
test_dir="${2:?Test directory required}"
python3 - "$source_dir" "$test_dir" <<'PY'
import pathlib,shutil,sys,os,xml.etree.ElementTree as ET
source=pathlib.Path(sys.argv[1]).resolve();dest=pathlib.Path(sys.argv[2]).resolve()
allowed=pathlib.Path('artifacts/integration').resolve()
if allowed not in dest.parents:sys.exit('Test directory must be inside artifacts/integration/.')
if dest.exists():sys.exit('Refusing to overwrite an existing test runtime. Choose a new directory.')
if not (source/'7DaysToDieServer_Data/Managed/Assembly-CSharp.dll').is_file():sys.exit('Dedicated server files missing.')
runtime=dest/'runtime';runtime.mkdir(parents=True)
for p in source.iterdir():
 if p.name in ('Data','Mods','7DaysToDieServer_Data','steamapps','serverconfig.xml'):continue
 if p.is_file():shutil.copy2(p,runtime/p.name)
game_data=runtime/'7DaysToDieServer_Data';game_data.mkdir()
for p in (source/'7DaysToDieServer_Data').iterdir():(game_data/p.name).symlink_to(p,target_is_directory=p.is_dir())
assets=runtime/'Data';assets.mkdir()
for p in (source/'Data').iterdir():
 if p.name!='Worlds':(assets/p.name).symlink_to(p,target_is_directory=p.is_dir())
worlds=assets/'Worlds';worlds.mkdir()
if os.environ.get('IWE_STAGE_NO_WORLDS')!='1':
 for name in ('Navezgane','Empty','Playtesting'):shutil.copytree(source/'Data/Worlds'/name,worlds/name)
mods=runtime/'Mods';mods.mkdir()
for name in ('0_TFP_Harmony','TFP_CommandExtensions'):
 if (source/'Mods'/name).is_dir():shutil.copytree(source/'Mods'/name,mods/name)
for name in ('home','userdata','logs'):(dest/name).mkdir()
tree=ET.parse(source/'serverconfig.xml');root=tree.getroot()
values={'ServerName':'IWE isolated integration','ServerDescription':'Disposable local IWE test','ServerVisibility':'0','ServerPort':'26910','ServerMaxPlayerCount':'2','ServerMaxAllowedViewDistance':'64','EACEnabled':'false','TelnetEnabled':'true','TelnetPort':'18091','TelnetPassword':'','WebDashboardEnabled':'false','GameWorld':'Navezgane','GameName':'IWE_Phase2','UserDataFolder':str(dest/'userdata')}
for name,value in values.items():
 el=next((x for x in root.findall('property') if x.get('name')==name),None)
 if el is None:el=ET.SubElement(root,'property',name=name)
 el.set('value',value)
tree.write(runtime/'serverconfig.xml',encoding='utf-8',xml_declaration=True)
(dest/'.iwe-test-environment').write_text(str(source)+'\n')
print(dest)
PY
