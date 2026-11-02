#!/usr/bin/env python3
"""Check marked packages, configuration and exact peer profile before launching."""
import json,pathlib,subprocess,sys
root=pathlib.Path(sys.argv[1]).resolve();role=sys.argv[2]
try:
 for name in ('.iwe-test-environment','.iwe-coherent-profile','coherent-test.json'):
  if not (root/name).is_file():raise ValueError('Missing '+str(root/name))
 config=json.loads((root/'coherent-test.json').read_text())
 if config['role']!=role:raise ValueError('Test environment role differs')
 sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent));from inspect_integration import inspect
 profile=inspect(role,root/'runtime')['profile'];builds=[]
 for mod in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
  package=root/'runtime/Mods'/mod
  subprocess.run([sys.executable,'tools/package_manifest.py','check',str(package)],check=True)
  data=json.loads((package/'IWE.Package.json').read_text())
  if data['role']!=role or data['profile']!=profile:raise ValueError('Wrong role/profile in '+mod)
  builds.append(data['modBuild'])
 if len(set(builds))!=1:raise ValueError('IWE source builds differ')
 if config['target']!='3.4.0 b'+str(profile['build']):raise ValueError('Test configuration build differs')
 # Parse profile using the actual native mod during its guarded startup; bound and require header here.
 raw=(root/'.iwe-coherent-profile').read_bytes()
 if len(raw)>4096 or not raw.startswith(b'IWE-COHERENT-2\n'):raise ValueError('Invalid coherent profile header/size')
 print('Coherent installation verified: '+profile['id']+' IWE '+builds[0])
except (OSError,ValueError,KeyError,subprocess.CalledProcessError) as e:sys.exit('Coherent preflight failed: '+str(e))
