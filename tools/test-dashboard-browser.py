#!/usr/bin/env python3
"""Drives the real dashboard server and its pages in a headless Firefox. Worlds, players and measurements are fixtures in a temporary folder; no server of
the game, no running dashboard and no real world is touched. It proves the page in a browser, not the game.

Usage: test-dashboard-browser.py [--part use|world|assistant|layout] [--screenshots FOLDER]
Without --part the four parts run at the same time, each with its own server and browser."""
import argparse,base64,json,os,pathlib,shutil,socket,subprocess,sys,tempfile,threading,time
REPO=pathlib.Path(__file__).resolve().parents[1];ADMIN=REPO/'InfiniteWorld.Admin.Server';sys.path[:0]=[str(ADMIN),str(ADMIN/'tests')]
import core,equipment,server as dashboard
from core import Audit,Auth,Bridge,private_dir
from equipment_fixture import Reader,fill
from worlds import Worlds
VIEWS=[(1920,1080),(2560,1440),(3840,2160),(3440,1440),(5120,1440),(1080,1920),(1440,2560),(2160,3840),(768,1024),(390,844)]
PAGES=['uebersicht','server','spieler','welten','weltgenerierung','ausruestung','backups','gameplay','jahreszeiten','bewaesserung','extremwetter','blutmond','streaming','diagnose','logs'];PASSWORD='browser-test-only-0001'
class Firefox:
 def __init__(self,folder):
  probe=socket.socket();probe.bind(('127.0.0.1',0));port=probe.getsockname()[1];probe.close();profile=folder/'profile';profile.mkdir()
  (profile/'user.js').write_text(''.join('user_pref('+json.dumps(k)+', '+json.dumps(v)+');\n' for k,v in {'marionette.port':port,'browser.shell.checkDefaultBrowser':False,'browser.startup.homepage_override.mstone':'ignore','datareporting.policy.dataSubmissionEnabled':False,'app.update.enabled':False,'browser.aboutwelcome.enabled':False}.items()))
  self.log=(folder/'browser.log').open('w');self.process=subprocess.Popen(['firefox','--headless','--no-remote','--profile',str(profile),'--marionette','--remote-allow-system-access','about:blank'],stdout=self.log,stderr=subprocess.STDOUT,env=os.environ|{'MOZ_HEADLESS_WIDTH':'5400','MOZ_HEADLESS_HEIGHT':'4100'});self.stream=None;self.sequence=0
  for _ in range(300):
   try:self.stream=socket.create_connection(('127.0.0.1',port),timeout=1);break
   except OSError:
    if self.process.poll() is not None:raise RuntimeError('Firefox exited: '+(folder/'browser.log').read_text()[-1500:])
    time.sleep(.2)
  if self.stream is None:raise RuntimeError('Firefox did not open its control port')
  self.stream.settimeout(60);self.read();self.send('WebDriver:NewSession',{});self.send('WebDriver:SetWindowRect',{'width':5300,'height':4050})
 def read(self):
  size=b''
  while not size.endswith(b':'):
   part=self.stream.recv(1)
   if not part:raise RuntimeError('Firefox closed the connection')
   size+=part
  raw=b''
  while len(raw)<int(size[:-1]):raw+=self.stream.recv(int(size[:-1])-len(raw))
  return json.loads(raw)
 def send(self,method,params):
  self.sequence+=1;raw=json.dumps([0,self.sequence,method,params]).encode();self.stream.sendall(str(len(raw)).encode()+b':'+raw)
  while True:
   r=self.read()
   if r[0]==1 and r[1]==self.sequence:
    if r[2]:raise RuntimeError(json.dumps(r[2])[:900])
    return r[3]
 def js(self,script,*args):return self.send('WebDriver:ExecuteScript',{'script':script,'args':list(args),'newSandbox':False,'sandbox':None})['value']
 def chrome(self,script,*args):
  self.send('Marionette:SetContext',{'value':'chrome'})
  try:return self.js(script,*args)
  finally:self.send('Marionette:SetContext',{'value':'content'})
 def view(self,w,h,zoom=1):
  # The size of the page area itself, so that a phone width is possible, which a Firefox window does not reach.
  self.chrome("const b=gBrowser.selectedBrowser;for(const [k,v] of [['width',arguments[0]],['min-width',arguments[0]],['max-width',arguments[0]],['height',arguments[1]],['min-height',arguments[1]],['max-height',arguments[1]]])b.style.setProperty(k,v+'px','important');b.style.flex='none';b.fullZoom=arguments[2];",w,h,zoom)
  want=[round(w/zoom),round(h/zoom)];self.until("return Math.abs(innerWidth-arguments[0])<=2&&Math.abs(innerHeight-arguments[1])<=2",'view '+str(want),*want);time.sleep(.25)
 def until(self,script,what,*args,limit=15):
  end=time.time()+limit
  while time.time()<end:
   value=self.js(script,*args)
   if value:return value
   time.sleep(.05)
  raise AssertionError('Not reached: '+what+' · page shows: '+str(self.js("return [document.querySelector('#notice')?.textContent,document.querySelector('.page:not([hidden])')?.innerText.slice(0,300)]")))
 def click(self,x,y):
  # A real pointer: it finds only what is visible and not covered.
  self.send('WebDriver:PerformActions',{'actions':[{'type':'pointer','id':'m','parameters':{'pointerType':'mouse'},'actions':[{'type':'pointerMove','duration':0,'x':round(x),'y':round(y)},{'type':'pointerDown','button':0},{'type':'pointerUp','button':0}]}]})
 def press(self,element):
  box=self.js("const e="+element+";if(!e)return null;e.scrollIntoView({block:'center',inline:'center'});const r=e.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2,hit=document.elementFromPoint(x,y);return {x,y,hit:Boolean(hit)&&(hit===e||e.contains(hit)),disabled:Boolean(e.disabled),over:hit?.outerHTML.slice(0,120)};")
  assert box,'Missing: '+element
  assert box['hit'] and not box['disabled'],('Not clickable',element,box);self.click(box['x'],box['y'])
 def type(self,text):self.send('WebDriver:PerformActions',{'actions':[{'type':'key','id':'k','actions':[a for c in text for a in ({'type':'keyDown','value':c},{'type':'keyUp','value':c})]}]})
 def shot(self,path):path.write_bytes(base64.b64decode(self.send('WebDriver:TakeScreenshot',{'full':False,'hash':False})['value']))
 def close(self):
  try:self.send('Marionette:Quit',{'flags':['eForceQuit']})
  except (OSError,RuntimeError):pass
  try:self.process.wait(15)
  except subprocess.TimeoutExpired:self.process.terminate();self.process.wait(15)
  self.stream.close();self.log.close()
