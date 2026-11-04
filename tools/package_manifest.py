#!/usr/bin/env python3
import hashlib,pathlib,sys
p=pathlib.Path(sys.argv[2]);files={f.relative_to(p).as_posix():f for f in p.rglob("*") if f.is_file() and f.name!='SHA256SUMS' and not f.name.endswith('.mdb')}
if sys.argv[1]=='write':
 (p/'SHA256SUMS').write_text(''.join(hashlib.sha256(f.read_bytes()).hexdigest()+'  '+n+'\n' for n,f in sorted(files.items())))
elif sys.argv[1]=='check':
 expected={}
 for line in (p/'SHA256SUMS').read_text().splitlines():
  digest,name=line.split('  ',1)
  if (pathlib.PurePosixPath(name).is_absolute() or ".." in pathlib.PurePosixPath(name).parts or "\\" in name) or name in expected:sys.exit('Invalid package manifest')
  expected[name]=digest
 if set(expected)!=set(files):sys.exit('Package file list differs from manifest')
 for name,digest in expected.items():
  if hashlib.sha256(files[name].read_bytes()).hexdigest()!=digest:sys.exit('Package hash mismatch: '+name)
 print('Package manifest verified: '+str(p))
else:sys.exit('Usage: package_manifest.py write|check PACKAGE_DIRECTORY')
