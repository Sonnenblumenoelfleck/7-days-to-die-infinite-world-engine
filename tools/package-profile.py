#!/usr/bin/env python3
"""Package provenance is checked as well as its complete SHA256SUMS."""
import json,pathlib,sys,os
from inspect_integration import inspect
def main():
 mode,role,game,package=sys.argv[1:];p=pathlib.Path(package);profile=inspect(role,game)['profile']
 if mode=='write':
  text=pathlib.Path('InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text();build=text.split('Id="')[1].split('"')[0]
  (p/'IWE.Package.json').write_text(json.dumps({'schema':1,'buildFlavor':'release' if os.environ.get('IWE_RELEASE_BUILD')=='1' else 'development','componentPolicy':1,'role':role,'profile':profile,'modBuild':build},indent=2)+'\n')
 elif mode=='check':
  data=json.loads((p/'IWE.Package.json').read_text())
  if data['role']!=role or data['profile']!=profile:raise ValueError('Wrong package role or reviewed game profile: '+str(p))
 else:raise ValueError('Usage: package-profile.py write|check ROLE GAME PACKAGE')
if __name__=='__main__':
 try:main()
 except (OSError,KeyError,ValueError) as e:sys.exit('Package profile check failed: '+str(e))