CLIMATE={}
class Site:
 """The real server with fixture data that change all the time."""
 def __init__(self,folder):
  probe=socket.socket();probe.bind(('127.0.0.1',0));self.port=probe.getsockname()[1];probe.close();cfg=json.loads((REPO/'config/dashboard.json').read_text())['Dashboard']|{'Port':self.port,'DemoMode':True,'AutoDiscover':False,'BridgeDirectory':'','StateDirectory':str(folder/'state'),'WorldStateDirectory':str(folder/'worlds'),'PlayerUpdateIntervalMs':200,'WorldUpdateIntervalMs':400}
  state=private_dir(folder/'state');auth=Auth(state);auth.set_password(PASSWORD);audit=Audit(state);self.bridge=Bridge(cfg,audit);self.bridge.refresh();self.bridge.start();self.worlds=Worlds(cfg,self.bridge,audit);self.requests={};self.rows=[];self.counter=0;self.rows_reversed=False;self.real=False
  for i in range(3):
   root=folder/('w'+str(i)+'-server');client=folder/('w'+str(i)+'-client');root.mkdir();client.mkdir();fill(root);self.rows.append({'id':str(i)*32,'worldId':'world-'+str(i),'name':'Testwelt '+str(i),'seed':'41414'+str(i),'root':str(root),'clientRoot':str(client),'gameVersion':'fixture','serverBuild':'b'*64,'clientBuild':'b'*64,'profile':'c'*64,'created':'2026-01-01T00:00:00Z','generatorVersion':'7','compatible':True,'latestCompatible':True,'registered':True,'active':False,'location':str(root)})
  self.worlds.list=lambda:{'worlds':list(reversed(self.rows)) if self.rows_reversed else self.rows,'selected':{'id':'0'*32,'name':'Testwelt 0'},'previewCacheTiles':0,'previewCacheHits':0,'previewCacheMisses':0}
  slots={'available':True,'running':False,'pending':8,'active':None,'selectedWorld':'Testwelt 0','pendingWorld':'Testwelt 0','restart':{'state':'Idle'}};self.worlds.lifecycle.settings=lambda:dict(slots);self.worlds.lifecycle.slots=lambda n:slots.update(pending=n) or {}
  original=self.bridge.status;players=self.bridge.players;terminal=self.worlds.lifecycle.terminal
  def status():
   self.counter+=1;v=original();v['simulation']=v.get('simulation') and not self.real;v['data']=dict(v['data'],**CLIMATE,generatorProfile='a'*400,uptimeSeconds=self.counter,worldId='w'*80);v['metrics']=dict(v['metrics'],captureMs={'current':self.counter,'average':1,'p95':1,'maximum':9,'samples':60,'history':[[i*1000,(i*7+self.counter)%9] for i in range(60)]});v['health']={'state':'Healthy','reason':'none','writesAllowed':True,'heartbeatAgeMs':12,**{k:0 for k in ('recoverable','isolated','critical','persistenceErrors','cacheErrors','retryPending','quarantined','givenUp','jobsFinished','jobsFailed','jobAverageMs','jobMaximumMs')},'gauges':[{'name':'spawnsEnemies','value':self.counter}]};return v
  def many():v=players();v['players']=[dict(v['players'][i%3],entityId=1000+i,name='Spieler '+str(i),ping=self.counter) for i in range(40)];v['admins']=[{'name':'A'+str(i),'platformId':'Steam_'+str(i),'directLevel':0} for i in range(700)];return v
  self.bridge.status=status;self.bridge.players=many;self.worlds.lifecycle.terminal=lambda:{'instance':original()['data'].get('instance'),'world':'Testwelt','build':'b','rows':[{'utcMs':1767225600000+i*1000,'level':'ERROR' if i%9==0 else 'INFO','component':'Test','message':'Zeile '+str(i)+' '+'x'*(i%200)} for i in range(self.counter,self.counter+300)]}
  site=self
  class Handler(dashboard.Handler):
   def dispatch(self,write):key=self.path.split('?')[0];site.requests[key]=site.requests.get(key,0)+1;super().dispatch(write)
  self.http=dashboard.Server(('127.0.0.1',self.port),Handler);self.http.app={'cfg':cfg,'auth':auth,'audit':audit,'bridge':self.bridge,'worlds':self.worlds};threading.Thread(target=self.http.serve_forever,daemon=True).start()
 def close(self):self.http.shutdown();self.http.server_close();self.worlds.close();self.bridge.close()
