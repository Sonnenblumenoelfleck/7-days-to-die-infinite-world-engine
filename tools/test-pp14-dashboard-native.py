#!/usr/bin/env python3
"""Opt-in HTTP/native PP14 integration. No test code is installed in release mods.
Uses the normal dashboard HTTP server and world registry, with isolated test login
credentials. Existing admin credentials and selected-world save data are untouched.
"""
import argparse,hashlib,http.cookiejar,json,os,pathlib,secrets,signal,socket,subprocess,sys,time,urllib.request,urllib.error,xml.etree.ElementTree as ET
repo=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(repo/'InfiniteWorld.Admin.Server'))
from core import Auth,config_load,private_dir,atomic_write
p=argparse.ArgumentParser();p.add_argument('--run-native',action='store_true');p.add_argument('--detach',action='store_true');p.add_argument('--case',required=True);p.add_argument('--start-server',action='store_true');p.add_argument('--http-port',type=int);p.add_argument('--large-lake-fixture',action='store_true');p.add_argument('--lowlands-bridge-fixture',action='store_true');p.add_argument('--game-port',type=int,default=26940);p.add_argument('--hold-seconds',type=int,default=0);a=p.parse_args()
if not a.run_native:p.error('Explicit --run-native required')
if not a.case.replace('-','').isalnum() or not 0<=a.hold_seconds<=1800:p.error('Safe unique case / bounded hold required')
if a.detach:
 log=repo/'artifacts/analysis/pp14'/(a.case+'-driver.log');log.parent.mkdir(parents=True,exist_ok=True)
 with log.open('x') as out:child=subprocess.Popen([sys.executable,str(pathlib.Path(__file__).resolve())]+[v for v in sys.argv[1:] if v!='--detach'],cwd=repo,stdout=out,stderr=subprocess.STDOUT,start_new_session=True)
 log.with_suffix('.pid').write_text(str(child.pid));print('Bounded native workflow PID='+str(child.pid)+' log='+str(log));raise SystemExit(0)
case=repo/'artifacts/analysis/pp14'/a.case
case.mkdir(exist_ok=False,parents=True);cfg=config_load(repo/'config/dashboard.json');cfg['StateDirectory']=str(case/'auth-state');cfg['WorldStateDirectory']=str(repo/'artifacts/dashboard/worlds');cfg['BridgeDirectory']='';cfg['AutoDiscover']=False
if a.http_port is not None:
 if not 1024<=a.http_port<=65535:p.error('Invalid HTTP port')
 cfg['Port']=a.http_port
if not 1024<=a.game_port<=65530:p.error('Invalid isolated game port')
port=int(cfg['Port']);base='http://127.0.0.1:'+str(port)
with socket.socket() as check:
 if check.connect_ex(('127.0.0.1',port))==0:raise SystemExit('Normal dashboard port occupied; no instance stopped.')
password=secrets.token_urlsafe(32);Auth(private_dir(case/'auth-state')).set_password(password);config=case/'dashboard-test.json';atomic_write(config,json.dumps({'Dashboard':cfg}).encode())
selected=pathlib.Path(cfg['WorldStateDirectory'])/'selected.json';old=selected.read_bytes() if selected.exists() else None
if old is not None:(case/'selected-before.json').write_bytes(old)
report={'kind':'actual-dashboard-http-and-native','auth':'isolated credentials; normal login/CSRF routes','phases':[],'selectionRestored':False,'nativeReady':False};job=None;dashboard=None;csrf=None
opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
def api(path,body=None):
 data=None if body is None else json.dumps(body).encode();headers={'Origin':base,'Content-Type':'application/json'}
 if csrf:headers['X-CSRF-Token']=csrf
 with opener.open(urllib.request.Request(base+'/api/'+path,data=data,headers=headers),timeout=40) as response:return json.load(response)
