#!/usr/bin/env python3
"""Local authenticated facade; world jobs use fixed, reviewed IWE tool entrypoints."""
import argparse,getpass,json,pathlib,http.server,http.cookies,socketserver,threading,urllib.parse
from core import *
from worlds import Worlds
WEB=pathlib.Path(__file__).parent/'web'
class Server(socketserver.ThreadingMixIn,http.server.HTTPServer):
 daemon_threads=True
 def __init__(self,address,handler):self.slots=threading.BoundedSemaphore(16);super().__init__(address,handler)
 def process_request(self,request,address):
  if not self.slots.acquire(False):request.close();return
  try:super().process_request(request,address)
  except Exception:self.slots.release();raise
 def process_request_thread(self,request,address):
  try:request.settimeout(5);super().process_request_thread(request,address)
  finally:self.slots.release()
# Nothing else in the folder is served.
FILES={'/':'index.html'}|{'/'+name:name for name in ('dom.js','app.js','worlds.js','seasons.js','rules.js','moon.js','water.js','weather.js','equipment.js','style.css')}
class Handler(http.server.BaseHTTPRequestHandler):
 server_version='IWE';sys_version=''
 def log_message(self,*args):pass
 def do_GET(self):self.dispatch(False)
 def do_POST(self):self.dispatch(True)
 def reply(self,status,value,kind='application/json',cookie=None):
  raw=value if isinstance(value,bytes) else json.dumps(value,ensure_ascii=True,allow_nan=False).encode()
  self.send_response(status);self.send_header('Content-Type',kind);self.send_header('Content-Length',str(len(raw)))
  for k,v in {'Cache-Control':'no-store','X-Content-Type-Options':'nosniff','X-Frame-Options':'DENY','Referrer-Policy':'no-referrer','Content-Security-Policy':"default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'"}.items():self.send_header(k,v)
  if cookie:self.send_header('Set-Cookie',cookie)
  self.end_headers();self.wfile.write(raw)
 def dispatch(self,write):
  app=self.server.app;cfg=app['cfg'];origin='http://127.0.0.1:'+str(cfg['Port'])
  try:
   if self.headers.get('Host')!=origin[7:]:raise Problem(403,'Ungültiger Host.')
   path=urllib.parse.urlsplit(self.path).path
   if write:
    if self.headers.get('Origin')!=origin:raise Problem(403,'Ungültiger Origin.')
    if self.headers.get('Transfer-Encoding') or self.headers.get('Content-Type','').split(';')[0]!='application/json':raise Problem(400,'JSON erforderlich.')
    try:length=int(self.headers.get('Content-Length','-1'))
    except ValueError:raise Problem(400,'Ungültige Länge.')
    if not 0<=length<=8192:raise Problem(413,'Anfrage zu groß.')
    try:body=json.loads(self.rfile.read(length))
    except (ValueError,UnicodeError):raise Problem(400,'Ungültiges JSON.')
    if type(body) is not dict:raise Problem(400,'JSON-Objekt erforderlich.')
   if not write and path in FILES:return self.reply(200,(WEB/FILES[path]).read_bytes(),{'html':'text/html','js':'text/javascript','css':'text/css'}[FILES[path].rsplit('.',1)[1]]+'; charset=utf-8')
   if write and path=='/api/login':
    try:token,csrf=app['auth'].login(body.get('password'));app['audit'].add('login','accepted')
    except Problem:app['audit'].add('login','rejected');raise
    return self.reply(200,{'csrf':csrf},cookie='iwe_session='+token+'; HttpOnly; SameSite=Strict; Path=/; Max-Age=3600')
   cookies=http.cookies.SimpleCookie()
   try:cookies.load(self.headers.get('Cookie',''))
   except http.cookies.CookieError:raise Problem(401,'Bitte anmelden.')
   token=cookies['iwe_session'].value if 'iwe_session' in cookies else ''
   session=app['auth'].require(token,self.headers.get('X-CSRF-Token'),write)
   bridge=app['bridge']
   if path.startswith('/api/server/'):
    lifecycle=app['worlds'].lifecycle
    if not write and path=='/api/server/terminal':return self.reply(200,lifecycle.terminal())
    if not write and path=='/api/server/settings':return self.reply(200,lifecycle.settings())
    if write and path=='/api/server/slots' and set(body)=={'maxPlayers'}:return self.reply(200,lifecycle.slots(body['maxPlayers']))
    if write and path=='/api/server/restart' and set(body)=={'confirmed'} and body['confirmed'] is True:return self.reply(202,lifecycle.restart())
    if write and path=='/api/server/stop' and set(body)=={'confirmed'} and body['confirmed'] is True:return self.reply(202,lifecycle.stop())
    if write and path=='/api/server/force-stop' and set(body)=={'confirmed','world'} and body['confirmed'] is True and type(body['world']) is str:return self.reply(202,lifecycle.force(body['world']))
    raise Problem(400,'Ungültige Serveraktion.')
   if path=='/api/equipment' or path.startswith('/api/equipment/'):
    equipment=app['worlds'].equipment;step=path[len('/api/equipment'):].strip('/')
    if not write and step=='':return self.reply(200,equipment.overview())
    if not write and step=='job':return self.reply(200,{'job':equipment.job})
    # Exactly the expected fields. Every change of a world asks for its name; a second request is refused while the first one runs.
    known={'acknowledge':('name',),'snapshot':('world',),'verify':('world','snapshot'),'restore':('world','snapshot','name'),'plan':('world','target'),'migrate':('world','target','token','name'),'rollback':('world','name')}
    if not write or step not in known or set(body)!=set(known[step]) or not all(isinstance(v,str) for v in body.values()):raise Problem(400,'Ungültige Wartungsaktion.')
    return self.reply(200 if step in ('acknowledge','plan') else 202,getattr(equipment,step)(*(body[k] for k in known[step])))
   if path.startswith('/api/worlds') or path.startswith('/api/world-preview') or path.startswith('/api/world-jobs'):
    worlds=app.get('worlds')
    if worlds is None:raise Problem(503,'World management is unavailable.')
    if not write and path=='/api/worlds/schema':return self.reply(200,worlds.public_schema())
    if not write and path=='/api/worlds':
     value=worlds.list();safe=dict(value);safe['worlds']=[{k:v for k,v in w.items() if k not in ('root','clientRoot')} for w in value['worlds']];safe['selected']=None if not value['selected'] else {k:v for k,v in value['selected'].items() if k not in ('root','clientRoot')};return self.reply(200,safe)
    if not write and path=='/api/world-jobs':return self.reply(200,{'jobs':[worlds.result(j['id']) for j in sorted(list(worlds.jobs.values()),key=lambda j:j['created'],reverse=True) if j['kind']=='world'][:20]})
    if not write and path.startswith('/api/world-jobs/'):return self.reply(200,worlds.result(path.rsplit('/',1)[1]))
    if write and path=='/api/world-preview':return self.reply(202,worlds.preview(body))
    if write and path=='/api/worlds/create':return self.reply(202,worlds.create(body))
    if write and path=='/api/worlds/import':return self.reply(200,worlds.import_world(body.get('id')))
    if write and path=='/api/worlds/select':return self.reply(200,{k:v for k,v in worlds.select(body.get('id')).items() if k not in ('root','clientRoot')})
    if write and path=='/api/worlds/start':return self.reply(202,worlds.start())
    if write and path=='/api/world-jobs/cancel':return self.reply(200,worlds.cancel(body.get('id','')))
    raise Problem(404,'Unknown world operation.')
   if write:
    if path=='/api/logout':app['auth'].logout(token);return self.reply(200,{},cookie='iwe_session=; HttpOnly; SameSite=Strict; Path=/; Max-Age=0')
    if path=='/api/actions':
     if app['worlds'].lifecycle.lock.locked():raise Problem(409,'Serveraktion läuft; Spieleraktionen sind vorübergehend gesperrt.')
     try:result=bridge.submit(body)
     except Problem:
      app['audit'].add('action','rejected');raise
     return self.reply(202,result)
   else:
    if path=='/api/session':return self.reply(200,{'csrf':session['csrf'],'settings':{k:v for k,v in cfg.items() if k not in ('BridgeDirectory','StateDirectory','WorldStateDirectory','WorldSearchRoots')}})
    if path=='/api/status':
     value=bridge.status()
     # The measured series are most of the answer. Pages without charts ask for the numbers only.
     if urllib.parse.urlsplit(self.path).query=='history=0':value={**value,'metrics':{k:{n:x for n,x in v.items() if n!='history'} for k,v in value['metrics'].items()}}
     return self.reply(200,value)
    if path=='/api/players':return self.reply(200,bridge.players())
    if path=='/api/world':return self.reply(200,bridge.world())
    if path=='/api/logs':return self.reply(200,bridge.log_rows())
    if path=='/api/diagnostics':return self.reply(200,diagnostic_export(bridge))
    if path.startswith('/api/actions/'):return self.reply(200,bridge.result(path.rsplit('/',1)[1]))
   raise Problem(404,'Nicht gefunden.')
  except Problem as error:self.reply(error.status,{'error':error.message})
  except (BrokenPipeError,ConnectionResetError):pass
  except Exception:self.reply(500,{'error':'Interner Fehler. Lokale Konfiguration und Dateiberechtigungen prüfen.'})