RULE={'enabled':False,'every':14,'shortest':12,'longest':48,'pause':72,'intensity':100,'seasons':13,'biomes':29,'temperature':-12,'rain':-1,'fog':-1,'wind':-1,'storm':False}
def climate():
 """The records of the world pages, checked by the same functions as those of a real server."""
 weather={'active':True,'now':1000000,'revision':4,'problem':None,'events':[{'id':n,'name':n,'effect':'Wirkung als ganzer Satz mit einigen Wörtern, damit die Breite stimmt','stormPossible':n=='Blizzard','wide':True,'next':1100000,'waiting':None}|RULE|{'enabled':i%2==0} for i,n in enumerate(core.WEATHER_EVENTS)],'running':[{'id':'DenseFog','name':'Dichter Nebel','biomes':25,'begin':990000,'end':1004000,'strength':1,'admin':True,'cut':False}],'past':[{'id':'Heatwave','name':'Hitzewelle','biomes':3,'begin':500000+i,'end':540000+i,'strength':0,'admin':False,'cut':i%2==0} for i in range(30)]}
 water={'enabled':True,'active':True,'drought':True,'use':100,'rain':3,'revision':2,'problem':None,'networkCount':4,'sprinklers':9,'soils':300,'litres':812.5,'capacity':2200,'biomes':[{'name':n,'raining':n=='Wüste','days':3.25,'factor':.75,'amount':7.5,'hours':2} for n in ('Kiefernwald','Wüste','Schnee','Ödland','Verbrannter Wald')],'circuits':[{'x':i,'y':60,'z':-i,'working':i%2==0,'text':'Wassernetz, 20 Teile, 1 von 2 Pumpen an'} for i in range(12)],'species':[{'name':'Pflanze '+str(i),'biomes':'Kiefernwald, Verbrannter Wald','range':'10 bis 30 °C','best':'18 bis 24 °C','frost':-2,'water':1.2} for i in range(18)]}
 moon={'mode':'Random','interval':7,'minimum':4,'maximum':10,'break':3,'revision':1,'managed':True,'waiting':False,'active':False,'day':12,'hour':9,'next':17,'held':10,'warning':8,'dusk':22,'dawn':4,'enemies':8,'explanation':'Beispiel','forecast':[17,23,30],'problem':None}
 assert core.weather_valid(weather) and core.water_valid(water) and core.moon_valid(moon);return {'weather':weather,'water':water,'moon':moon}
