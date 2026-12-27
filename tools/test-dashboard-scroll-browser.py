#!/usr/bin/env python3
"""Isolated Firefox/Marionette scroll regression. No production dashboard touched."""
import http.server,json,pathlib,socket,subprocess,tempfile,time,threading,sys
REPO=pathlib.Path(__file__).resolve().parents[1];WEB=REPO/'InfiniteWorld.Admin.Server/web'
FIXTURE='''<!doctype html><html><head><link rel="stylesheet" href="/style.css"></head><body><aside><nav id="nav"></nav><button id="logout"></button></aside><main><h1 id="title"></h1><span id="connection"></span><div id="notice"></div><div id="actionNotice"></div><section id="login"><form id="loginForm"><input id="password"></form></section><section id="content"></section></main><script>
window.fetch=async(url,options)=>({ok:true,json:async()=>{if(url.endsWith('session'))return {csrf:'test',settings:{PlayerUpdateIntervalMs:100}};if(url.endsWith('players'))return {players:[],admins:[]};if(url.endsWith('status'))return {online:true,data:{phase:'world_ready',generatorProfile:'a'.repeat(300),worldId:'test',world:'test',serverName:'test',maxPlayers:8},metrics:{}};if(url.endsWith('world'))return {regions:[],chunks:[]};if(url.endsWith('logs'))return [];if(url.endsWith('server/settings'))return {available:true,world:'test',active:8,pending:16,restartRequired:true,restart:{state:'Idle'}};return {};}});
</script><script src="/scroll.js"></script><script src="/seasons.js"></script><script src="/app.js"></script></body></html>'''
class Handler(http.server.BaseHTTPRequestHandler):
 def log_message(self,*args):pass
 def do_GET(self):
  name=self.path.lstrip('/');raw=FIXTURE.encode() if name=='' else (WEB/name).read_bytes() if name in ('scroll.js','seasons.js','app.js','style.css') else b'';self.send_response(200);self.send_header('Content-Type','text/html' if name=='' else 'text/css' if name.endswith('css') else 'text/javascript');self.end_headers();self.wfile.write(raw)
with tempfile.TemporaryDirectory(prefix='iwe-pp15-firefox-') as temp:
 profile=pathlib.Path(temp);port=28365
 (profile/'user.js').write_text('user_pref("marionette.port", '+str(port)+');\nuser_pref("browser.shell.checkDefaultBrowser", false);\nuser_pref("browser.startup.homepage_override.mstone", "ignore");\n')
 server=http.server.ThreadingHTTPServer(('127.0.0.1',0),Handler);threading.Thread(target=server.serve_forever,daemon=True).start()
 log=(profile/'browser.log').open('w');process=subprocess.Popen(['firefox','--headless','--no-remote','--profile',str(profile),'--marionette','about:blank'],stdout=log,stderr=subprocess.STDOUT)
 stream=None
 try:
  for _ in range(100):
   try:stream=socket.create_connection(('127.0.0.1',port),timeout=1);break
   except OSError:
    if process.poll() is not None:raise RuntimeError('Firefox exited: '+(profile/'browser.log').read_text()[-2000:])
    time.sleep(.2)
  if stream is None:raise RuntimeError('Firefox control startup timed out')
  stream.settimeout(20)
  def read():
   length=b''
   while not length.endswith(b':'):length+=stream.recv(1)
   n=int(length[:-1]);raw=b''
   while len(raw)<n:raw+=stream.recv(n-len(raw))
   return json.loads(raw)
  read();sequence=0
  def send(method,params):
   global sequence
   sequence+=1;raw=json.dumps([0,sequence,method,params]).encode();stream.sendall(str(len(raw)).encode()+b':'+raw)
   while True:
    r=read()
    if r[0]==1 and r[1]==sequence:
     if r[2]:raise RuntimeError(r[2])
     return r[3]
  def js(script):return send('WebDriver:ExecuteScript',{'script':script,'args':[],'newSandbox':False})['value']
  send('WebDriver:NewSession',{'capabilities':{'alwaysMatch':{'acceptInsecureCerts':True}}});send('WebDriver:SetWindowRect',{'width':650,'height':800});send('WebDriver:Navigate',{'url':'http://127.0.0.1:'+str(server.server_port)+'/'});time.sleep(1)
  before=js("const panel=document.querySelector('.panel');panel.scrollLeft=250;return panel.scrollLeft;")
  if before<100:raise AssertionError('Fixture does not overflow')
  time.sleep(2);after=js("return document.querySelector('.panel').scrollLeft;")
  if abs(before-after)>1:raise AssertionError(('Scroll reset during polling',before,after))
  js("document.querySelectorAll('#nav button')[8].click();");time.sleep(.3);js("document.querySelector('.server-management input').value=24;");time.sleep(1.3)
  if js("return document.querySelector('.server-management input').value;")!='24':raise AssertionError('Polling overwrote pending user input')
  js("document.querySelectorAll('#nav button')[0].click();");time.sleep(.2)
  if abs(before-js("return document.querySelector('.panel').scrollLeft;"))>1:raise AssertionError('Tab switch lost scroll')
  # The same helper is used by the 5-second world list replacement.
  result=js("const root=document.createElement('div');root.innerHTML='<div class=panel style=width:100px><div style=width:1000px>x</div></div>';document.body.append(root);root.firstChild.scrollLeft=333;IweScroll.replace(root,()=>root.innerHTML='<div class=panel style=width:100px><div style=width:1000px>updated</div></div>');return root.firstChild.scrollLeft;")
  if result!=333:raise AssertionError(('World list replacement',result))
  print(json.dumps({'browser':'Firefox','pollingScrollBefore':before,'pollingScrollAfter':after,'tabRestored':True,'worldListReplacement':result,'serverInputPreserved':True,'productionDashboardTouched':False}))
  send('Marionette:Quit',{'flags':['eAttemptQuit']})
 finally:
  if stream:stream.close()
  try:process.wait(timeout=10)
  except subprocess.TimeoutExpired:process.terminate();process.wait(timeout=10)
  server.shutdown();log.close()
