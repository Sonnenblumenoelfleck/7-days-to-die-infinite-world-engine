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
if meta['role']!='server' or meta['profile']['role']!='server':parser.error('Server package required')
from game_compatibility import preflight
try:decision=preflight('server',root)
except (OSError,ValueError,KeyError) as error:parser.error(str(error))
names=('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile','.iwe-infinite')
data=dict(schema=1,target_game=decision['gameVersion'],source_build=meta['modBuild'],contract=meta['contract'],markers={name:(root/name).read_text() for name in names})
if any(len(value)>32768 or '/home/' in value or '/mnt/' in value for value in data['markers'].values()):parser.error('Invalid public descriptor')
with args.output.open('x') as output:json.dump(data,output,indent=2);output.write('\n')
print(args.output)