LAYOUT='''
const out=[],w=innerWidth,root=document.documentElement;if(root.scrollWidth>w+1)out.push('page scrolls sideways '+root.scrollWidth+'>'+w);
const inside=e=>e.closest('.table,.log,canvas');for(const e of document.querySelectorAll('header *,aside *,.page:not([hidden]) *,#notice')){const r=e.getBoundingClientRect();if(!r.width||!r.height||inside(e.parentElement)||e.closest('option,select'))continue;if(r.right>w+1.5||r.left<-1.5&&!e.closest('.skip'))out.push('outside '+e.tagName+'.'+e.className+' '+Math.round(r.left)+'-'+Math.round(r.right));if(e.scrollWidth>e.clientWidth+2&&getComputedStyle(e).overflowX==='visible'&&e.clientWidth&&['BUTTON','LABEL','H1','H2','P'].includes(e.tagName))out.push('text sticks out '+e.tagName+' '+e.textContent.slice(0,40));}
const panels=[...document.querySelectorAll('.page:not([hidden]) .panel')].filter(p=>p.getBoundingClientRect().height);for(let i=0;i<panels.length;i++)for(let j=i+1;j<panels.length;j++){const a=panels[i].getBoundingClientRect(),b=panels[j].getBoundingClientRect();if(!panels[i].contains(panels[j])&&!panels[j].contains(panels[i])&&Math.min(a.right,b.right)-Math.max(a.left,b.left)>2&&Math.min(a.bottom,b.bottom)-Math.max(a.top,b.top)>2)out.push('panels overlap '+panels[i].textContent.slice(0,20)+' / '+panels[j].textContent.slice(0,20));}
for(const p of document.querySelectorAll('.page:not([hidden]) p')){const r=p.getBoundingClientRect(),f=parseFloat(getComputedStyle(p).fontSize);if(r.width>f*62)out.push('line too long '+Math.round(r.width/f)+'em');}
const f=parseFloat(getComputedStyle(root).fontSize);return {problems:[...new Set(out)].slice(0,8),font:f,columns:new Set(panels.map(p=>Math.round(p.getBoundingClientRect().x))).size,panels:panels.length};'''
WATCH="window.failures=[];addEventListener('error',e=>failures.push(e.message));addEventListener('unhandledrejection',e=>failures.push(String(e.reason)));"
OPEN="open(arguments[0]);return true;"
def main():
 args=argparse.ArgumentParser();args.add_argument('--screenshots');args.add_argument('--part',choices=('use','world','assistant','layout'));args=args.parse_args();shots=args.screenshots;shots=pathlib.Path(shots) if shots else None
 if shots:shots.mkdir(parents=True,exist_ok=True)
 if not shutil.which('mono'):raise SystemExit('Mono is needed for the world generation page.')
 if not shutil.which('firefox'):raise SystemExit('SKIPPED: Firefox is not installed; no browser test was run.')
 if not args.part:
  jobs=[subprocess.Popen([sys.executable,__file__,'--part',part]+(['--screenshots',str(shots)] if shots else []),stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True) for part in ('use','world','assistant','layout')];texts=[j.communicate()[0] for j in jobs];print(''.join(texts),end='');sys.exit(max(abs(j.returncode) for j in jobs))
 # A snap Firefox can read only below the home folder.
 with tempfile.TemporaryDirectory(prefix='iwe-browser-',dir=REPO/'artifacts') as temp:
  CLIMATE.update(climate());folder=pathlib.Path(temp);site=Site(folder);browser=None;passed=[]
  def done(name,**facts):passed.append(name);print('PASS '+name+(' '+json.dumps(facts) if facts else ''),flush=True)
  try:
   browser=Firefox(folder);b=browser;b.view(1920,1080);b.send('WebDriver:Navigate',{'url':'http://127.0.0.1:'+str(site.port)+'/'});b.js(WATCH)
   b.until("return document.activeElement&&document.querySelector('#password')",'login');b.js("document.querySelector('#password').focus()");b.type('falsches-passwort-1');b.press("document.querySelector('#loginForm button')");b.until("return document.querySelector('#notice').textContent",'message for a wrong password');b.js("document.querySelector('#password').value='';document.querySelector('#password').focus()");b.type(PASSWORD);b.press("document.querySelector('#loginForm button')");b.until("return document.querySelectorAll('.page:not([hidden]) .panel').length>2",'overview');done('login')
   if args.part=='use':scroll(b,site,done);forms(b,site,done);requests(b,site,done)
   elif args.part=='world':site.real=True;world_rules(b,done)
   elif args.part=='assistant':assistant(b,site,done,shots)
   else:layout(b,done,shots)
   failures=b.js("return failures");assert not failures,failures;done('no script errors')
  finally:
   if browser:browser.close()
   site.close()
   for path in folder.rglob('*'):
    if path.is_file() and not path.is_symlink():path.chmod(0o600)
 print('PASS dashboard browser test ('+args.part+'): '+str(len(passed))+' parts, Firefox, fixture data; the game was not involved')
