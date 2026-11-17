#!/usr/bin/env python3
"""Bounded real HTTP lifecycle test against an explicitly new PP15 runtime only."""
import argparse,http.client,json,os,pathlib,secrets,subprocess,sys,threading,time,xml.etree.ElementTree as ET
REPO=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(REPO/'InfiniteWorld.Admin.Server'))
from core import Auth,Audit,Bridge,atomic_write,private_dir
from worlds import Worlds,tail_text
from server import Server,Handler
p=argparse.ArgumentParser();p.add_argument('--detach',action='store_true');p.add_argument('--case',choices=('native-lifecycle-03','native-lifecycle-04'),default='native-lifecycle-03');p.add_argument('--reuse-running',action='store_true');a=p.parse_args();case=REPO/'artifacts/analysis/pp15'/a.case
if a.detach:
 case.mkdir(parents=True,exist_ok=True);log=(case/'driver.log').open('x');child=subprocess.Popen([sys.executable,str(pathlib.Path(__file__).resolve()),'--case',a.case]+(['--reuse-running'] if a.reuse_running else []),cwd=REPO,stdout=log,stderr=subprocess.STDOUT,start_new_session=True);print('PP15 lifecycle supervisor PID='+str(child.pid));raise SystemExit()
root=REPO/'artifacts/integration/pp15-dashboard-multiplayer-01-server';case.mkdir(parents=True,exist_ok=True)
if not all((root/n).is_file() for n in ('.iwe-test-environment','.iwe-benchmark-environment')):raise SystemExit('Explicit isolated PP15 root required')
path=root/'runtime/serverconfig.xml';tree=ET.parse(path)
for node in tree.getroot():
 if node.get('name') in ('ServerPort','TelnetPort','ServerMaxPlayerCount'):node.set('value',{'ServerPort':'26970','TelnetPort':'26973','ServerMaxPlayerCount':'8'}[node.get('name')])
atomic_write(case/'serverconfig-before-test.xml',path.read_bytes())
if not a.reuse_running:atomic_write(path,ET.tostring(tree.getroot(),encoding='utf-8'))
cfg={'Port':8083,'BindAddress':'127.0.0.1','Enabled':True,'StateDirectory':str(case/'auth'),'WorldStateDirectory':str(case/'worlds'),'BridgeDirectory':str(root/'userdata/IWE/Admin'),'AutoDiscover':False,'DemoMode':False,'MetricsHistorySeconds':600,'WorldUpdateIntervalMs':2000,'PlayerUpdateIntervalMs':500}
private_dir(case/'auth');auth=Auth(case/'auth');password=secrets.token_urlsafe(24);auth.set_password(password);audit=Audit(case/'auth');bridge=Bridge(cfg,audit);bridge.start();worlds=Worlds(cfg,bridge,audit);http_server=Server(('127.0.0.1',8083),Handler);http_server.app={'cfg':cfg,'auth':auth,'audit':audit,'bridge':bridge,'worlds':worlds};threading.Thread(target=http_server.serve_forever,daemon=True).start();token,csrf=auth.login(password)
def request(path,body=None,authorized=True):
 connection=http.client.HTTPConnection('127.0.0.1',8083,timeout=60);headers={'Host':'127.0.0.1:8083'}
 if authorized:headers['Cookie']='iwe_session='+token
 if body is not None:headers.update({'Content-Type':'application/json','Origin':'http://127.0.0.1:8083','X-CSRF-Token':csrf})
 connection.request('POST' if body is not None else 'GET','/api/'+path,None if body is None else json.dumps(body),headers);response=connection.getresponse();data=json.loads(response.read());code=response.status;connection.close()
 if code>=400:raise RuntimeError(str(code)+': '+str(data))
 return data
result={'kind':'real-dedicated-http-restart','normalDashboardTouched':False,'events':[],'passed':False}
def record(phase,value):result['events'].append({'phase':phase,'value':value,'utc':time.time()});atomic_write(case/'result.json',json.dumps(result,indent=2).encode());print(json.dumps(result['events'][-1]),flush=True)
try:
 entries=request('worlds');world=next(w for w in entries['worlds'] if w['location']==str(root));request('worlds/import',{'id':world['id']});request('worlds/select',{'id':world['id']});record('start',{'state':'AwaitingSameIsolatedServer'} if a.reuse_running else request('worlds/start',{}));deadline=time.monotonic()+900
 while time.monotonic()<deadline:
  state=request('status')
  if state['online'] and state['data']['phase']=='world_ready':break
  time.sleep(1)
 else:raise RuntimeError('Initial live server did not become ready')
 record('initialReady',request('server/settings'));record('slotsPending',request('server/slots',{'maxPlayers':16}));record('restart',request('server/restart',{'confirmed':True}));last=None;deadline=time.monotonic()+900
 while time.monotonic()<deadline:
  state=request('server/settings');job=state['restart']
  if job['state']!=last:record('restartPhase',state);last=job['state']
  if job['state']=='Failed':raise RuntimeError(job['error'])
  if job['state']=='Ready':break
  time.sleep(1)
 else:raise RuntimeError('Lifecycle test deadline exceeded')
 if state['active']!=16 or state['pending']!=16 or state['restartRequired']:raise RuntimeError('Native active slots not verified')
 result['passed']=True;record('finished',{'activeSlots':state['active'],'serverLeftRunningForClient':True})
 # Keep the test API alive briefly for the following client validation, bounded.
 atomic_write(case/'ready',b'ready\n');deadline=time.monotonic()+900
 while time.monotonic()<deadline and not (case/'finish').exists():time.sleep(1)
except Exception as e:result['error']=str(e);record('failed',str(e))
finally:
 http_server.shutdown();http_server.server_close();worlds.close();bridge.close();atomic_write(case/'result.json',json.dumps(result,indent=2).encode())
