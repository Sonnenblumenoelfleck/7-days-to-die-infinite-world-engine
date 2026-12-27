#!/usr/bin/env python3
"""Real authenticated A→B→A test; only new independent save/runtime copies."""
import argparse,http.client,json,os,pathlib,re,secrets,shutil,subprocess,sys,threading,time,xml.etree.ElementTree as ET
REPO=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(REPO/'InfiniteWorld.Admin.Server'))
from core import Auth,Audit,Bridge,atomic_write,private_dir
from worlds import Worlds,tail_text
from server import Server,Handler
from lifecycle import Lifecycle
p=argparse.ArgumentParser();p.add_argument('--detach',action='store_true');p.add_argument('--with-player',action='store_true');p.add_argument('--run-id',default=time.strftime('%Y%m%dT%H%M%S'));a=p.parse_args()
if not re.fullmatch(r'[A-Za-z0-9_-]{1,40}',a.run_id):p.error('Invalid isolated run ID')
case=REPO/('artifacts/analysis/pp15/world-switch-'+a.run_id)
if a.detach:
 case.mkdir(parents=True,exist_ok=False)
 with (case/'driver.log').open('x') as log:child=subprocess.Popen([sys.executable,str(pathlib.Path(__file__).resolve()),'--run-id',a.run_id]+(['--with-player'] if a.with_player else []),cwd=REPO,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
 print('Bounded native world-switch test PID='+str(child.pid));raise SystemExit()
case.mkdir(parents=True,exist_ok=True)
if (case/'result.json').exists():raise RuntimeError('Unused evidence directory required')
base=REPO/'artifacts/integration';roots=[]
for label,source,port in [('a','pp15-switch-05-a',26970),('b','pp15-switch-05-b',26960)]:
 for role in ('server','client'):
  src=base/(source+'-'+role);dst=base/('pp15-switch-'+a.run_id+'-'+label+'-'+role)
  if dst.exists():raise RuntimeError('Unused isolated roots required')
  if not (src/'.iwe-test-environment').exists():raise RuntimeError('Marked source required')
  def ignore(path,names):
   at=pathlib.Path(path)
   if at==src:return [n for n in ('logs','test-components') if n in names]
   if at.name=='Mods':return [n for n in names if n.startswith('ZZZ_')]
   return []
  shutil.copytree(src,dst,symlinks=True,ignore=ignore);(dst/'logs').mkdir();
  if role=='server':shutil.copy2(src/'logs/bootstrap-first-result.json',dst/'logs/bootstrap-first-result.json')
  (dst/'.iwe-benchmark-environment').write_text('Isolated PP15 world switch\n');(dst/'.iwe-dashboard-native-test').write_text(dst.name[:-7]+'\n')
  if role=='server':
   tree=ET.parse(dst/'runtime/serverconfig.xml')
   for node in tree.getroot():
    if node.get('name') in ('ServerPort','TelnetPort','ServerMaxPlayerCount'):node.set('value',{'ServerPort':str(port),'TelnetPort':str(port+3),'ServerMaxPlayerCount':'8'}[node.get('name')])
   atomic_write(dst/'runtime/serverconfig.xml',ET.tostring(tree.getroot(),encoding='utf-8'));roots.append(dst)
cfg={'Port':8081,'BindAddress':'127.0.0.1','Enabled':True,'StateDirectory':str(case/'auth'),'WorldStateDirectory':str(case/'worlds'),'BridgeDirectory':str(roots[0]/'userdata/IWE/Admin'),'AutoDiscover':False,'DemoMode':False,'MetricsHistorySeconds':600,'WorldUpdateIntervalMs':2000,'PlayerUpdateIntervalMs':500}
private_dir(case/'auth');auth=Auth(case/'auth')
# A private fixture session uses the same HTTP authentication/CSRF validation.
password=secrets.token_urlsafe(24);auth.set_password(password);token,csrf=auth.login(password)
audit=Audit(case/'auth');bridge=Bridge(cfg,audit);bridge.start();worlds=Worlds(cfg,bridge,audit);server=Server(('127.0.0.1',8081),Handler);server.app={'cfg':cfg,'auth':auth,'audit':audit,'bridge':bridge,'worlds':worlds};threading.Thread(target=server.serve_forever,daemon=True).start()
result={'passed':False,'events':[],'cleanup':[],'playersDuringSwitchTested':False}
def record(phase,value):
 result['events'].append({'phase':phase,'value':value,'utc':time.time()});atomic_write(case/'result.json',json.dumps(result,indent=2).encode());print(json.dumps(result['events'][-1]),flush=True)
def api(path,body=None):
 c=http.client.HTTPConnection('127.0.0.1',8081,timeout=60);headers={'Cookie':'iwe_session='+token}
 if body is not None:headers.update({'Origin':'http://127.0.0.1:8081','Content-Type':'application/json','X-CSRF-Token':csrf})
 c.request('POST' if body is not None else 'GET','/api/'+path,None if body is None else json.dumps(body),headers);r=c.getresponse();data=json.loads(r.read());code=r.status;c.close()
 if code>=400:raise RuntimeError(str(code)+' '+str(data))
 return data
def ready(target,previous=None):
 deadline=time.monotonic()+1500
 while time.monotonic()<deadline:
  state=api('status');job=api('server/settings')['restart']
  if job['state']=='Failed':raise RuntimeError(job.get('error'))
  if state['online'] and state['data']['phase']=='world_ready' and state['data']['worldId']==target['worldId'] and (previous is None or job['state']=='Ready' and state['data']['instance']!=previous):return state
  if (previous is None or job['state']=='Initializing') and worlds.process is not None and worlds.process.poll() is not None:raise RuntimeError('Native launcher exited')
  time.sleep(1)
 raise RuntimeError('Bounded native readiness timeout')
def wait_player(label):
 deadline=time.monotonic()+600;heartbeat=base/'pp15-dashboard-multiplayer-01-client/logs/pp15-session-05/pp15-heartbeat.json'
 record('awaitPlayer'+label,{'deadlineSeconds':600})
 while time.monotonic()<deadline:
  players=api('players')['players']
  if any(p.get('connected') for p in players) and heartbeat.exists() and time.time()-heartbeat.stat().st_mtime<8:
   data=json.loads(heartbeat.read_text())
   if data.get('godBuff') and data.get('nativeMeshes',0)>0 and not data.get('menuBackground') and not data.get('loadingScreen'):
    if not (case/'player-visual-approved').exists():time.sleep(1);continue
    record('playerConfirmed'+label,{'connected':True,'godBuff':True,'nativeMeshes':data['nativeMeshes']});return
  time.sleep(1)
 raise RuntimeError('Connected protected player was not confirmed')
try:
 discovered=api('worlds')['worlds'];targets=[next(w for w in discovered if w['location']==str(root)) for root in roots]
 if targets[0]['worldId']==targets[1]['worldId']:raise RuntimeError('Distinct actual worlds required')
 for target in targets:api('worlds/import',{'id':target['id']})
 api('worlds/select',{'id':targets[0]['id']});record('startA',api('worlds/start',{}));state=ready(targets[0]);record('readyA',state['data']);previous=state['data']['instance']
 if a.with_player:wait_player('InitialA');result['playersDuringSwitchTested']=True
 for label,target in [('B',targets[1]),('A',targets[0])]:
  api('worlds/select',{'id':target['id']});record('selected'+label,api('server/settings'));
  if label=='B':record('targetSlotsB',api('server/slots',{'maxPlayers':12}))
  record('restartTo'+label,api('server/restart',{'confirmed':True}));state=ready(target,previous);previous=state['data']['instance'];terminal=api('server/terminal');logs=terminal['rows']
  if terminal['worldId']!=target['worldId'] or terminal['instance']!=previous or terminal['build']!=target['serverBuild']:raise RuntimeError('Terminal/status instance mismatch')
  if bridge.root!=pathlib.Path(target['location'])/'userdata/IWE/Admin':raise RuntimeError('Terminal root not rebound')
  if not logs:raise RuntimeError('New instance logs missing')
  record('ready'+label,{'data':state['data'],'logRows':len(logs),'terminalInstance':bridge.data['instance'],'build':target['serverBuild']})

 record('sameWorldSlots',api('server/slots',{'maxPlayers':16}));api('server/restart',{'confirmed':True});state=ready(targets[0],previous)
 if state['data']['maxPlayers']!=16:raise RuntimeError('Slot change not active')
 record('sameWorldRestart',{'worldId':state['data']['worldId'],'activeSlots':16});result['passed']=True
except Exception as e:result['error']=str(e);record('failed',str(e))
finally:
 # Let a captured restart reach a terminal state before releasing its sources.
 deadline=time.monotonic()+1600
 while worlds.lifecycle.lock.locked() and time.monotonic()<deadline:time.sleep(.5)
 for root in roots:
  try:
   b=Bridge({**cfg,'BridgeDirectory':str(root/'userdata/IWE/Admin')},audit);b.refresh()
   if b.online():
    pid=b.data['pid'];identity=Lifecycle.identity(root,pid);_,_,c=Lifecycle.config(root)
    if not Lifecycle.owns_port(pid,int(c['TelnetPort'])):raise RuntimeError('Console ownership mismatch')
    Lifecycle.console(c,'saveworld');Lifecycle.console(c,'shutdown');deadline=time.monotonic()+120
    while Lifecycle.identity(root,pid)==identity:
     if time.monotonic()>deadline:raise RuntimeError('Graceful cleanup timeout')
     time.sleep(.5)
   result['cleanup'].append({'root':root.name,'stopped':True})
  except Exception as e:result['cleanup'].append({'root':root.name,'error':str(e)});result['passed']=False
 server.shutdown();server.server_close();worlds.close();bridge.close();atomic_write(case/'result.json',json.dumps(result,indent=2).encode())