TABLE="document.querySelector('.page:not([hidden]) [data-key=players].table')"
def scroll(b,site,done):
 b.view(1080,1920);b.js(OPEN,'spieler');b.until("return "+TABLE+"?.querySelectorAll('tbody tr').length===40",'players')
 b.js("window.box="+TABLE+";window.cell=box.querySelector('tbody tr:nth-child(5) td');window.events=[];window.writes=0;box.scrollLeft=260;scrollTo(0,300);box.addEventListener('scroll',()=>events.push(box.scrollLeft));for(const k of ['scrollLeft','scrollTop']){const d=Object.getOwnPropertyDescriptor(Element.prototype,k);Object.defineProperty(Element.prototype,k,{get:d.get,set(v){writes++;d.set.call(this,v);},configurable:true});}")
 time.sleep(.3);b.js("events.length=0;writes=0;window.text=box.textContent;const r=document.createRange();r.selectNodeContents(cell);getSelection().removeAllRanges();getSelection().addRange(r);");state="return {x:box.scrollLeft,y:scrollY,same:box==="+TABLE+"&&cell.isConnected,events:events.length,writes,changed:box.textContent!==text,selected:getSelection().toString().length}"
 first=b.js(state);assert first['x']==260,first
 end=time.time()+3
 while time.time()<end:now=b.js(state);assert (now['x'],now['y'],now['same'],now['events'],now['writes'])==(260,first['y'],True,0,0),now;time.sleep(.1)
 assert now['changed'] and now['selected'],now
 # A gesture in several steps, while updates arrive.
 for x in range(280,481,20):b.js("box.scrollBy(20,0)");time.sleep(.06);assert b.js("return box.scrollLeft")==x,(x,b.js(state))
 b.view(1000,1400);assert b.js("return box.scrollLeft")==480;b.view(1080,1920,1.25);b.view(1080,1920);assert b.js("return box.scrollLeft>=400")
 at=b.js("return [box.scrollLeft,scrollY]");b.js(OPEN,'logs');b.until("return document.querySelectorAll('#log .line').length>200",'logs');b.js("document.querySelector('#log').scrollTop=500");b.js(OPEN,'spieler');time.sleep(.6);assert b.js("return [box.scrollLeft,scrollY]")==at,(at,b.js("return [box.scrollLeft,scrollY]"))
 # Old lines leave the log at the top. What counts for a reader is the line, not the number of pixels above it.
 b.js(OPEN,'logs');assert b.js("return document.querySelector('#log').scrollTop")>0;b.js("document.querySelector('#log').scrollTop=2500");time.sleep(.2);line="const l=document.querySelector('#log'),t=l.getBoundingClientRect().top;return [...l.children].find(e=>e.getBoundingClientRect().bottom>t+2).textContent";reading=b.js(line);begun=site.counter
 for _ in range(15):time.sleep(.2);assert b.js(line)==reading,(reading,b.js(line))
 assert site.counter>begun
 # Sideways in the world list while its rows change their order.
 b.view(768,1024);b.js(OPEN,'welten');b.until("return document.querySelector('[data-key=worlds].table')",'worlds');b.js("window.list=document.querySelector('[data-key=worlds].table');window.row=list.querySelector('tbody tr');list.scrollLeft=200;");site.rows_reversed=True;b.until("return list.querySelector('tbody tr')!==row",'new order');assert b.js("return row.isConnected&&list.scrollLeft===200&&list.isConnected");site.rows_reversed=False
 done('scroll positions, selection and elements survive updates, resize, zoom and page changes',updates=site.counter)
def forms(b,site,done):
 b.view(1920,1080);b.js(OPEN,'server');b.until("return document.querySelector('#slots').value&&!document.querySelector('#slots').disabled",'server page');b.js("const i=document.querySelector('#slots');i.focus();i.select();");b.type('24');time.sleep(2.3);assert b.js("return document.querySelector('#slots').value==='24'&&document.activeElement.id==='slots'");b.press("[...document.querySelectorAll('.server-management button')].find(b=>b.textContent==='Playerslots speichern')");b.until("return document.querySelector('.server-management').textContent.includes('Gespeichert: 24 Plätze')",'confirmed slots');time.sleep(1.3);assert b.js("return document.querySelector('.server-management').textContent.includes('Gespeichert: 24 Plätze')")
 b.js(OPEN,'logs');b.press("document.querySelector('#search')");b.type('Zeile 3');time.sleep(1);assert b.js("return document.activeElement.id==='search'&&document.querySelector('#search').value==='Zeile 3'&&[...document.querySelectorAll('#log .line')].every(l=>l.textContent.includes('Zeile 3'))")
 # A focused field does not stop a page change.
 b.press("document.querySelector('#nav [data-page=weltgenerierung]')");b.until("return document.querySelector('.world-form input')",'generator');b.press("document.querySelector('.world-form input')");b.type('X');b.press("document.querySelector('.world-form details summary')");name=b.js("return document.querySelector('.world-form input').value");assert 'X' in name
 b.js(OPEN,'uebersicht');b.js(OPEN,'weltgenerierung');assert b.js("return document.querySelector('.world-form input').value===arguments[0]&&document.querySelector('.world-form details').open",name);assert b.js("return document.querySelector('#equipmentMode').value==='modern'&&!document.querySelector('#equipmentMode option[value=classic]').disabled&&/experimentell/.test(document.querySelector('#equipmentMode option[value=classic]').textContent)")
 b.js("history.back()");b.until("return location.hash==='#uebersicht'&&!document.querySelector('[data-page=uebersicht].page').hidden",'browser back')
 # Rights: the dialog stays while the table below is updated; cancel sends nothing; a double click opens one dialog.
 site.bridge.cfg['DemoMode']=True;b.js(OPEN,'spieler');b.until("return "+TABLE,'players');b.js("permission({name:'Test',platformId:'Steam_1',entityId:1})");b.until("return document.querySelector('#confirmation').open",'dialog');b.js("document.querySelector('#confirmInput').select()");b.type('2000');b.press("document.querySelector('#confirmOk')");assert b.js("return document.querySelector('#confirmation').open&&document.querySelector('#confirmProblem').textContent.length>5");time.sleep(1);assert b.js("return document.querySelector('#confirmInput').value")=='2000'
 before=site.requests.get('/api/actions',0);b.press("document.querySelector('#confirmCancel')");b.until("return !document.querySelector('#confirmation').open",'closed dialog');assert site.requests.get('/api/actions',0)==before
 b.js("document.querySelector('[data-key=admins].table').scrollIntoView()");count="return document.querySelectorAll('[data-key=admins].table tbody tr').length";assert b.js(count)==100;b.press("document.querySelector('[data-key=admins].table>button')");b.until(count+"===200",'more rows');time.sleep(.6);assert b.js(count)==200
 done('forms, focus, dialogs, long lists and browser history')