def save():atomic_write(case/'result.json',json.dumps(report,indent=2).encode())
try:
 with (case/'dashboard.log').open('w') as out:dashboard=subprocess.Popen(['bash','tools/start-dashboard.sh','--config',str(config)],cwd=repo,stdout=out,stderr=subprocess.STDOUT,start_new_session=True)
 for _ in range(100):
  try:
   api('worlds');raise RuntimeError('Unauthenticated world access allowed')
  except urllib.error.HTTPError as error:
   if error.code!=401:raise
   break
  except (OSError,urllib.error.URLError):
   if dashboard.poll() is not None:raise RuntimeError('Dashboard exited during startup')
   time.sleep(.1)
 else:raise RuntimeError('Dashboard readiness timeout')
 csrf=api('login',{'password':password})['csrf'];password=None;report['unauthenticatedRejected']=True
 schema=api('worlds/schema');report['build']=schema['build'];report['generator']=schema['generation'];listing=api('worlds');report['worldsBefore']=len(listing['worlds']);report['incompatibleVisible']=sum(not w['compatible'] for w in listing['worlds'])
 for invalid in ({'name':'../bad','seed':'414141'},{'name':'Invalid PP14 settings','seed':'414141','options':{'riverDensity':101}}):
  try:api('worlds/create',invalid);raise RuntimeError('Invalid world accepted')
  except urllib.error.HTTPError as error:
   if error.code!=400:raise
 report['invalidInputsRejected']=True
 draft={'name':'PP14 Workflow '+a.case[-16:],'seed':'414141','bootstrapSize':1024,'options':{'riverDensity':100,'riverSize':100,'lakeFrequency':100,'dryRiverbeds':0}}
 if a.large_lake_fixture or a.lowlands_bridge_fixture:draft['options'].update(riverSize=200,lakeSize=150,largeLakeFrequency=100)
 if a.lowlands_bridge_fixture:draft['options'].update(heightVariation=25,mountainHeight=0,roughness=0,valleyDepth=25)
 preview=api('world-preview',dict(draft,x='9',z='24',level=0,layers={'rivers':True,'bridges':True,'wilderness':False}));deadline=time.monotonic()+90
 while preview.get('state') in ('Queued','Generating') and time.monotonic()<deadline:time.sleep(.5);preview=api('world-jobs/'+preview['id'])
 report['preview']={'state':preview.get('state'),'error':preview.get('error'),'source':preview.get('data',{}).get('source'),'rivers':len(preview.get('data',{}).get('rivers',[]))}
 job=api('worlds/create',draft);report['jobId']=job['id'];(case/'job-id').write_text(job['id']);save();deadline=time.monotonic()+1800
 while time.monotonic()<deadline:
  job=api('world-jobs/'+job['id']);phase=(job['state'],job['progress'],job.get('phase',''))
  if not report['phases'] or tuple(report['phases'][-1]['phase'])!=phase:report['phases'].append({'phase':phase,'elapsed':job.get('elapsedSeconds')});save();print(json.dumps(report['phases'][-1]),flush=True)
  if job['state'] in ('Ready','Failed','Cancelled'):break
  time.sleep(1)
 if job['state']!='Ready':raise RuntimeError(job.get('error','Creation did not reach Ready'))
 report['nativeReady']=True;listing=api('worlds');world=next(w for w in listing['worlds'] if w['id']==job['worldId']);assert world['compatible'] and world['serverBuild']==schema['build'] and world['clientBuild']==schema['build'];report['world']=world
 root=pathlib.Path(world['location']);client=pathlib.Path(world['clientLocation']);native=(root/'logs/bootstrap-first.log').read_text();assert 'WORLD_MANAGER_INITIALIZED' in native and 'SESSION_READY' in native
 assert hashlib.sha256((root/'.iwe-advanced-profile').read_bytes()).hexdigest()==job['fingerprint'];report['fingerprintMatches']=True
 imported=api('worlds/import',{'id':world['id']});assert imported['filesMoved'] is False;api('worlds/select',{'id':world['id']});report['selectedCorrectPair']=api('worlds')['selected']['id']==world['id'];save()
 if a.start_server:
  tree=ET.parse(root/'runtime/serverconfig.xml');backup=root/'runtime/serverconfig-before-workflow-test.xml';backup.write_bytes((root/'runtime/serverconfig.xml').read_bytes())
  serverOptions={'ServerPort':str(a.game_port),'TelnetPort':str(a.game_port+3),'WebDashboardEnabled':'false'}
  if a.lowlands_bridge_fixture:serverOptions['ServerMaxAllowedViewDistance']='12'
  for key,value in serverOptions.items():
   node=next((v for v in tree.getroot() if v.get('name')==key),None)
   if node is None:node=ET.SubElement(tree.getroot(),'property',name=key)
   node.set('value',value)
  tree.write(root/'runtime/serverconfig.xml',encoding='utf-8',xml_declaration=True);report['serverStart']=api('worlds/start',{});save()
  deadline=time.monotonic()+180
  while time.monotonic()<deadline:
   logs=sorted(root.glob('logs/manual-server-*.log'))
   if logs and 'SESSION_READY' in logs[-1].read_text(errors='replace'):report['normalDashboardServerReady']=True;break
   time.sleep(1)
  if not report.get('normalDashboardServerReady'):raise RuntimeError('Selected-world server did not reach SESSION_READY')
  save();(case/'ready-for-client').write_text(str(root)+'\n'+str(client)+'\n');print('DASHBOARD_SELECTED_SERVER_READY '+str(root),flush=True)
  deadline=time.monotonic()+a.hold_seconds
  while time.monotonic()<deadline and not (case/'finish').exists():time.sleep(1)
 report['passed']=True
except Exception as error:
 report['error']=str(error);report['passed']=False
 if job and job.get('state') not in ('Ready','Failed','Cancelled'):
  try:api('world-jobs/cancel',{'id':job['id']})
  except Exception:pass
 raise
finally:
 if job and selected.exists() and json.loads(selected.read_text()).get('id')==job.get('worldId'):
  if old is not None:atomic_write(selected,old)
  else:selected.unlink()
  report['selectionRestored']=True
 if dashboard and dashboard.poll() is None:
  dashboard.send_signal(signal.SIGINT)
  try:dashboard.wait(timeout=20)
  except subprocess.TimeoutExpired:dashboard.terminate();dashboard.wait(timeout=5)
 save()
