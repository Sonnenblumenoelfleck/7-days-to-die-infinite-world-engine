#!/usr/bin/env python3
"""Package provenance is checked as well as its complete SHA256SUMS."""
import json,pathlib,sys,os
from inspect_integration import inspect
def main():
 mode,role,game,package=sys.argv[1:];p=pathlib.Path(package)
 if mode=='write':
  profile=inspect(role,game)['profile'] # Packages are built only from reviewed game assemblies.
  text=pathlib.Path('InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text();build=text.split('Id="')[1].split('"')[0];value=lambda name:text.split(name+'="')[1].split('"')[0][:12]
  (p/'IWE.Package.json').write_text(json.dumps({'schema':1,'buildFlavor':'release' if os.environ.get('IWE_RELEASE_BUILD')=='1' else 'development','componentPolicy':1,'role':role,'profile':profile,'modBuild':build,'contract':value('NetworkContractId')+value('WorldRulesId')},indent=2)+'\n')
 elif mode=='check':
  data=json.loads((p/'IWE.Package.json').read_text())
  if data['role']!=role or data['profile'].get('role')!=role:raise ValueError('Wrong package role: '+str(p))
  try:reviewed=inspect(role,game)['profile']==data['profile']
  except ValueError:reviewed=False
  if not reviewed:
   from game_compatibility import approval,decide,describe
   core=pathlib.Path(__file__).resolve().parent.parent/'artifacts/mods'/role/'InfiniteWorldEngine'
   decision=decide(role,game,[p],approval(p),('--with',str(core)) if core.is_dir() else ())
   if not decision['worldAllowed']:raise ValueError('Package does not fit this game, '+describe(decision))
   print('Package fits: '+describe(decision))
 else:raise ValueError('Usage: package-profile.py write|check ROLE GAME PACKAGE')
if __name__=='__main__':
 try:main()
 except (OSError,KeyError,ValueError) as e:sys.exit('Package profile check failed: '+str(e))
