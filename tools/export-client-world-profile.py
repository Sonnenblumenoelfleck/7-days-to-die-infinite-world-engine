#!/usr/bin/env python3
"""Export only public deterministic bootstrap identity, never saves or secrets."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('server_root',type=Path);parser.add_argument('output',type=Path)
args=parser.parse_args();root=args.server_root.resolve()
if not (root/'.iwe-test-environment').is_file():parser.error('Marked isolated server root required')
package=root/'runtime/Mods/InfiniteWorldEngine'
subprocess.run([sys.executable,str(Path(__file__).with_name('package_manifest.py')),'check',str(package)],check=True)
meta=json.loads((package/'IWE.Package.json').read_text())
if meta['role']!='server' or meta['profile']['id']!='v340b10-server':parser.error('Verified b10 server package required')
names=('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile','.iwe-infinite')
data=dict(schema=1,target_game='3.4.0 b10',source_build=meta['modBuild'],markers={name:(root/name).read_text() for name in names})
if any(len(value)>4096 or '/home/' in value or '/mnt/' in value for value in data['markers'].values()):parser.error('Invalid public descriptor')
with args.output.open('x') as output:json.dump(data,output,indent=2);output.write('\n')
print(args.output)
