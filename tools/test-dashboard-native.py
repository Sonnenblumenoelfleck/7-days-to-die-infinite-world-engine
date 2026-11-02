#!/usr/bin/env python3
"""Real allowlisted-build offline integration. Only a marked disposable runtime is accepted."""
import json,pathlib,subprocess,sys,time
sys.path.insert(0,str(pathlib.Path('InfiniteWorld.Admin.Server').resolve()))
from core import *
root=pathlib.Path(sys.argv[1]).resolve();label=sys.argv[2] if len(sys.argv)>2 else 'dashboard-native'
if not (root/'.iwe-test-environment').is_file() or pathlib.Path('artifacts/integration').resolve() not in root.parents:raise SystemExit('Marked disposable runtime required.')
process=subprocess.Popen(['bash','tools/run-server-test.sh',str(root),label,'offline'])
state=private_dir(root/'dashboard-state');audit=Audit(state);bridge=Bridge(DEFAULTS|{'BridgeDirectory':str(root/'userdata/IWE/Admin')},audit);evidence={'network_tested':False,'connected_player_permissions_tested':False,'native_results':[]}
def wait(predicate,seconds=120):
 end=time.monotonic()+seconds
 while time.monotonic()<end:
  bridge.refresh()
  result=predicate()
  if result:return result
  if process.poll() is not None:raise RuntimeError('Native process exited before bridge validation.')
  time.sleep(.15)
 raise TimeoutError('Native bridge timed out.')
try:
 wait(lambda:bridge.online() and bridge.data.get('phase')=='world_ready')
 wait(lambda:len(bridge.data['regions'])>=2,5)
 auto=Bridge(DEFAULTS|{'BridgeDirectory':'','AutoDiscover':True},audit);auto.refresh()
 if not auto.online() or auto.root!=bridge.root:raise RuntimeError('Process-based signed bridge discovery failed.')
 if auto.data['instance']!=bridge.data['instance'] or auto.data['pid']!=bridge.data['pid']:raise RuntimeError('Discovery points to another server instance.')
 expected=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())['profile']
 if bridge.data['gameVersion']!='3.4.0 b'+str(expected['build']):raise RuntimeError('Snapshot build differs from the installed server profile.')
 evidence['automaticDiscoveryVerified']=True
 evidence['matchedInstance']=bridge.data['instance'];evidence['matchedPid']=bridge.data['pid'];evidence['matchedBridgeDirectory']=str(bridge.root)
 evidence['gameVersion']=bridge.data['gameVersion'];evidence['native_snapshot']=bridge.status();evidence['transport']='signed filesystem IPC / original Unity server'
 # Offline identity is deliberately not a real connected account. No network/auth claims.
 target='Steam_76561198000000000'
 for level in (0,1000):
  if level==1000:
   denied=bridge.submit({'action':'set_permission','target':target,'permissionLevel':1000,'confirmed':True})
   refusal=wait(lambda: (lambda r:r if r.get('status')!='pending' else None)(bridge.result(denied['id'])),5)
   evidence['last_admin_guard']=refusal
   if refusal.get('success') or refusal.get('status')!='rejected':raise RuntimeError('Last-admin guard did not reject removal.')
  queued=bridge.submit({'action':'set_permission','target':target,'permissionLevel':level,'confirmed':True,'acknowledgeLastAdmin':True})
  result=wait(lambda: (lambda r:r if r.get('status')!='pending' else None)(bridge.result(queued['id'])),5)
  evidence['native_results'].append(result)
  if not result.get('success') or not result.get('persisted') or result.get('effectiveLevel') is not None:raise RuntimeError('Native direct permission verification failed: '+json.dumps(result))
 # Independent reader restart must reconnect to the same live process.
 other=Bridge(bridge.cfg,audit);other.refresh();assert other.online() and other.data['instance']==bridge.data['instance'];evidence['reader_reconnect']=True
 code=process.wait(timeout=45);bridge.refresh();evidence['server_exit_code']=code;evidence['offline_after_shutdown']=not bridge.online();evidence['final_snapshot']=bridge.status()
 if code or not evidence['offline_after_shutdown']:raise RuntimeError('Native shutdown failed.')
 evidence['passed']=True
finally:
 (root/'logs'/(label+'-bridge.json')).write_text(json.dumps(evidence,indent=2)+'\n')
 if process.poll() is None:process.wait(timeout=150)
print(json.dumps({'passed':True,'evidence':str(root/'logs'/(label+'-bridge.json'))}))
