#!/usr/bin/env python3
"""Check marked packages, configuration and exact peer profile before launching."""
import json,pathlib,subprocess,sys
root=pathlib.Path(sys.argv[1]).resolve();role=sys.argv[2]
try:
 for name in ('.iwe-test-environment','.iwe-coherent-profile','coherent-test.json'):
  if not (root/name).is_file():raise ValueError('Missing '+str(root/name))
 config=json.loads((root/'coherent-test.json').read_text())
 if config['role']!=role:raise ValueError('Test environment role differs')
 sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent));from game_compatibility import preflight
 builds=[];profiles=[]
 for mod in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
  package=root/'runtime/Mods'/mod
  subprocess.run([sys.executable,'tools/package_manifest.py','check',str(package)],check=True)
  data=json.loads((package/'IWE.Package.json').read_text())
  if data['role']!=role or data['profile']['role']!=role:raise ValueError('Wrong role in '+mod)
  profiles.append(data['profile'])
  builds.append(data['modBuild'])
 if len(set(builds))!=1:raise ValueError('IWE source builds differ')
 if profiles[0]!=profiles[1]:raise ValueError('Mod packages were built for different game references')
 if config['target']!='3.4.0 b'+str(profiles[0]['build']):raise ValueError('Test configuration and mod package differ')
 # The installed game may be newer than this reference; the shared check decides whether IWE may start with it.
 decision=preflight(role,root)
 # Parse profile using the actual native mod during its guarded startup; bound and require header here.
 raw=(root/'.iwe-coherent-profile').read_bytes()
 if len(raw)>4096 or not raw.startswith(b'IWE-COHERENT-2\n'):raise ValueError('Invalid coherent profile header/size')
 print('Coherent installation verified: '+profiles[0]['id']+' IWE '+builds[0]+'; game V'+decision['gameVersion']+' '+decision['status'])
except (OSError,ValueError,KeyError,subprocess.CalledProcessError,subprocess.TimeoutExpired) as e:sys.exit('Coherent preflight failed: '+str(e))