def requests(b,site,done):
 counts={}
 for page in ('uebersicht','spieler','logs'):
  b.js(OPEN,page);time.sleep(.5);site.requests.clear();time.sleep(2);counts[page]={k:v for k,v in sorted(site.requests.items())}
 assert set(counts['uebersicht'])=={'/api/status'} and counts['uebersicht']['/api/status']<=3,counts;assert '/api/world' not in counts['spieler'] and '/api/players' not in counts['logs'],counts
 sizes=b.js("return Promise.all(['status','status?history=0'].map(p=>fetch('/api/'+p).then(r=>r.text()).then(t=>t.length)))");b.js(OPEN,'uebersicht')
 b.js("window.timer=performance.now();for(let i=0;i<200;i++)render();window.timer=(performance.now()-timer)/200");done('requests only for the open page',inTwoSeconds=counts,statusBytes=sizes,renderMs=round(b.js("return timer"),2),elements=b.js("return document.querySelectorAll('*').length"))
def world_rules(b,done):
 """The pages for weather, irrigation and blood moon: what they refuse and exactly what they would send. The answer of a server is replaced here."""
 b.js("window.sent=[];const old=window.fetch;window.fetch=(url,o)=>{if(String(url).includes('/api/actions')){if(o&&o.method==='POST')sent.push(JSON.parse(o.body));const body=JSON.stringify(o&&o.method==='POST'?{id:'1'}:{status:'applied',success:true,message:'Bestätigt'});return Promise.resolve(new Response(body,{status:200,headers:{'Content-Type':'application/json'}}));}return old(url,o);};")
 button=lambda text:"[...document.querySelectorAll('.page:not([hidden]) button')].find(x=>x.textContent==="+json.dumps(text)+")";field=lambda text:"[...document.querySelectorAll('.page:not([hidden]) label')].find(x=>x.textContent.trim().startsWith("+json.dumps(text)+"))?.querySelector('input,select')"
 fill_in=lambda text,value:b.js("const i="+field(text)+";i.value=arguments[0];i.dispatchEvent(new Event('input',{bubbles:true}));i.dispatchEvent(new Event('change',{bubbles:true}));",str(value));sent=lambda:b.js("return sent.splice(0)")
 b.view(1920,1080);b.js(OPEN,'extremwetter');b.until("return document.querySelectorAll('[data-key=events].table tbody tr').length===9",'events');text=b.js("return document.querySelector('.page:not([hidden])').innerText");assert 'Dichter Nebel' in text and 'in 4 Stunden' in text and 'Tag 42, 20:00 Uhr (in 4 Stunden)' in text,text[:900]
 b.press("document.querySelector('[data-key=events].table tbody tr button')");b.until("return !"+button('Ereignis speichern')+".disabled",'form');fill_in('Dauer von',60);b.until("return "+button('Ereignis speichern')+".disabled",'refused length');time.sleep(1.2);assert b.js("return "+field('Dauer von')+".value")=='60','an update overwrote the input'
 fill_in('bis',96);fill_in('Nebel',20);fill_in('Temperatur',-15);b.press(button('Ereignis speichern'));b.until("return sent.length",'sent');got=sent();want={'weather'+k[0].upper()+k[1:]:v for k,v in (RULE|{'enabled':True,'shortest':60,'longest':96,'fog':20,'temperature':-15}).items()}|{'action':'weather_configure','target':'IWE_weather','weatherEvent':'ColdSnap','weatherRevision':4,'confirmed':True};assert got==[want],got
 b.until("return document.querySelector('.page:not([hidden])').innerText.includes('Bestätigt')&&!"+button('Jetzt starten')+".disabled",'answer');b.press(button('Jetzt starten'));b.until("return sent.length",'start');got=sent();assert got==[{'confirmed':True,'action':'weather_start','target':'IWE_weather','weatherEvent':'ColdSnap','weatherHours':0}],got
 b.press("[...document.querySelectorAll('[data-key=events].table tbody tr')].find(r=>r.textContent.includes('DenseFog')).querySelector('button')");b.until("return !"+button('Beenden')+".disabled&&"+button('Jetzt starten')+".disabled",'end');b.press(button('Beenden'));b.until("return sent.length",'end sent');got=sent();assert got[0]['action']=='weather_end' and got[0]['weatherEvent']=='DenseFog',got
 b.js(OPEN,'bewaesserung');b.until("return !"+button('Regeln speichern')+"?.disabled",'irrigation');fill_in('Regen zählt ab','2,5');b.press(button('Regeln speichern'));b.until("return sent.length",'irrigation sent');got=sent()[0];assert (got['action'],got['waterRain'],got['waterUse'],got['waterEnabled'],got['waterRevision'])==('water_configure',2.5,100,True,2),got
 b.js(OPEN,'blutmond');b.until("return !"+button('Plan speichern')+"?.disabled",'moon');fill_in('Mindestpause',10);b.until("return "+button('Plan speichern')+".disabled",'impossible plan');fill_in('Mindestpause',5);b.press(button('Plan speichern'));b.until("return sent.length",'moon sent');got=sent()[0];assert (got['moonMode'],got['moonMinimum'],got['moonMaximum'],got['moonBreak'])==('Random',4,10,5),got
 done('weather, irrigation and blood moon: refused values, kept input, exact requests')
