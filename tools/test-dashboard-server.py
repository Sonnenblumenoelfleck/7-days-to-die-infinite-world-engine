#!/usr/bin/env python3
"""Dashboard against the real dedicated server, over HTTP as a browser uses it. No client, no player.

  python3 tools/test-dashboard-server.py [--world NAME]      NAME: a kept world of tools/test-native-server.sh

Checks what the dashboard says before, during and after a real server: never online without one, true values while it runs, actions carried out by the
server, offline after a regular end and after a killed process. It uses its own login, port and state folder.
The world has no client half. The dashboard must therefore refuse to start it; start, restart and change of world need a prepared pair and are not tested here.
"""
import argparse,http.cookiejar,json,os,pathlib,secrets,signal,subprocess,sys,time,urllib.error,urllib.request
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from native_server import Failure,Server,Work,free_ports
class Site:
 def __init__(self,work,folder,password):
  self.port=free_ports(1);self.base='http://127.0.0.1:%d'%self.port;self.csrf=None;self.jar=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()));self.out=(folder/'dashboard.log').open('a')
  config=folder/'dashboard.json';config.write_text(json.dumps({'Dashboard':{'Port':self.port,'StateDirectory':str(folder/'state'),'WorldStateDirectory':str(folder/'worlds')}}))
  self.process=subprocess.Popen(['bash','tools/start-dashboard.sh','--config',str(config)],cwd=work.source,env=work.env(),stdout=self.out,stderr=subprocess.STDOUT,start_new_session=True)
  end=time.monotonic()+20
  while True:
   try:self.csrf=self.ask('login',{'password':password})['csrf'];break
   except OSError as e:
    if isinstance(e,urllib.error.HTTPError) or self.process.poll() is not None or time.monotonic()>end:raise Failure('dashboard does not answer: '+str(e))
    time.sleep(.2)
 def ask(self,path,body=None):
  head={'Origin':self.base,'Content-Type':'application/json'};head.update({'X-CSRF-Token':self.csrf} if self.csrf else {})
  with self.jar.open(urllib.request.Request(self.base+'/api/'+path,data=None if body is None else json.dumps(body).encode(),headers=head),timeout=30) as r:return json.load(r)
 def refused(self,path,body,code):
  try:self.ask(path,body)
  except urllib.error.HTTPError as e:
   if e.code==code:return json.load(e)
   raise Failure('%s: %d instead of %d'%(path,e.code,code))
  raise Failure(path+' was accepted')
 def until(self,what,condition,limit):
  end=time.monotonic()+limit;began=time.monotonic()
  while True:
   s=self.ask('status?history=0')
   if condition(s):return s,round(time.monotonic()-began,1)
   if time.monotonic()>end:raise Failure('%s not shown within %d s: online=%s reason=%s'%(what,limit,s['online'],s['reason']))
   time.sleep(.25)
 def action(self,body):
  job=self.ask('actions',dict(body,confirmed=True));end=time.monotonic()+20
  while True:
   r=self.ask('actions/'+job['id'])
   if r.get('status')!='pending':return r
   if time.monotonic()>end:raise Failure('no answer to '+body['action'])
   time.sleep(.2)
 def close(self):
  if self.process.poll() is None:
   os.killpg(self.process.pid,signal.SIGINT)
   try:self.process.wait(15)
   except subprocess.TimeoutExpired:os.killpg(self.process.pid,signal.SIGKILL);self.process.wait()
  self.out.close()
def need(ok,what):
 if not ok:raise Failure(what)
 print('  ok  '+what,flush=True)
