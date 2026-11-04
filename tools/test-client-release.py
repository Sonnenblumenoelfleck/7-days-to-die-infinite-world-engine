#!/usr/bin/env python3
"""Validate real ZIP contents and rejection of tampered/stale packages."""
import copy
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile
from client_release import validate, CORE, ALLOWED

path=Path(sys.argv[1]);meta=validate(path)
with zipfile.ZipFile(path) as archive:original={name:archive.read(name) for name in archive.namelist()}
count=0
with tempfile.TemporaryDirectory() as temp:
    root=Path(temp);unpacked=root/'unpacked';unpacked.mkdir()
    with zipfile.ZipFile(path) as archive:archive.extractall(unpacked)
    for folder in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
        subprocess.run([sys.executable,str(Path(__file__).with_name('package_manifest.py')),'check',str(unpacked/'Mods'/folder)],check=True)
    count+=2
    subprocess.run([sys.executable,str(unpacked/'launch-iwe-client.py'),'--help'],stdout=subprocess.DEVNULL,check=True);count+=1
    def reject(files):
        global count
        candidate=root/('case-'+str(count)+'.zip')
        with zipfile.ZipFile(candidate,'w') as archive:
            for name,data in files.items():archive.writestr(name,data)
        try:validate(candidate)
        except (ValueError,KeyError,UnicodeError):count+=1;return
        raise AssertionError('Invalid package accepted')
    files=original.copy();files['Mods/InfiniteWorldEngine/admin-token.json']=b'private';reject(files)
    files=original.copy();files['../escape']=b'bad';reject(files)
    files=original.copy();files['INSTALLATION.md']+=b'\n/home/private/user\n';reject(files)
    files=original.copy();files[CORE+'InfiniteWorld.Core.dll']+=b'tampered';reject(files)
    # Alter the embedded source-build attribute, then repair both hash manifests.
    # Hash-only verification would accept this stale assembly; the stamp check must reject it.
    files=original.copy();name=CORE+'InfiniteWorld.Core.dll';raw=files[name]
    stamp=b'IWE.SourceBuild'+bytes([len(meta['source_build'])])+meta['source_build'].encode()
    assert stamp in raw
    replacement=b'IWE.SourceBuild'+bytes([len(meta['source_build'])])+('0' if meta['source_build'][0]!='0' else '1').encode()+meta['source_build'][1:].encode()
    files[name]=raw.replace(stamp,replacement)
    sums={line.split('  ',1)[1]:line.split('  ',1)[0] for line in files[CORE+'SHA256SUMS'].decode().splitlines()}
    sums['InfiniteWorld.Core.dll']=hashlib.sha256(files[name]).hexdigest()
    files[CORE+'SHA256SUMS']=''.join(sha+'  '+name+'\n' for name,sha in sorted(sums.items())).encode()
    files['FILE_SHA256SUMS']=''.join(hashlib.sha256(files[n]).hexdigest()+'  '+n+'\n' for n in sorted(ALLOWED-{'FILE_SHA256SUMS'})).encode();reject(files)
print('PASS release ZIP/extraction/manifests/private-path/tamper/stale-assembly tests:',count,'checks; networkTested=false')