def main():
 parser=argparse.ArgumentParser();parser.add_argument('--config',default='config/dashboard.json');parser.add_argument('--set-password',action='store_true');parser.add_argument('--demo',action='store_true');parser.add_argument('--bridge-directory',help='Override BridgeDirectory with the ADMIN_BRIDGE_READY directory');args=parser.parse_args()
 cfg=config_load(args.config)
 if args.bridge_directory:cfg['BridgeDirectory']=args.bridge_directory
 if args.demo:cfg['DemoMode']=True
 state=private_dir(cfg['StateDirectory']);auth=Auth(state)
 if args.set_password:
  first=getpass.getpass('Neues Dashboard-Passwort (mindestens 14 Zeichen): ')
  if first!=getpass.getpass('Wiederholen: '):raise SystemExit('Passwörter stimmen nicht überein.')
  auth.set_password(first);print('Passwort gespeichert; laufendes Dashboard neu starten, um dessen Sitzungen zu invalidieren.');return
 if not cfg['Enabled']:raise SystemExit('Dashboard deaktiviert.')
 if not auth.credentials:raise SystemExit('Zuerst tools/start-dashboard.sh --set-password ausführen.')
 audit=Audit(state);bridge=Bridge(cfg,audit);bridge.refresh();bridge.start()
 try:
  worlds=Worlds(cfg,bridge,audit);server=Server((cfg['BindAddress'],cfg['Port']),Handler);server.app={'cfg':cfg,'auth':auth,'audit':audit,'bridge':bridge,'worlds':worlds}
  print('IWE Dashboard: http://127.0.0.1:'+str(cfg['Port'])+(' — DEMO, keine Serveraktionen' if cfg['DemoMode'] else ''),flush=True)
  try:server.serve_forever(poll_interval=.5)
  except KeyboardInterrupt:pass
  finally:server.server_close();worlds.close()
 finally:bridge.close()
if __name__=='__main__':main()
