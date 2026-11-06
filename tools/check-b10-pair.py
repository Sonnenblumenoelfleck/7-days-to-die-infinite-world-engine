#!/usr/bin/env python3
"""Installed package/profile consistency only. Does not claim a real network handshake."""
import hashlib,json,pathlib,subprocess,sys
if len(sys.argv)!=3:sys.exit('Usage: check-b10-pair.py SERVER_ROOT CLIENT_ROOT')
try:
 roots=[pathlib.Path(s).resolve() for s in sys.argv[1:]];data=[]
 for role,root in zip(('server','client'),roots):
  subprocess.run([sys.executable,'tools/check-coherent-installation.py',str(root),role],check=True)
  package=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
  if package['profile']['build']!=10:raise ValueError('b10 required on both sides')
  data.append(package)
 if data[0]['modBuild']!=data[1]['modBuild']:raise ValueError('IWE source builds differ')
 profiles=[(r/'.iwe-coherent-profile').read_bytes() for r in roots]
 if profiles[0]!=profiles[1]:raise ValueError('Coherent profiles differ')
 import xml.etree.ElementTree as ET
 worlds=[]
 for r in roots:
  tree=ET.parse(r/'runtime/serverconfig.xml') if (r/'runtime/serverconfig.xml').is_file() else None
  # The standalone descriptor is copied identically to both roles.
  definitions=list((r/'runtime/Data/Worlds').glob('*/IWE.World.json'))
  if len(definitions)==1:worlds.append(definitions[0].parent)
  elif (r/'runtime/Data/Worlds/IWE_World_001').is_dir():worlds.append(r/'runtime/Data/Worlds/IWE_World_001')
  else:worlds.append(r/'runtime/Data/Worlds/IWE_CoherentLab')
 files=[{p.relative_to(w).as_posix():p for p in w.rglob('*') if p.is_file()} for w in worlds]
 if not files[0] or set(files[0])!=set(files[1]):raise ValueError('Finite Coherent test-world assets missing or file sets differ')
 for name in files[0]:
  with files[0][name].open('rb') as a,files[1][name].open('rb') as b:
   if hashlib.file_digest(a,'sha256').digest()!=hashlib.file_digest(b,'sha256').digest():raise ValueError('Client/server world asset differs: '+name)
 result={'game':'3.4.0 b10','modBuild':data[0]['modBuild'],'profileFileSha256':hashlib.sha256(profiles[0]).hexdigest(),'roles':['server','client'],'installedPackagesVerified':True,'matchingFiniteWorldAssets':len(files[0]),'networkHandshakeTested':False}
 print(json.dumps(result,indent=2))
except (OSError,ValueError,KeyError,subprocess.CalledProcessError) as e:sys.exit('b10 pair preflight failed: '+str(e))
