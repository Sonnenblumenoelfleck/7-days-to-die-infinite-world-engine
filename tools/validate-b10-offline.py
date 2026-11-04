#!/usr/bin/env python3
"""Real offline evidence only; never promotes this to network/graphics acceptance."""
import hashlib,json,pathlib,re,sqlite3,subprocess,sys
if len(sys.argv)!=3:sys.exit('Usage: validate-b10-offline.py SERVER_ROOT CLIENT_ROOT')
server,client=[pathlib.Path(s).resolve() for s in sys.argv[1:]]
def read(root,name):return json.loads((root/'logs'/name).read_text())
try:
 subprocess.run([sys.executable,'tools/check-b10-pair.py',str(server),str(client)],check=True)
 first=read(server,'b10-first-coherent.json');restart=read(server,'b10-restart-coherent.json');dashboard=read(server,'b10-dashboard-bridge.json');cl=read(client,'client-coherent.json')
 texts=[(server/'logs'/name).read_text() for name in ('b10-first.log','b10-restart.log')]
 runs=[re.search(r'SESSION_READY restoredRun=(\d+) currentRun=(\d+)',s) for s in texts]
 sys.path.insert(0,str(pathlib.Path('InfiniteWorld.Admin.Server').resolve()));from core import Bridge,DEFAULTS
 bridge=Bridge(DEFAULTS|{'BridgeDirectory':str(server/'userdata/IWE/Admin')},None);bridge.refresh()
 dbs=list((server/'userdata/IWE').glob('*/world.sqlite'));integrity=[]
 for p in dbs:
  with sqlite3.connect(p.as_uri()+'?mode=ro',uri=True) as connection:integrity.append(connection.execute('PRAGMA integrity_check').fetchall()==[('ok',)])
 fingerprint=hashlib.sha256((server/'.iwe-coherent-profile').read_bytes()).hexdigest()
 checks={'coherent_native_first':first['passed'] and first['marker']=='created','coherent_native_restart':restart['passed'] and restart['marker']=='restored','sqlite_run_restored':bool(all(runs) and runs[1][1]==runs[0][2] and int(runs[1][2])==int(runs[0][2])+1),'sqlite_integrity':bool(integrity) and all(integrity),'native_region_link':all(re.search(r'NATIVE_REGION_LINK chunks=[1-9]\d* players=0 regions=[1-9]',s) for s in texts),'same_native_client_profile':all('fingerprint='+fingerprint in s for s in texts+[(client/'logs/client-headless.log').read_text()]),'client_load_and_tile_data':cl['passed'],'dashboard_live_same_instance':dashboard['passed'] and dashboard['automaticDiscoveryVerified'] and dashboard['reader_reconnect'] and dashboard['gameVersion']=='3.4.0 b10','admin_direct_entries_persisted':len(dashboard['native_results'])==2 and all(r['success'] and r['persisted'] for r in dashboard['native_results']),'signed_final_snapshot':bridge.error is None and bridge.data is not None and bridge.data['instance']==dashboard['matchedInstance'] and bridge.data['pid']==dashboard['matchedPid'] and not bridge.data['online'],'dashboard_offline_after_shutdown':dashboard['offline_after_shutdown']}
 result={'checks':{k:bool(v) for k,v in checks.items()},'passed':all(checks.values()),'profileFingerprint':fingerprint,'networkHandshakeTested':False,'vulkanRenderingTested':False,'onlinePlayerPermissionsTested':False}
 (server/'logs/b10-offline-validation.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2));sys.exit(0 if result['passed'] else 1)
except (OSError,ValueError,KeyError,subprocess.CalledProcessError) as e:sys.exit('Offline evidence validation failed: '+str(e))
