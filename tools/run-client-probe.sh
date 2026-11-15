#!/usr/bin/env bash
# Diagnostic load-only probe. It does not test rendering or a server connection.
set -euo pipefail
cd "$(dirname "$0")/.."
test_dir="${1:?Usage: run-client-probe.sh MARKED_TEST_DIRECTORY}"
python3 - "$test_dir" "${2:-}" <<'PY'
import json,os,pathlib,signal,subprocess,sys,re
root=pathlib.Path(sys.argv[1]).resolve()
if not (root/'.iwe-test-environment').is_file():sys.exit('A marked isolated client runtime is required.')
label=sys.argv[2]
if label and not re.fullmatch('[A-Za-z0-9_-]+',label):sys.exit('Invalid probe label')
runtime=root/'runtime';log=root/'logs'/((label or 'client-headless')+'.log')
if log.exists():sys.exit('Refusing to overwrite client evidence.')
env=os.environ.copy();env.update(HOME=str(root/'home'),XDG_CONFIG_HOME=str(root/'home/.config'),XDG_DATA_HOME=str(root/'home/.local/share'),LD_LIBRARY_PATH=str(runtime),IWE_TEST_ROOT=str(root),IWE_TEST_SHUTDOWN_SECONDS='10')
sys.path.insert(0,'tools')
from isolated_test_control import scope as test_control_scope
production=json.loads((runtime/'Mods/InfiniteWorldEngine/IWE.Package.json').read_text()).get('buildFlavor')=='release'
if production:
 env.update(IWE_ISOLATED_TEST_CONTROL='1',IWE_TEST_CONTROL_ROLE='client')
args=[str(runtime/'7DaysToDie.x86_64'),'-batchmode','-nographics','-logfile',str(log),'-UserDataFolder='+str(root/'userdata'),'-EACEnabled=false']
forced=False
with test_control_scope(root,'client',label or 'client-headless',production), (root/'logs'/((label+'-stdout' if label else 'client-stdout')+'.log')).open('w') as out:
 p=subprocess.Popen(args,cwd=runtime,env=env,stdout=out,stderr=subprocess.STDOUT)
 try:code=p.wait(timeout=120)
 except subprocess.TimeoutExpired:
  forced=True;p.send_signal(signal.SIGINT)
  try:code=p.wait(timeout=10)
  except subprocess.TimeoutExpired:p.kill();code=p.wait()
text=log.read_text(errors='replace') if log.exists() else ''
markers=['[IWE] PROFILE_ACCEPTED role=client','[IWE] MOD_INITIALIZED client','[IWE] CLIENT_SHUTDOWN_COMPLETE']
result={'scope':'headless load only','exit_code':code,'interrupted':forced,'missing_markers':[m for m in markers if m not in text],'rendering_tested':False,'vulkan_tested':False,'network_tested':False}
(root/'logs'/((label+'-result' if label else 'client-result')+'.json')).write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
if forced or code!=0 or result['missing_markers']:sys.exit(1)
PY
