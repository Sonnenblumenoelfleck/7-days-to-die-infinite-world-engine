#!/usr/bin/env python3
"""Start scripts ask the same check that the mod runs at start (IWE.Compatibility.exe, InfiniteWorld.Core).

  python3 tools/game_compatibility.py server|client PREPARED_ROOT [--json]

Reads the game assembly without running it. Exit 0: IWE may start. Exit 3: refused, with the reason.
The result is kept in PREPARED_ROOT/logs/compatibility-last.json for the dashboard.
"""
import json,os,pathlib,subprocess,sys
MODS=('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain')

def executable():
 here=pathlib.Path(__file__).resolve().parent
 for path in (here.parent/'artifacts/IWE.Compatibility.exe',here/'IWE.Compatibility.exe'):
  if path.is_file():return path
 raise ValueError('IWE.Compatibility.exe is missing. Run tools/build-compatibility.sh.')

def approval(root):
 text=os.environ.get('IWE_COMPATIBILITY_APPROVAL','');path=pathlib.Path(root)/'.iwe-compatibility-approval'
 if path.is_file() and path.stat().st_size<4096:text+=' '+path.read_text()
 return ','.join(text.replace(',',' ').split())

def decide(role,game,mods,codes='',extra=()):
 command=['mono',str(executable()),'check',role,str(game),*map(str,mods),*extra]
 if codes:command+=['--approval',codes]
 # Without a Core library beside the program it uses the one of the checked package.
 env=os.environ|{'MONO_PATH':os.pathsep.join(map(str,mods))}
 result=subprocess.run(command,capture_output=True,text=True,timeout=300,env=env)
 if result.returncode not in (0,3):raise ValueError('Compatibility check failed: '+(result.stderr.strip() or 'exit code '+str(result.returncode)))
 decision=json.loads(result.stdout)
 if decision.get('schema')!=1 or type(decision.get('worldAllowed')) is not bool or decision['worldAllowed']!=(result.returncode==0):raise ValueError('Compatibility check gave no clear answer')
 return decision

def describe(decision):
 text='game V'+decision['gameVersion']+' '+decision['status']+(' (not tested in the game)' if not decision['tested'] else '')
 if decision.get('reason'):text+=': '+decision['reason']
 first=next((c for c in decision['components'] if c['critical'] and c.get('reason')),None)
 if first:text+=' ['+first['name']+': '+first['reason']+']'
 if not decision['worldAllowed'] and decision.get('approvalCode'):text+='. After a backup and your own review: write '+decision['approvalCode']+' to .iwe-compatibility-approval in the server or client folder'
 return text

def preflight(role,root):
 """Decision for a prepared environment. Raises ValueError if IWE must not start."""
 root=pathlib.Path(root);game=root/'runtime';decision=decide(role,game,[game/'Mods'/m for m in MODS],approval(root))
 logs=root/'logs'
 if logs.is_dir():
  temp=logs/('.compatibility-'+str(os.getpid())+'.tmp')
  try:temp.write_text(json.dumps(decision,indent=2)+'\n');os.replace(temp,logs/'compatibility-last.json')
  except OSError as error:print('Compatibility result not stored: '+str(error),file=sys.stderr)
 if not decision['worldAllowed']:raise ValueError('IWE start refused, '+describe(decision))
 return decision

def main():
 args=[a for a in sys.argv[1:] if a!='--json']
 if len(args)!=2 or args[0] not in ('server','client'):sys.exit(__doc__)
 try:decision=preflight(*args)
 except (OSError,ValueError,KeyError,subprocess.TimeoutExpired) as error:print(error,file=sys.stderr);return 3
 print(json.dumps(decision,indent=2) if '--json' in sys.argv else 'IWE may start: '+describe(decision));return 0
if __name__=='__main__':sys.exit(main())