def assistant(b,site,done,shots):
 b.view(1920,1080);b.js(OPEN,'ausruestung');b.until("return document.querySelectorAll('[data-key=equipment].table tbody tr').length===3",'equipment');press=lambda text:b.press("[...document.querySelectorAll('.page:not([hidden]) button')].find(b=>b.textContent==="+json.dumps(text)+")")
 press('Ausrüstungssystem migrieren');b.until("return document.querySelector('.steps .now')?.textContent==='Zielsystem'",'assistant');assert b.js("return [...document.querySelectorAll('[data-key=assistant] button')].find(b=>b.textContent==='Weiter').disabled&&document.querySelector('[data-key=assistant] .error').textContent.includes('gesperrt')")
 done('without a reader for the game the migration is blocked and says why')
 # From here with the reader of the tests. This shows the way through the pages, not a migration of real saves.
 equipment.READERS['fixture']=Reader();equipment.MODULES['classic']='fixture';b.until("return ![...document.querySelectorAll('[data-key=assistant] button')].find(b=>b.textContent==='Weiter').disabled",'unlocked direction')
 press('Weiter');assert b.js("return [...document.querySelectorAll('[data-key=assistant] button')].find(b=>b.textContent==='Prüfen').disabled");b.press("document.querySelector('#assistantAgree')");b.until("return ![...document.querySelectorAll('[data-key=assistant] button')].find(b=>b.textContent==='Prüfen').disabled",'agreement');press('Prüfen');b.until("return document.querySelector('[data-key=plan].table')?.textContent.includes('Rüstungen')",'plan')
 if shots:b.shot(shots/'assistent-pruefung.png')
 press('Weiter');press('Sichern und migrieren');b.until("return document.querySelector('#confirmation').open",'name question');b.type('falsch');b.press("document.querySelector('#confirmOk')");assert b.js("return document.querySelector('#confirmation').open");b.js("document.querySelector('#confirmInput').value='';document.querySelector('#confirmInput').focus()");name=b.js("return document.querySelector('#confirmInputLabel').textContent").split(': ')[1]
 fail=threading.Event();site.worlds.equipment.fail=lambda step:(_ for _ in ()).throw(OSError('Testfehler')) if step=='Swapped' else None
 b.type(name);b.press("document.querySelector('#confirmOk')");b.until("return document.querySelector('.steps .now')?.textContent==='Ergebnis'",'result',limit=30);text=b.js("return document.querySelector('[data-key=assistant]').textContent");assert 'Nicht migriert' in text and 'wiederhergestellt' in text,text
 site.worlds.equipment.fail=lambda step:None;press('Assistent schließen');b.until("return document.querySelectorAll('[data-key^=snapshots].table tbody tr').length===1",'snapshot of the failed migration');press('Sicherung erstellen');b.until("return document.querySelectorAll('[data-key^=snapshots].table tbody tr').length===2",'new snapshot',limit=30)
 b.until("return ![...document.querySelectorAll('[data-key^=snapshots].table button')][0].disabled",'end of the job');press('Prüfen');b.until("return document.querySelector('[data-key=job]')?.textContent.includes('Abgeschlossen und geprüft')&&document.querySelector('[data-key=job]').textContent.includes('Prüfung einer Sicherung')",'checked snapshot',limit=30)
 # The hint for a new classic world appears once for it.
 b.send('WebDriver:Refresh',{});b.until("return document.querySelectorAll('.page').length",'page after reload');b.js(WATCH);b.js(OPEN,'weltgenerierung');b.until("return document.querySelector('#equipmentMode option[value=classic]')&&!document.querySelector('#equipmentMode option[value=classic]').disabled",'classic can be chosen');choose="const s=document.querySelector('#equipmentMode');s.value=arguments[0];s.dispatchEvent(new Event('change'));"
 b.js(choose,'classic');b.until("return document.querySelector('#confirmation').open",'hint');assert b.js("return document.querySelector('#confirmTitle').textContent")=='Achtung – Klassisches Ausrüstungssystem'
 if shots:b.shot(shots/'hinweis-legacy.png')
 b.press("document.querySelector('#confirmCancel')");b.until("return document.querySelector('#equipmentMode').value==='modern'",'cancel keeps modern');b.js(choose,'classic');b.until("return document.querySelector('#confirmation').open",'hint again');b.press("document.querySelector('#confirmOk')");b.until("return !document.querySelector('#confirmation').open",'accepted');time.sleep(.5);assert b.js("return document.querySelector('#equipmentMode').value")=='classic';b.js(choose,'modern');b.js(choose,'classic');time.sleep(.5);assert not b.js("return document.querySelector('#confirmation').open");assert b.js("return document.querySelector('#equipmentMode').value")=='classic';b.js(choose,'modern')
 equipment.READERS.clear();equipment.MODULES.pop('classic');done('assistant with injected error, rollback, snapshots and the one-time hint (fixture data)')