def offline(s):return not s['online'] and s['health']['state']=='Unknown'
def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);p.add_argument('--work',default=os.environ.get('IWE_NATIVE_WORK','~/7dtd-development/iwe-native'));p.add_argument('--server',default=os.environ.get('SERVER_DIR','~/7dtd-development/server-b10'));p.add_argument('--world');p.add_argument('--seed',type=int,default=414141);a=p.parse_args()
 signal.signal(signal.SIGTERM,lambda *_:sys.exit(143));site=None
 try:
  work=Work(a.work,a.server);work.build();stamp=time.strftime('%Y%m%d-%H%M%S');name=a.world or 'd'+stamp.replace('-','');root=work.worlds/(name+'-server');folder=work.folder/'reports'/('dashboard-'+stamp);folder.mkdir(parents=True)
  if not a.world:print('Creating world '+name+' ...',flush=True);work.create(name,a.seed,1024,'natural-v1',{},'normal;starter=1;quests=1')
  sys.path.insert(0,str(work.source/'InfiniteWorld.Admin.Server'));from core import Auth,private_dir
  password=secrets.token_urlsafe(24);Auth(private_dir(folder/'state')).set_password(password);site=Site(work,folder,password);ident=dict(l.split('=',1) for l in (root/'.iwe-world').read_text().splitlines() if '=' in l)
  print('Without a server');time.sleep(1);need(offline(site.ask('status')),'offline is shown as offline')
  world=next((w for w in site.ask('worlds')['worlds'] if w['worldId']==ident['id']),None);need(world is not None,'the world is listed without a bridge')
  need(not world['compatible'] and any('Client' in r for r in world['compatibilityReasons']),'the missing client half is named');site.refused('worlds/select',{'id':world['id']},409);need(True,'it cannot be chosen for a start')
  need(site.ask('worlds/schema')['build']!='' and site.ask('world-jobs')=={'jobs':[]},'world options work without a bridge');season={'action':'season_configure','target':'IWE_seasons','seasonsEnabled':True,'seasonDays':20,'seasonRevision':0}
  site.refused('actions',dict(season,confirmed=True),409);need(True,'actions are refused')
  job=site.ask('world-preview',{'name':'Preview','seed':str(a.seed),'bootstrapSize':1024,'shape':'natural-v1','x':'0','z':'0','level':0});end=time.monotonic()+90
  while job['state'] in ('Queued','Generating') and time.monotonic()<end:time.sleep(.3);job=site.ask('world-jobs/'+job['id'])
  need(job['state']=='Ready','the preview of a new world works without a bridge')
  print('Real server')
  with Server(work,root,'dashboard-'+stamp,['load'],{'IWE_NATIVE_LOAD_SECONDS':'60'}) as server:
   server.ready();s,took=site.until('running server',lambda s:s['online'] and s['data'].get('phase')=='world_ready',30);d=s['data'];need(True,'online %.1f s after the start is complete'%took)
   need(d['pid']==server.process.pid and d['worldId']==ident['id'] and d['gameVersion']=='3.4.0 b10','process, world and game version are those of the server');need(d['playerCount']==0 and site.ask('players')['players']==[],'no player is claimed')
   need(d['ramBytes']>5e8 and d.get('health',{}).get('state') not in (None,'Unknown'),'memory and health are measured: %d MB, %s'%(d['ramBytes']>>20,s['health']['state']));end=time.monotonic()+40
   # An empty server loads nothing, so its map is rightly empty. The load probe lets the game load chunks at far places; the map must follow.
   while True:
    w=site.ask('world')
    if w['chunks'] and w['regions'] or time.monotonic()>end:break
    time.sleep(.5)
   need(w['online'] and len(w['regions'])>0 and len(w['chunks'])>0,'%d regions, %d chunks on the map'%(len(w['regions']),len(w['chunks'])))
   need(any('WORLD' in r['message'] for r in site.ask('logs')),'log lines of the server arrive')
   rev=d['seasons']['revision'];r=site.action(dict(season,seasonRevision=rev));need(r.get('success') is True,'the server changes the seasons');s,took=site.until('new season cycle',lambda s:s['data']['seasons']['revision']>rev and s['data']['seasons']['enabled'] and s['data']['seasons'].get('days',s['data']['seasons'].get('cycleDays'))==20,10);need(True,'the new state is shown after %.1f s'%took)
   site.refused('actions',dict(season,seasonRevision=rev,confirmed=True),409);need(True,'an outdated change is refused')
   r=site.action({'action':'set_permission','target':'Steam_76561198000000000','permissionLevel':1000});need(r.get('status') in ('rejected','success','completed') or 'success' in r,'permission request is answered by the server: '+str(r.get('status')))
   server.probe(120);server.shutdown();s,took=site.until('regular end',offline,15);need('regulär' in (s['reason'] or ''),'regular end is shown as such after %.1f s: %s'%(took,s['reason']))
  print('Killed server')
  with Server(work,root,'dashboard-'+stamp+'-b') as server:
   server.ready();s,_=site.until('second start',lambda s:s['online'] and s['data']['pid']==server.process.pid,30);need(s['data']['seasons']['enabled'],'second start is recognised, seasons are kept')
   server.process.kill();server.process.wait();s,took=site.until('killed server',offline,15);need('regulär' not in (s['reason'] or ''),'a killed server is offline after %.1f s and not reported as regular'%took)
  site.close();need(site.process.returncode is not None,'dashboard ended')
  if not a.world:
   import shutil;shutil.copytree(root/'logs',folder/'logs');shutil.rmtree(root)
  print('PASS dashboard with a real server, without client. Logs: '+str(folder));return 0
 except (Failure,OSError,KeyError,subprocess.CalledProcessError) as e:print('FAIL dashboard with a real server: %s: %s'%(type(e).__name__,e));return 1
 finally:
  if site:site.close()
if __name__=='__main__':sys.exit(main())
