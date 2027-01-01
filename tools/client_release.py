#!/usr/bin/env python3
"""Allowlisted fresh-source client releases. Never installs into Steam."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import uuid
import zipfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
from assembly_inventory import Assembly
from inspect_integration import inspect
from release_policy import check_assembly

CORE = 'Mods/InfiniteWorldEngine/'
TERRAIN = 'Mods/ZZ_InfiniteWorldTerrain/'
ALLOWED = {CORE+n for n in ('ModInfo.xml','InfiniteWorld.Core.dll','InfiniteWorld.Protocol.dll',
 'InfiniteWorld.Bridge.dll','InfiniteWorld.Bridge.Client.dll','IWE.Package.json','IWE.GameContract','SHA256SUMS')}
ALLOWED |= {TERRAIN+n for n in ('ModInfo.xml','InfiniteWorld.Generation.dll',
 'InfiniteWorld.Terrain.Experiment.dll','IWE.Package.json','IWE.GameContract','SHA256SUMS')}
ALLOWED |= {'RELEASE.json','INSTALLATION.md','FILE_SHA256SUMS','launch-iwe-client.py','Tools/IWE.ClientSetup.exe'}
BACKEND_TOOLS=('client_graphics.py','vulkan_backend.py','vulkan_probe.py','install-private-amdvlk.py')
ALLOWED |= {'Tools/'+name for name in BACKEND_TOOLS}
ALLOWED |= {'Runtime/Vulkan/AMDVLK.json','Runtime/Vulkan/LICENSE-AMDVLK.txt'}
RESOURCE_FILES = ('Rendering/lod-forward.bundle','Rendering/terrain.bundle','Rendering/terrain.json','Config/XUi_Menu/windows.xml','Config/Localization.txt','Config/blocks.xml')
ALLOWED |= {TERRAIN+name for name in RESOURCE_FILES}
COMPATIBILITY_FILES = {CORE+'IWE.GameContract',TERRAIN+'IWE.GameContract','Tools/IWE.Compatibility.exe','Tools/game_compatibility.py'}
ALLOWED |= COMPATIBILITY_FILES

CLIMATE_FILES = {CORE+'Config/'+name for name in ('progression.xml','buffs.xml')}
FARMING_FILES = {CORE+'Config/'+name for name in ('blocks.xml','recipes.xml','progression.xml','buffs.xml','Localization.csv')}
STILL_FILES = {CORE+'Config/XUi_InGame/'+name for name in ('xui.xml','windows.xml')}
FARMING_FILES |= STILL_FILES
ALLOWED |= FARMING_FILES

def digest(raw): return hashlib.sha256(raw).hexdigest()

def validate(path):
    with zipfile.ZipFile(path) as archive:
        names=archive.namelist()
        if len(names)!=len(set(names)):raise ValueError('Duplicate release files')
        # Releases made before the compatibility check do not name it and must not contain parts of it.
        current='RELEASE.json' in names and 'compatibility' in json.loads(archive.read('RELEASE.json'))
        allowed=ALLOWED if current else ALLOWED-COMPATIBILITY_FILES
        # Releases made before the greenhouse devices have no configuration in the core module.
        if 'RELEASE.json' not in names or 'farming' not in json.loads(archive.read('RELEASE.json')):allowed=allowed-FARMING_FILES
        # Releases made before the heating networks have no unlocks and buffs.
        else:
            if json.loads(archive.read('RELEASE.json'))['farming']<2:allowed=allowed-CLIMATE_FILES
            # Releases made before the fuel still have no window for it.
            if json.loads(archive.read('RELEASE.json'))['farming']<3:allowed=allowed-STILL_FILES
        if set(names)!=allowed:
            raise ValueError('Release file allowlist mismatch: '+str(set(names)^allowed))
        files={name:archive.read(name) for name in names}
        for item in archive.infolist():
            if (item.external_attr >> 16) & 0o170000 == 0o120000: raise ValueError('Symlinks forbidden')
        for name,raw in files.items():
            for pattern in (b'/home/',b'/mnt/',b'/tmp/',b'C:\\Users\\'):
                if pattern in raw or pattern.decode().encode('utf-16le') in raw:
                    raise ValueError('Private/development path in '+name)
        metadata=json.loads(files['RELEASE.json'])
        backend=json.loads(files['Runtime/Vulkan/AMDVLK.json'])
        if backend.get('version')!='2024.Q4.2' or backend.get('library_sha256')!='c721dc45c218d3e7f38163698adeff4b2456c4ce3e7b1743fd3a7bdce31e51e6':raise ValueError('Unreviewed Vulkan backend specification')
        if b'Permission is hereby granted' not in files['Runtime/Vulkan/LICENSE-AMDVLK.txt']:raise ValueError('Missing AMDVLK license notice')
        if metadata.get('vulkan_backend')!='amdvlk-2024.Q4.2-private-install':raise ValueError('Missing required Vulkan backend policy')
        expected={line.split('  ',1)[1]:line.split('  ',1)[0] for line in files['FILE_SHA256SUMS'].decode().splitlines()}
        if set(expected)!=set(files)-{'FILE_SHA256SUMS'}:raise ValueError('File hash list differs')
        for name,sha in expected.items():
            if digest(files[name])!=sha:raise ValueError('Hash mismatch: '+name)
        for prefix in (CORE,TERRAIN):
            manifest={line.split('  ',1)[1]:line.split('  ',1)[0] for line in files[prefix+'SHA256SUMS'].decode().splitlines()}
            if set(manifest)!={n[len(prefix):] for n in files if n.startswith(prefix) and not n.endswith('/SHA256SUMS')}:raise ValueError('Mod manifest differs')
            for name,sha in manifest.items():
                if digest(files[prefix+name])!=sha:raise ValueError('Mod hash mismatch')
            info=ET.fromstring(files[prefix+'ModInfo.xml'])
            if info.find('Version').get('value')!=metadata['iwe_version']:raise ValueError('ModInfo version mismatch')
            package=json.loads(files[prefix+'IWE.Package.json'])
            if package.get('buildFlavor')!='release' or package.get('componentPolicy')!=1:raise ValueError('Production component policy/build flavor missing')
            if package['role']!='client' or package['modBuild']!=metadata['source_build'] or package['profile']['id']!='v340b10-client':raise ValueError('Package compatibility mismatch')
        import tempfile
        with tempfile.TemporaryDirectory() as temp:
            for name,raw in files.items():
                if not name.endswith(('.dll','.exe')):continue
                assembly=Path(temp)/Path(name).name;assembly.write_bytes(raw)
                check_assembly(assembly)
                reader=Assembly(str(assembly));report=reader.report(['__no_type__'])
                key=b'IWE.SourceBuild';value=metadata['source_build'].encode();attribute=b'\x01\x00'+bytes([len(key)])+key+bytes([len(value)])+value+b'\x00\x00'
                if not any(row[0]==46 and reader.blob(row[2])==attribute for row in reader.tables.get(12,[])):raise ValueError('Stale or unstamped assembly: '+name)
                if report['assembly'][0]['version']!=metadata['assembly_version']:raise ValueError('Assembly version mismatch: '+name)
        return metadata

def find_client():
    configured=os.environ.get('CLIENT_DIR')
    if configured:return Path(configured).resolve()
    libraries=Path.home()/'.local/share/Steam/steamapps/libraryfolders.vdf'
    for library in re.findall(r'"path"\s+"([^"]+)"', libraries.read_text() if libraries.exists() else ''):
        game=Path(library)/'steamapps/common/7 Days To Die'
        if (game/'7DaysToDie_Data/Managed/Assembly-CSharp.dll').is_file():return game
    raise ValueError('Set CLIENT_DIR in config/local.env to the verified client installation')

def build(args):
    if args.platform!='linux':raise ValueError('Only Linux is implemented and inspected')
    game=find_client();profile=inspect('client',game)['profile']
    if profile['id']!='v340b10-client':raise ValueError('Release requires exact b10 client')
    stamp=datetime.now(timezone.utc);token=stamp.strftime('%Y%m%dT%H%M%SZ')+'-'+uuid.uuid4().hex[:8]
    output=ROOT/'artifacts/releases/client'/token;output.mkdir(parents=True)
    source=output/'source';source.mkdir()
    for folder in ROOT.iterdir():
        if folder.is_dir() and (folder.name.startswith('InfiniteWorld.') or folder.name in ('tools','Compatibility','Packaging','docs')):
            shutil.copytree(folder,source/folder.name,ignore=shutil.ignore_patterns('bin','obj','__pycache__'))
    if (ROOT/'config/dashboard.json').is_file():
        (source/'config').mkdir();shutil.copy2(ROOT/'config/dashboard.json',source/'config/dashboard.json')
    env=os.environ.copy();env.update(CLIENT_DIR=str(game),IWE_BUILD_ROLE='client',IWE_RELEASE_BUILD='1')
    for script in ('build-mods.sh','build-terrain-experiment.sh'):
        subprocess.run(['bash','tools/'+script],cwd=source,env=env,check=True)
    command='source tools/compiler-env.sh\n"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll -out:artifacts/IWE.ClientSetup.exe tools/ClientWorldSetup.cs'
    subprocess.run(['bash','-c',command],cwd=source,env=env,check=True)
    stage=output/'stage';stage.mkdir()
    for relative,origin in ((CORE,'artifacts/mods/client/InfiniteWorldEngine'),(TERRAIN,'artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain')):
        for name in ALLOWED:
            if name.startswith(relative):
                target=stage/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source/origin/name[len(relative):],target)
    version=ET.parse(stage/CORE/'ModInfo.xml').getroot().find('Version').get('value')
    build_id=json.loads((stage/CORE/'IWE.Package.json').read_text())['modBuild']
    contract=(source/'InfiniteWorld.Core/Contracts.cs').read_text()
    commit=dirty=None
    if shutil.which('git'):
        revision=subprocess.run(['git','rev-parse','HEAD'],cwd=ROOT,capture_output=True,text=True)
        if revision.returncode==0:
            commit=revision.stdout.strip();dirty=bool(subprocess.check_output(['git','status','--porcelain'],cwd=ROOT,text=True).strip())
    metadata=dict(schema=1,iwe_version=version,assembly_version=version+'.0',git_commit=commit,dirty=dirty,
      built_utc=stamp.isoformat(),target_game='3.4.0 b10',platform='linux',source_build=build_id,
      protocol_version=int(re.search(r'CurrentProtocolVersion = (\d+)',contract)[1]),
      generator='advanced-materials-v1/coherent-v2; public world profile required',lod_renderer='quadtree-static-objects-v2',
      preview='Playable Preview 13',vulkan_backend='amdvlk-2024.Q4.2-private-install',feature_generator=re.search(r'public const string Version="([^"]+)"',(source/'InfiniteWorld.Generation/PlayableWorldPlanning.cs').read_text())[1],
      farming=3,client_profile=profile,compatibility=dict(reference='3.4.0 b10',adapter_version=int(re.search(r'AdapterVersion=(\d+)',(source/'InfiniteWorld.Core/GameCapabilities.cs').read_text())[1]),contract=json.loads((stage/CORE/'IWE.Package.json').read_text())['contract'],other_versions='decided at start by comparing interfaces; not tested in the game'),network_tested=False,vulkan_ui_tested=False)
    (stage/'RELEASE.json').write_text(json.dumps(metadata,indent=2)+'\n')
    shutil.copy2(ROOT/'CLIENT_INSTALLATION.md',stage/'INSTALLATION.md')
    shutil.copy2(ROOT/'Packaging/ClientRelease/launch-iwe-client.py',stage/'launch-iwe-client.py')
    (stage/'Tools').mkdir(exist_ok=True);
    for name in BACKEND_TOOLS:shutil.copy2(ROOT/'tools'/name,stage/'Tools'/name)
    (stage/'Runtime/Vulkan').mkdir(parents=True)
    for name in ('AMDVLK.json','LICENSE-AMDVLK.txt'):shutil.copy2(ROOT/'Packaging/Vulkan'/name,stage/'Runtime/Vulkan'/name)
    shutil.copy2(source/'artifacts/IWE.ClientSetup.exe',stage/'Tools/IWE.ClientSetup.exe')
    shutil.copy2(source/'artifacts/IWE.Compatibility.exe',stage/'Tools/IWE.Compatibility.exe')
    shutil.copy2(ROOT/'tools/game_compatibility.py',stage/'Tools/game_compatibility.py')
    hashes=''.join(digest((stage/name).read_bytes())+'  '+name+'\n' for name in sorted(ALLOWED-{'FILE_SHA256SUMS'}))
    (stage/'FILE_SHA256SUMS').write_text(hashes)
    zip_path=output/('IWE-Client-v'+version+'-b10-linux-'+build_id+'.zip')
    with zipfile.ZipFile(zip_path,'x',compression=zipfile.ZIP_DEFLATED) as archive:
        for name in sorted(ALLOWED):archive.write(stage/name,name)
    validate(zip_path)
    subprocess.run([sys.executable,str(ROOT/'tools/test-client-release.py'),str(zip_path)],check=True)
    (Path(str(zip_path)+'.sha256')).write_text(digest(zip_path.read_bytes())+'  '+zip_path.name+'\n')
    pointer=output.parent/('latest-'+uuid.uuid4().hex+'.tmp')
    pointer.write_text(json.dumps(dict(zip=str(zip_path.relative_to(output.parent)),source_build=build_id),indent=2)+'\n');os.replace(pointer,output.parent/'latest.json')
    print('RELEASE_ZIP='+str(zip_path),flush=True)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);sub=parser.add_subparsers(dest='action',required=True)
    build_parser=sub.add_parser('build');build_parser.add_argument('--platform',choices=['linux'],default='linux')
    check=sub.add_parser('validate');check.add_argument('zip',type=Path)
    args=parser.parse_args()
    if args.action=='build':build(args)
    else:print(json.dumps(validate(args.zip),indent=2))
