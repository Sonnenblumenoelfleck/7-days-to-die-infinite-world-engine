#!/usr/bin/env bash
# Real Unity process test; offline is explicit and never counted as a network test.
set -euo pipefail
cd "$(dirname "$0")/.."
test_dir="${1:?Usage: run-server-test.sh TEST_DIRECTORY LABEL normal|offline}"
label="${2:?Unique log label required}"
mode="${3:-normal}"
python3 - "$test_dir" "$label" "$mode" <<'PY'
import json,os,pathlib,re,signal,subprocess,sys,time,xml.etree.ElementTree as ET
root=pathlib.Path(sys.argv[1]).resolve();label=sys.argv[2];mode=sys.argv[3]
if not (root/'.iwe-test-environment').is_file() or mode not in ('normal','offline') or not re.fullmatch('[A-Za-z0-9_-]+',label):sys.exit('Invalid marked test directory, label or mode.')
runtime=root/'runtime';log=root/'logs'/(label+'.log')
if log.exists():sys.exit('Refusing to overwrite existing test evidence.')
source=pathlib.Path((root/'.iwe-test-environment').read_text().strip())
(runtime/'platform.cfg').write_bytes((source/'platform.cfg').read_bytes())
tree=ET.parse(runtime/'serverconfig.xml')
if mode=='offline':
 (runtime/'platform.cfg').write_text('platform=Local\ncrossplatform=None\nserverplatforms=\n')
 for el in tree.getroot().findall('property'):
  if el.get('name')=='ServerDisabledNetworkProtocols':el.set('value','LiteNetLib,SteamNetworking')
  if el.get('name')=='TelnetEnabled':el.set('value','false')
tree.write(runtime/'test-serverconfig.xml',encoding='utf-8',xml_declaration=True)
modded=(runtime/'Mods/InfiniteWorldEngine/ModInfo.xml').is_file()
sys.path.insert(0,'tools')
from isolated_test_control import scope as test_control_scope
production=modded and json.loads((runtime/'Mods/InfiniteWorldEngine/IWE.Package.json').read_text()).get('buildFlavor')=='release'
seconds=int(os.environ.get('IWE_TEST_RUN_SECONDS','10'))
if not 10<=seconds<=300:sys.exit('Test duration must be 10..300 seconds.')
env=os.environ.copy();env.update(HOME=str(root/'home'),XDG_CONFIG_HOME=str(root/'home/.config'),XDG_DATA_HOME=str(root/'home/.local/share'),LD_LIBRARY_PATH=str(runtime),IWE_TEST_ROOT=str(root),IWE_TEST_SHUTDOWN_SECONDS=str(seconds))
if production:
 env.update(IWE_ISOLATED_TEST_CONTROL='1',IWE_TEST_CONTROL_ROLE='server')
args=[str(runtime/'7DaysToDieServer.x86_64'),'-logfile',str(log),'-quit','-batchmode','-nographics','-dedicated','-configfile='+str(runtime/'test-serverconfig.xml'),'-UserDataFolder='+str(root/'userdata')]
print('Starting real dedicated server; mode='+mode+' modded='+str(modded),flush=True)
forced=False;started=time.monotonic()
with test_control_scope(root,'server',label,production), (root/'logs'/(label+'-stdout.log')).open('w') as output:
 process=subprocess.Popen(args,cwd=runtime,env=env,stdout=output,stderr=subprocess.STDOUT)
 try:
  while process.poll() is None:
   text=log.read_text(errors='replace') if log.exists() else ''
   if modded and ('Failed initializing ModAPI instance' in text or 'WORLD_START_FAILED' in text):
    # A required adapter failed; do not keep a nonfunctional server alive until timeout.
    process.send_signal(signal.SIGINT);forced=True;break
   if not modded and 'StartGame done' in text:
    # Baseline has no test mod/telnet in offline mode. Startup proof only; do not claim graceful shutdown.
    process.send_signal(signal.SIGINT);forced=True;break
   if time.monotonic()-started>max(180,seconds+90):
    process.send_signal(signal.SIGINT);forced=True;break
   time.sleep(.5)
  try:code=process.wait(timeout=15)
  except subprocess.TimeoutExpired:process.kill();code=process.wait();forced=True
 finally:
  if process.poll() is None:process.kill();process.wait()
text=log.read_text(errors='replace') if log.exists() else ''
sys.path.insert(0,'tools');from inspect_integration import inspect
build=inspect('server',runtime)['profile']['build']
required=['Version: V 3.4.0 (b'+str(build)+')','StartGame done']
if modded:required+=['[IWE] PROFILE_ACCEPTED role=server','[IWE] MOD_INITIALIZED server','[IWE] WORLD_START','[IWE] WORLD_MANAGER_INITIALIZED','[IWE] SESSION_READY','[IWE] WORLD_END','[IWE] SESSION_SAVED','residentRegions=0','[IWE] SHUTDOWN_COMPLETE sessionClosed=True']
if modded and env.get('IWE_NATIVE_TERRAIN')=='coherent-v2':required+=['[IWE] COHERENT_ARMED','[IWE] COHERENT_WORLD_READY']
if modded and env.get('IWE_INFINITE_WORLD')=='1':required+=['[IWE] M6_ARMED','[IWE] M6_WORLD_START']
if modded and env.get('IWE_ADVANCED_WORLD')=='1':required+=['[IWE] M8_ARMED']
missing=[s for s in required if s not in text]
from native_log_validation import iwe_errors
errors=iwe_errors(text)
result={'mode':mode,'modded':modded,'exit_code':code,'interrupted':forced,'startup_observed':'StartGame done' in text,'missing_markers':missing,'iwe_errors':errors,'network_tested':False,'duration_seconds':round(time.monotonic()-started,2),'log':str(log)}
(root/'logs'/(label+'-result.json')).write_text(json.dumps(result,indent=2)+'\n')
print(json.dumps(result,indent=2))
if missing or errors or (modded and (forced or code!=0)):sys.exit(1)
PY