def layout(b,done,shots):
 facts={};b.js(OPEN,'weltgenerierung');b.until("return document.querySelector('.world-form details')",'generator form; are Mono and the dashboard tools built?',limit=30)
 def check(w,h,zoom=1):
  b.view(w,h,zoom);problems=[];most=0
  for page in PAGES:
   b.js(OPEN,page);time.sleep(.12);r=b.js(LAYOUT);problems+=[page+': '+p for p in r['problems']];most=max(most,r['columns']);narrow=b.js("return innerWidth<=1200")
   if shots and zoom==1:b.shot(shots/(str(w)+'x'+str(h)+'-'+page+'.png'))
  if narrow:
   b.press("document.querySelector('#menu')");assert b.js("const r=document.querySelector('#nav [data-page=logs]');r.scrollIntoView();const x=r.getBoundingClientRect();return x.top>=0&&x.bottom<=innerHeight"),('menu',w,h);b.press("document.querySelector('#nav [data-page=logs]')");assert b.js("return location.hash==='#logs'&&!document.body.classList.contains('menu-open')")
  b.js("ask({title:'Test',lines:Array(9).fill('Ein längerer Satz, der in jeder Breite vollständig lesbar sein muss.'),input:{label:'Name'},check:{label:'Ja'}});");box=b.js("const r=document.querySelector('#confirmation').getBoundingClientRect();return [r.left,r.top,innerWidth-r.right,innerHeight-r.bottom]");assert min(box)>=0,('dialog outside',w,h,box);b.press("document.querySelector('#confirmCancel')")
  return problems,r['font'],most
 bad=[]
 for w,h in VIEWS:
  problems,font,columns=check(w,h);bad+=[str(w)+'x'+str(h)+' '+p for p in problems];facts[str(w)+'x'+str(h)]={'font':round(font,1),'columns':columns}
 for zoom in (.8,1.25,1.5,2):bad+=['zoom '+str(zoom)+' '+p for p in check(1920,1080,zoom)[0]]
 assert not bad,'\n'.join(bad[:40]);assert facts['3840x2160']['font']>=20 and facts['5120x1440']['columns']>=3 and facts['3440x1440']['columns']>=2,facts
 assert all(facts[k]['columns']==1 for k in ('1080x1920','768x1024','390x844')),facts;done('layout of '+str(len(PAGES))+' pages in '+str(len(VIEWS))+' sizes and 5 zoom levels',**facts)
if __name__=='__main__':main()
