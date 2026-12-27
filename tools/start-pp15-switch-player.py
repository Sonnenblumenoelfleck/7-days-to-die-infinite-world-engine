#!/usr/bin/env python3
"""Explicit isolated Steam player for the native world-switch integration test."""
import os,pathlib,subprocess,sys
REPO=pathlib.Path(__file__).resolve().parents[1];root=REPO/'artifacts/integration/pp15-dashboard-multiplayer-01-client';session=root/'logs/pp15-session-05';case=REPO/'artifacts/analysis/pp15/world-switch-05';game=pathlib.Path('/mnt/SSD_Data/steamapps/common/7 Days To Die')
for p in pathlib.Path('/proc').glob('[0-9]*/comm'):
 try:
  if p.read_text().strip()=='7DaysToDie.x86_64':raise SystemExit('An existing game client must not be disturbed')
 except OSError:pass
if not all((root/n).exists() for n in ('.iwe-test-environment','.iwe-benchmark-environment')):raise SystemExit('Explicit isolated player root required')
session.mkdir(exist_ok=False);(session/'pp15-explicit-native-driver').write_text('Explicit native A/B restart test; never packaged.\n');(session/'pp15-connect-request').write_text('Explicit initial Direct Connect to isolated A after 75 seconds main menu.\n')
source=case/'Preview15WorldSwitchPlayer.cs';source.write_text((REPO/'tools/Preview15SteamClientProbe.cs').read_text().replace('pp15-session-02','pp15-session-05'))
out=root/'userdata/Mods/ZZZ_Preview15SteamClientProbe';out.mkdir(exist_ok=False)
cmd='source tools/compiler-env.sh\nmanaged="'+str(game/'7DaysToDie_Data/Managed')+'"\n"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib '+ ' '.join('"-r:$managed/'+n+'"' for n in ('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','UnityEngine.CoreModule.dll','UnityEngine.ScreenCaptureModule.dll','Assembly-CSharp.dll','MemoryPack.dll'))+' "-r:'+str(root/'userdata/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll')+'" -out:"'+str(out/'Preview15SteamClientProbe.dll')+'" "'+str(source)+'"'
subprocess.run(['bash','-c',cmd],cwd=REPO,check=True)
(out/'ModInfo.xml').write_text('<xml><Name value="ZZZ_Preview15SteamClientProbe"/><DisplayName value="Isolated PP15 switch player"/><Author value="IWE test"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>')
env={k:v for k,v in os.environ.items() if not k.startswith('IWE_')};log=root/'logs/pp15-steam-original-05.log'
if log.exists():raise SystemExit('Evidence path already exists')
with (session/'steam-launcher.log').open('x') as stream:subprocess.run(['steam','-applaunch','251570','-EACEnabled=false','-force-glcore','-UserDataFolder='+str(root/'userdata'),'-logfile',str(log)],env=env,stdout=stream,stderr=subprocess.STDOUT,timeout=30,check=True)
print('Original Steam client launched with explicit isolated test driver; no graphics resolution/mode overrides.')
