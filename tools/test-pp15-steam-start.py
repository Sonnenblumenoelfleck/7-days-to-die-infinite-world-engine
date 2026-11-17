#!/usr/bin/env python3
"""Launch actual Steam app, original game files, native user Mods directory only."""
import os,pathlib,subprocess,time,sys,json
REPO=pathlib.Path(__file__).resolve().parents[1];root=REPO/'artifacts/integration/pp15-dashboard-multiplayer-01-client'
if not (root/'logs/pp15-session-02/pp15-explicit-native-driver').exists():raise SystemExit('Install isolated acceptance driver first')
for proc in pathlib.Path('/proc').glob('[0-9]*/comm'):
 try:
  if proc.read_text().strip()=='7DaysToDie.x86_64':raise SystemExit('A game client is already running')
 except (OSError,PermissionError):pass
log=root/'logs/pp15-steam-original-02.log'
if log.exists():raise SystemExit('Refusing to overwrite previous native evidence')
args=['steam','-applaunch','251570','-EACEnabled=false','-force-glcore','-UserDataFolder='+str(root/'userdata'),'-logfile',str(log)]
print('Actual Steam app launch; no IWE environment, no runtime copy, no graphics size/mode overrides.',flush=True)
# Do not leak an inherited development profile into Steam. Nothing global changes.
env={k:v for k,v in os.environ.items() if not k.startswith('IWE_')}
with (root/'logs/pp15-steam-launcher-02.log').open('x') as output:
 subprocess.run(args,env=env,stdout=output,stderr=subprocess.STDOUT,timeout=30,check=True)
print(json.dumps({'kind':'steam-applaunch-original-client','log':str(log),'testUserMods':str(root/'userdata/Mods'),'graphicsOverrides':['OpenGL renderer only'],'noIweEnvironment':True}),flush=True)
