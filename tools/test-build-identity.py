#!/usr/bin/env python3
"""Generated Python caches must not change source identities or release handshakes."""
import pathlib,shutil,subprocess,sys,tempfile
repo=pathlib.Path(__file__).resolve().parent.parent
with tempfile.TemporaryDirectory(prefix='iwe-source-identity-') as tmp:
 root=pathlib.Path(tmp);(root/'tools').mkdir();shutil.copy2(repo/'tools/generate-build-identity.py',root/'tools/generate-build-identity.py')
 for name in ('pp15-generator-contract.py','legacy-generator-contract.py','legacy-generator-contract.json'):shutil.copy2(repo/'tools'/name,root/'tools'/name)
 for pattern in ('InfiniteWorld.*/*.cs','Compatibility/game-profiles.json','Compatibility/*-methods.json','Packaging/**/*'):
  for p in repo.glob(pattern):
   if not p.is_file() or '__pycache__' in p.parts:continue
   q=root/p.relative_to(repo);q.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,q)
 def build():return subprocess.check_output([sys.executable,str(root/'tools/generate-build-identity.py')],text=True)
 before=build();cache=root/'Packaging/ClientRelease/__pycache__';cache.mkdir();(cache/'launcher.pyc').write_bytes(b'generated-cache-with-private-local-path')
 assert build()==before,'Python cache changed multiplayer build identity'
 (cache/'launcher.pyc').write_bytes(b'different-generated-bytes');assert build()==before
 with (root/'Packaging/ClientRelease/launch-iwe-client.py').open('a') as f:f.write('\n# actual source edit\n')
 assert build()!=before,'Actual launcher source edit must change build identity'
 generated=root/'InfiniteWorld.Core/BuildIdentity.Generated.cs';stamp=generated.read_bytes();names=subprocess.check_output([sys.executable,str(root/'tools/generate-build-identity.py'),'--print'],text=True).split()
 assert len(set(names))==2 and any(('Id="'+n+'"').encode() in stamp for n in names),'Printed identity must match the generated one'
 with (root/'Packaging/ClientRelease/launch-iwe-client.py').open('a') as f:f.write('\n# newer sources\n')
 later=subprocess.check_output([sys.executable,str(root/'tools/generate-build-identity.py'),'--print'],text=True).split()
 assert not set(names)&set(later) and generated.read_bytes()==stamp,'Older packages must be recognisable without rewriting anything'
 print('PASS source identity: generated caches ignored, real source changes and older packages detected (5 checks)')
