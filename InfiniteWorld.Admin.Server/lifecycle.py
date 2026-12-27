"""Fixed local dedicated-server lifecycle. No caller-supplied paths, PIDs or commands."""
import json,os,pathlib,re,socket,threading,time,uuid,xml.etree.ElementTree as ET
from core import Problem,atomic_write,compatibility_valid

class Lifecycle:
 def __init__(self,worlds):
  self.worlds=worlds;self.lock=threading.Lock();self.job={'state':'Idle'};self.closed=threading.Event();self.journal=worlds.root/'server-lifecycle.json'
  if self.journal.is_file() and self.journal.stat().st_size<8192:
   try:
    old=json.loads(self.journal.read_text())
    if type(old) is not dict:raise ValueError()
    if old.get('state') not in ('Idle','Ready','Failed'):old.update(state='Failed',error='Dashboard während des Neustarts beendet; tatsächlichen Serverstatus prüfen. Kein automatischer zweiter Start.')
    self.job=old
   except (OSError,ValueError):self.job={'state':'Failed','error':'Neustartjournal ist nicht lesbar.'}
 def current(self):
  bridge=self.worlds.bridge;bridge.refresh()
  if not bridge.online() or bridge.cfg.get('DemoMode'):raise Problem(409,'Kein aktiver verifizierter Dedicated Server.')
  root=bridge.root.resolve().parents[2]
  candidates=self.worlds.list()['worlds'];world=next((w for w in candidates if pathlib.Path(w['root']).resolve()==root),None)
  if world is None or not world['compatible']:raise Problem(409,'Aktiver Server besitzt kein kompatibles registriertes Runtime-Paar.')
  snapshot=dict(bridge.data)
  if snapshot.get('worldId')!=world['worldId']:raise Problem(409,'Bridge und Weltidentität stimmen nicht überein.')
  return world,snapshot
 @staticmethod
 def identity(root,pid):
  try:
   proc=pathlib.Path('/proc')/str(pid)
   if proc.stat().st_uid!=os.getuid():raise ValueError()
   fields=(proc/'stat').read_text().rsplit(')',1)[1].split()
   if fields[0]=='Z':return None
   args=(proc/'cmdline').read_bytes().decode().split('\0')
   if not args or '7DaysToDieServer' not in pathlib.Path(args[0]).name:raise ValueError()
   user=next((a.split('=',1)[1] for a in args if a.lower().startswith('-userdatafolder=')),None)
   if user is None or pathlib.Path(user).resolve()!=root/'userdata':raise ValueError()
   return (int(pid),fields[19])
  except FileNotFoundError:return None
  except (OSError,ValueError,IndexError):raise Problem(409,'Serverprozess konnte nicht eindeutig dieser Welt zugeordnet werden.')
 @staticmethod
 def owns_port(pid,port):
  try:
   inodes=set()
   for path in (pathlib.Path('/proc')/str(pid)/'fd').iterdir():
    try:inodes.add(path.readlink().name)
    except OSError:continue
   for line in pathlib.Path('/proc/net/tcp').read_text().splitlines()[1:]:
    row=line.split()
    if row[3]=='0A' and int(row[1].split(':')[1],16)==port and 'socket:['+row[9]+']' in inodes:return True
   return False
  except OSError:return False
 @staticmethod
 def config(root):
  path=root/'runtime/serverconfig.xml'
  if path.is_symlink():raise Problem(409,'Serverkonfiguration ist ein Symlink; Änderung verweigert.')
  tree=ET.parse(path);values={e.get('name'):e.get('value') for e in tree.getroot()};return path,tree,values
 def configuration_target(self):
  try:return self.current()
  except Problem:
   if self.worlds.bridge.online():raise
   if self.worlds.process is not None and self.worlds.process.poll() is None:raise Problem(409,'Serverstart läuft; Konfiguration vorübergehend gesperrt.')
   selected=self.worlds.selected()
   if selected is None:raise Problem(409,'Keine Welt für den nächsten Start ausgewählt.')
   world=next((w for w in self.worlds.list()['worlds'] if w['id']==selected['id']),None)
   if world is None or not world['compatible']:raise Problem(409,'Ausgewähltes Runtime-Paar ist nicht kompatibel.')
   return world,{}
 def settings(self):
  try:
   world,snap=self.configuration_target();root=pathlib.Path(world['root']);_,_,cfg=self.config(root);pending=int(cfg['ServerMaxPlayerCount']);active=snap.get('maxPlayers')
   return {'available':True,'running':bool(snap),'world':world['name'],'worldId':world['worldId'],'active':active,'pending':pending,'restartRequired':active is not None and active!=pending,'min':1,'max':64,'restart':dict(self.job),'lastExit':self.last_exit(root),'compatibility':self.last_compatibility(root)}
  except Problem as e:return {'available':False,'reason':e.message,'restart':dict(self.job)}
 @staticmethod
 def last_compatibility(root):
  """Result of the last check before a start, made by the same code as in the mod."""
  path=root/'logs/compatibility-last.json'
  try:
   if path.is_symlink() or path.stat().st_size>262144:return None
   value=json.loads(path.read_text());return {k:value.get(k) for k in ('status','tested','worldAllowed','approved','approvalRequired','reason','gameVersion','reference','unity','adapterVersion','components')} if compatibility_valid(value) else None
  except (OSError,ValueError,AttributeError):return None
 @staticmethod
 def last_exit(root):
  """Report of the server supervisor without paths and log text."""
  path=root/'logs/supervisor-last-exit.json'
  try:
   if path.is_symlink() or path.stat().st_size>262144:return None
   value=json.loads(path.read_text());return {k:value.get(k) for k in ('endedUtc','expected','exitCode','signal','uptimeSeconds','restart')}|{'consistencyError':bool(value.get('consistencyMarkers'))}
  except (OSError,ValueError,AttributeError):return None
 def slots(self,value):
  if type(value) is not int or not 1<=value<=64:raise Problem(400,'Playerslots müssen innerhalb des IWE-Verwaltungsbereichs 1–64 liegen.')
  if not self.lock.acquire(False):raise Problem(409,'Serversteuerung ist bereits aktiv.')
  try:
   world,_=self.configuration_target();root=pathlib.Path(world['root']);path,tree,cfg=self.config(root)
   if int(cfg['ServerMaxPlayerCount'])!=value:
    old=path.read_bytes();backup=path.with_name('serverconfig.xml.backup-'+time.strftime('%Y%m%dT%H%M%S')+'-'+uuid.uuid4().hex[:8]);atomic_write(backup,old)
    nodes=[n for n in tree.getroot() if n.get('name')=='ServerMaxPlayerCount']
    if len(nodes)!=1:raise Problem(409,'Playerslot-Konfiguration ist nicht eindeutig.')
    nodes[0].set('value',str(value));atomic_write(path,ET.tostring(tree.getroot(),encoding='utf-8',xml_declaration=True))
    # Runtime setting belongs to this prepared world, never to generator identity.
    atomic_write(root/'server-runtime-settings.json',json.dumps({'schema':1,'maxPlayers':value}).encode())
   self.worlds.audit.add('server_slots','pending_restart');return self.settings()
  finally:self.lock.release()
 def restart(self):
  if not self.lock.acquire(False):raise Problem(409,'Ein Server-Neustart läuft bereits.')
  try:
   world,snap=self.current();root=pathlib.Path(world['root']);identity=self.identity(root,snap['pid'])
   if identity is None:raise Problem(409,'Serverprozess ist bereits beendet.')
   _,_,cfg=self.config(root)
   if cfg.get('TelnetEnabled','').lower()!='true':raise Problem(409,'Lokale native Telnet-Konsole ist deaktiviert; kein Signal-Fallback.')
   if not self.owns_port(identity[0],int(cfg['TelnetPort'])):raise Problem(409,'Telnet-Port gehört nicht nachweislich zum verwalteten Serverprozess.')
   self.job={'id':uuid.uuid4().hex,'state':'Saving','world':world['name'],'worldId':world['worldId'],'error':None};self.persist();self.worlds.audit.add('server_restart','requested')
   threading.Thread(target=self.worker,args=(world,snap,identity,cfg),daemon=True,name='iwe-server-restart').start();return dict(self.job)
  except Exception:self.lock.release();raise
 def persist(self):atomic_write(self.journal,json.dumps(self.job).encode())
 def phase(self,state):self.job={**self.job,'state':state};self.persist()
 @staticmethod
 def console(cfg,command):
  # Fixed allowlist; caller verifies signed Bridge/PID/listener ownership.
  # Existing Telnet password is used when configured. Never return secrets.
  if command not in ('saveworld','shutdown'):raise ValueError('Unsupported lifecycle operation')
  with socket.create_connection(('127.0.0.1',int(cfg['TelnetPort'])),timeout=5) as stream:
   stream.settimeout(.3)
   def read(seconds):
    data=b'';end=time.monotonic()+seconds
    while time.monotonic()<end:
     try:
      part=stream.recv(8192)
      if not part:break
      data+=part
      if len(data)>131072:break
     except socket.timeout:continue
    return data.decode(errors='replace')
   read(.5)
   if cfg.get('TelnetPassword'):
    stream.sendall((cfg['TelnetPassword']+'\n').encode());auth=read(.7)
    if 'incorrect' in auth.lower() or 'failed' in auth.lower():raise Problem(409,'Native Konsolenauthentifizierung fehlgeschlagen.')
   stream.sendall((command+'\n').encode());reply=read(5)
   if command=='saveworld' and 'world saved' not in reply.lower():raise Problem(409,'Native Save-Anforderung wurde nicht bestätigt; Shutdown abgebrochen.')
 def worker(self,world,snap,identity,cfg):
  try:
   root=pathlib.Path(world['root'])
   if self.identity(root,identity[0])!=identity:raise Problem(409,'Serverprozess hat sich vor dem Save geändert.')
   if not self.owns_port(identity[0],int(cfg['TelnetPort'])):raise Problem(409,'Telnet-Prozesszuordnung hat sich geändert.')
   self.console(cfg,'saveworld');self.phase('Stopping');self.console(cfg,'shutdown');self.phase('WaitingForExit')
   deadline=time.monotonic()+120
   while self.identity(root,identity[0])==identity:
    if time.monotonic()>deadline:raise Problem(409,'Server beendet sich nicht regulär. Kein Prozess wurde erzwungen beendet.')
    time.sleep(.5)
   if self.worlds.process is not None:self.worlds.process.poll()
   self.phase('WaitingForPorts');deadline=time.monotonic()+30
   while True:
    occupied=False
    for key in ('ServerPort','TelnetPort'):
     with socket.socket() as check:
      check.settimeout(.2);occupied|=check.connect_ex(('127.0.0.1',int(cfg[key])))==0
    if not occupied:break
    if time.monotonic()>deadline:raise Problem(409,'Serverports bleiben belegt; kein zweiter Server gestartet.')
    time.sleep(.5)
   self.phase('Starting');result=self.worlds._start_world(world);self.phase('Initializing')
   log=pathlib.Path(result['log']);deadline=time.monotonic()+600
   while time.monotonic()<deadline:
    if self.worlds.process.poll() is not None:raise Problem(409,'Neuer Serverprozess wurde vor SESSION_READY beendet. Log: '+log.name)
    from worlds import tail_text
    text=tail_text(log,1048576)
    matches=re.findall(r'IWE_SERVER_LAUNCH log=([^\r\n]+)',text)
    if matches:
     native=pathlib.Path(matches[-1]).resolve()
     if native.is_relative_to(root/'logs'):text+='\n'+tail_text(native,1048576)
    if 'WORLD_START_FAILED' in text or 'Failed initializing ModAPI' in text:raise Problem(409,'Native Initialisierung fehlgeschlagen: '+log.name)
    bridge=self.worlds.bridge;bridge.refresh();data=bridge.data or {}
    if 'WORLD_MANAGER_INITIALIZED' in text and 'SESSION_READY' in text and bridge.online() and data.get('worldId')==world['worldId'] and data.get('instance')!=snap['instance'] and data.get('phase')=='world_ready':
     if data.get('maxPlayers')!=int(cfg['ServerMaxPlayerCount']):raise Problem(409,'Aktive Playerslots entsprechen nicht der gespeicherten Konfiguration.')
     self.phase('Ready');self.worlds.audit.add('server_restart','ready');return
    time.sleep(1)
   raise Problem(409,'Neuer Server erreicht SESSION_READY nicht innerhalb von 600 Sekunden; kein erzwungenes Beenden.')
  except Exception as e:
   self.job={**self.job,'state':'Failed','error':e.message if isinstance(e,Problem) else 'Lifecycle-Fehler: '+type(e).__name__};self.persist();self.worlds.audit.add('server_restart','failed')
  finally:self.lock.release()
