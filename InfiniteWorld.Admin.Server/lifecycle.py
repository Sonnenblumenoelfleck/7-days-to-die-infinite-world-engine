"""Fixed local dedicated-server lifecycle. No caller-supplied paths, PIDs or commands."""
import json,os,pathlib,re,signal,socket,threading,time,uuid,xml.etree.ElementTree as ET
from core import Problem,atomic_write,compatibility_valid,redact_text

class Lifecycle:
 STOP_TIMEOUT=180;TERMINATE_TIMEOUT=20;PORT_TIMEOUT=30
 # States in which nothing runs any more and a new request is accepted.
 FINAL=('Idle','Ready','Failed','Stopped')
 def __init__(self,worlds):
  self.worlds=worlds;self.lock=threading.Lock();self.job={'state':'Idle'};self.closed=threading.Event();self.stuck=None;self.journal=worlds.root/'server-lifecycle.json'
  if self.journal.is_file() and self.journal.stat().st_size<8192:
   try:
    old=json.loads(self.journal.read_text())
    if type(old) is not dict:raise ValueError()
    if old.get('state') not in self.FINAL:old.update(state='Failed',error='Dashboard während '+('des Herunterfahrens' if old.get('kind')=='stop' else 'des Neustarts')+' beendet; tatsächlichen Serverstatus prüfen. Kein automatischer zweiter Start.')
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
   fields=(proc/'stat').read_text().rsplit(')',1)[1].split()
   if fields[0] in ('Z','X','x'):return None
   args=(proc/'cmdline').read_bytes().decode().split('\0')
   if not args or not args[0]:return None
   if proc.stat().st_uid!=os.getuid() or '7DaysToDieServer' not in pathlib.Path(args[0]).name:raise ValueError()
   user=next((a.split('=',1)[1] for a in args if a.lower().startswith('-userdatafolder=')),None)
   if user is None or pathlib.Path(user).resolve()!=root/'userdata':raise ValueError()
   return (int(pid),fields[19])
  except FileNotFoundError:return None
  except (OSError,ValueError,IndexError):raise Problem(409,'Serverprozess konnte nicht eindeutig dieser Welt zugeordnet werden.')
 def abandoned(self):
  """A server of a registered world that runs without a live bridge: left over from an earlier dashboard, still starting, or stuck."""
  found=[];worlds=None
  for entry in pathlib.Path('/proc').iterdir():
   if not entry.name.isdigit():continue
   try:
    if entry.stat().st_uid!=os.getuid():continue
    args=(entry/'cmdline').read_bytes().decode().split('\0')
   except (OSError,UnicodeError):continue
   if not args[0] or '7DaysToDieServer' not in pathlib.Path(args[0]).name:continue
   data=next((a.split('=',1)[1] for a in args if a.lower().startswith('-userdatafolder=')),None)
   if data is None:continue
   if worlds is None:worlds=self.worlds.list()['worlds']
   for world in worlds:
    root=pathlib.Path(world['root']).resolve()
    if pathlib.Path(data).resolve()==root/'userdata' and world.get('compatible'):found.append((world,{'pid':int(entry.name)}))
  if len(found)>1:raise Problem(409,'Mehrere verwaltete Server laufen; keiner wurde angefasst.')
  return found[0] if found else None
 def running(self):
  """World and process of the one server this dashboard manages. Servers it does not know are never returned."""
  try:return self.current()
  except Problem as e:
   if self.worlds.bridge.online():raise
   found=self.abandoned()
   if found is None:raise Problem(409,'Es läuft kein von diesem Dashboard verwalteter Server.') from e
   return found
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
   left=None if self.worlds.bridge.online() else self.abandoned()
   world,snap=self.configuration_target();active_world=world;selected=self.worlds.selected()
   if isinstance(selected,dict) and selected.get('id')!=world['id']:world=self.worlds.restart_target(world)
   root=pathlib.Path(world['root']);_,_,cfg=self.config(root);pending=int(cfg['ServerMaxPlayerCount']);active=snap.get('maxPlayers')
   return {'selectedWorld':selected.get('name') if isinstance(selected,dict) else None,'selectedId':selected.get('id') if isinstance(selected,dict) else None,'pendingWorld':world['name'],'activeWorld':active_world['name'] if snap else None,'activeWorldId':snap.get('worldId'),'available':True,'running':bool(snap),'stoppable':bool(snap) or left is not None,'unmanaged':left is not None,'force':self.forceable(),'world':active_world['name'] if snap else world['name'],'worldId':snap.get('worldId') if snap else world['worldId'],'pendingWorldId':world['worldId'],'active':active,'pending':pending,'restartRequired':bool(snap) and (active!=pending or pathlib.Path(active_world['root']).resolve()!=root.resolve()),'min':1,'max':64,'restart':dict(self.job),'lastExit':self.last_exit(pathlib.Path(active_world['root'])),'compatibility':self.last_compatibility(root)}
  except Problem as e:return {'available':False,'reason':e.message,'restart':dict(self.job),'stoppable':self.can_stop(),'force':self.forceable()}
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
 @staticmethod
 def native_log(root,pid):
  args=(pathlib.Path('/proc')/str(pid)/'cmdline').read_bytes().decode().split('\0')
  if '-logfile' not in args:raise Problem(409,'Native Logquelle fehlt.')
  path=pathlib.Path(args[args.index('-logfile')+1])
  if path.is_symlink() or not path.resolve().is_relative_to(root/'logs'):raise Problem(409,'Native Logquelle gehört nicht zur aktiven Runtime.')
  return path
 def terminal(self):
  # Each response belongs to exactly one verified live process; no retained file stream.
  from core import redact_text,now_ms
  result={'instance':None,'worldId':None,'world':None,'build':None,'rows':[],'error':self.job.get('error')}
  try:
   world,snapshot=self.current();root=pathlib.Path(world['root']);pid=snapshot['pid']
   if self.identity(root,pid) is None:raise Problem(409,'Serverprozess ist beendet.')
   path=self.native_log(root,pid)
   from worlds import tail_text
   lines=tail_text(path,65536).splitlines()[-500:]
   # Raw platform authentication records do not belong in the web console.
   lines=[redact_text(line) for line in lines if not re.search(r'(?i)ticket|authorization|\[auth\]|authenticat|platformid|crossid|ownerid|shared.key',line)]
   with self.worlds.bridge.lock:
    current=self.worlds.bridge.data or {}
    if current.get('instance')!=snapshot['instance'] or self.worlds.bridge.root.resolve()!=root/'userdata/IWE/Admin':raise Problem(409,'Serverinstanz wechselt; alte Logantwort verworfen.')
   result.update(instance=snapshot['instance'],worldId=snapshot['worldId'],world=snapshot['world'],build=world['serverBuild'],rows=[{'id':str(i),'utcMs':now_ms(),'level':'ERROR' if ' ERR ' in line or 'Exception' in line else 'INFO','component':'Native','message':line} for i,line in enumerate(lines)])
  except (Problem,OSError,ValueError,IndexError) as e:result['error']=self.job.get('error') or (e.message if isinstance(e,Problem) else 'Native Logquelle nicht verfügbar.')
  return result
 def slots(self,value):
  if type(value) is not int or not 1<=value<=64:raise Problem(400,'Playerslots müssen innerhalb des IWE-Verwaltungsbereichs 1–64 liegen.')
  if not self.lock.acquire(False):raise Problem(409,'Serversteuerung ist bereits aktiv.')
  try:
   world,_=self.configuration_target();selected=self.worlds.selected()
   if isinstance(selected,dict) and selected.get('id')!=world['id']:world=self.worlds.restart_target(world)
   root=pathlib.Path(world['root']);path,tree,cfg=self.config(root)
   if int(cfg['ServerMaxPlayerCount'])!=value:
    old=path.read_bytes();backup=path.with_name('serverconfig.xml.backup-'+time.strftime('%Y%m%dT%H%M%S')+'-'+uuid.uuid4().hex[:8]);atomic_write(backup,old)
    nodes=[n for n in tree.getroot() if n.get('name')=='ServerMaxPlayerCount']
    if len(nodes)!=1:raise Problem(409,'Playerslot-Konfiguration ist nicht eindeutig.')
    nodes[0].set('value',str(value));atomic_write(path,ET.tostring(tree.getroot(),encoding='utf-8',xml_declaration=True))
    # Runtime setting belongs to this prepared world, never to generator identity.
    atomic_write(root/'server-runtime-settings.json',json.dumps({'schema':1,'maxPlayers':value}).encode())
   self.worlds.audit.add('server_slots','pending_restart');return self.settings()
  finally:self.lock.release()
 def can_stop(self):
  try:self.running();return True
  except (Problem,OSError):return False
 def forceable(self):
  """Name of the world whose server did not end in time, while exactly that process still exists."""
  stuck=self.stuck
  if stuck is None or self.lock.locked():return None
  world,identity=stuck
  try:alive=self.identity(pathlib.Path(world['root']),identity[0])==identity
  except Problem:alive=False
  return world['name'] if alive else None
 def stop(self):
  """Save, shut down and wait. Never ends a process by force and never touches another server."""
  if not self.lock.acquire(False):raise Problem(409,'Eine Serveraktion läuft bereits; keine zweite gestartet.')
  try:
   world,snap=self.running();root=pathlib.Path(world['root']);identity=self.identity(root,snap['pid'])
   if identity is None:raise Problem(409,'Der Server ist bereits gestoppt.')
   _,_,cfg=self.config(root)
   if cfg.get('TelnetEnabled','').lower()!='true':raise Problem(409,'Lokale native Telnet-Konsole ist deaktiviert; kein Signal-Fallback.')
   if not self.owns_port(identity[0],int(cfg['TelnetPort'])):raise Problem(409,'Der Server nimmt noch keine Konsolenbefehle an (Start läuft?) oder der Telnet-Port gehört ihm nicht.')
   self.stuck=None;self.job={'kind':'stop','id':uuid.uuid4().hex,'state':'Saving','world':world['name'],'worldId':world.get('worldId'),'error':None};self.persist();self.worlds.audit.add('server_stop','requested')
   threading.Thread(target=self.stop_worker,args=(world,identity,cfg),daemon=True,name='iwe-server-stop').start();return dict(self.job)
  except Exception:self.lock.release();raise
 def stop_worker(self,world,identity,cfg):
  root=pathlib.Path(world['root']);log=None
  try:
   try:log=self.native_log(root,identity[0])
   except (OSError,ValueError,IndexError,Problem):pass
   self.shut_down(root,identity,cfg,self.STOP_TIMEOUT);self.finish(world,log,False)
  except Exception as e:self.stop_failed(world,identity,log,e)
  finally:self.lock.release()
 def finish(self,world,log,forced):
  from server_log import closed_cleanly
  _,_,cfg=self.config(pathlib.Path(world['root']));self.phase('WaitingForPorts');self.wait_ports(cfg);clean=log is not None and closed_cleanly(log);name=log.name if log is not None else None
  if not clean and not forced:raise Problem(409,'Der Server ist beendet, hat den sauberen Abschluss aber nicht bestätigt. Vor dem nächsten Start das Protokoll prüfen.')
  self.stuck=None;self.worlds.list_at=0;self.worlds.bridge.refresh();self.job={**self.job,'state':'Stopped','clean':clean,'forced':forced,'log':name,'error':'Zwangsweise beendet: Änderungen seit dem letzten Speichern können fehlen. Vor dem nächsten Start das Protokoll prüfen.' if forced else None};self.persist();self.worlds.audit.add('server_stop','forced' if forced else 'stopped')
 def stop_failed(self,world,identity,log,e):
  try:alive=self.identity(pathlib.Path(world['root']),identity[0])==identity
  except Problem:alive=False
  text=e.message if isinstance(e,Problem) else 'Lifecycle-Fehler: '+type(e).__name__+': '+redact_text(str(e))[:2000]
  if alive and self.job['state']=='WaitingForExit':self.stuck=(world,identity)
  self.job={**self.job,'state':'Failed','alive':alive,'log':log.name if log is not None else None,'error':text};self.persist();self.worlds.audit.add('server_stop','failed')
 def force(self,name):
  """Second, separate decision after a shutdown that did not end. Only for exactly that process."""
  if not self.lock.acquire(False):raise Problem(409,'Eine Serveraktion läuft bereits; keine zweite gestartet.')
  try:
   if self.stuck is None:raise Problem(409,'Zwangsweises Beenden ist erst nach einem fehlgeschlagenen Herunterfahren möglich.')
   world,identity=self.stuck
   if name!=world['name']:raise Problem(400,'Der Weltname stimmt nicht überein.')
   if self.identity(pathlib.Path(world['root']),identity[0])!=identity:self.stuck=None;raise Problem(409,'Der Server ist bereits gestoppt.')
   self.job={'kind':'stop','id':uuid.uuid4().hex,'state':'Forcing','world':world['name'],'worldId':world.get('worldId'),'error':None};self.persist();self.worlds.audit.add('server_force_stop','requested')
   threading.Thread(target=self.force_worker,args=(world,identity),daemon=True,name='iwe-server-force').start();return dict(self.job)
  except Exception:self.lock.release();raise
 def force_worker(self,world,identity):
  root=pathlib.Path(world['root']);log=None
  try:
   try:log=self.native_log(root,identity[0])
   except (OSError,ValueError,IndexError,Problem):pass
   # The handle keeps naming the same process, even if its number were used again.
   handle=os.pidfd_open(identity[0])
   try:
    if self.identity(root,identity[0])!=identity:raise Problem(409,'Serverprozess hat sich geändert; nichts beendet.')
    for number,wait in ((signal.SIGTERM,self.TERMINATE_TIMEOUT),(signal.SIGKILL,30)):
     try:signal.pidfd_send_signal(handle,number)
     except ProcessLookupError:break
     if self.wait_exit(root,identity,wait):break
    else:raise Problem(409,'Der Prozess ließ sich nicht beenden.')
   finally:os.close(handle)
   self.finish(world,log,True)
  except Exception as e:self.job={**self.job,'state':'WaitingForExit'};self.stop_failed(world,identity,log,e)
  finally:self.lock.release()
 def wait_exit(self,root,identity,seconds):
  deadline=time.monotonic()+seconds
  while self.identity(root,identity[0])==identity:
   if time.monotonic()>deadline:return False
   time.sleep(.25)
  if self.worlds.process is not None:
   # The supervisor writes its report after the server has ended.
   end=time.monotonic()+15
   while self.worlds.process.poll() is None and time.monotonic()<end:time.sleep(.1)
  return True
 def shut_down(self,root,identity,cfg,seconds):
  self.phase('Saving')
  if self.identity(root,identity[0])!=identity:raise Problem(409,'Serverprozess hat sich vor dem Save geändert.')
  if not self.owns_port(identity[0],int(cfg['TelnetPort'])):raise Problem(409,'Telnet-Prozesszuordnung hat sich geändert.')
  self.console(cfg,'saveworld');self.phase('Stopping');self.console(cfg,'shutdown');self.phase('WaitingForExit')
  if not self.wait_exit(root,identity,seconds):raise Problem(409,'Server beendet sich nicht regulär. Kein Prozess wurde erzwungen beendet.')
 def wait_ports(self,cfg):
  deadline=time.monotonic()+self.PORT_TIMEOUT
  while True:
   occupied=False
   for key in ('ServerPort','TelnetPort'):
    if key not in cfg:continue
    with socket.socket() as check:
     check.settimeout(.2);occupied|=check.connect_ex(('127.0.0.1',int(cfg[key])))==0
   if not occupied:return
   if time.monotonic()>deadline:raise Problem(409,'Serverports bleiben belegt; kein zweiter Server gestartet.')
   time.sleep(.5)
 def restart(self):
  if not self.lock.acquire(False):raise Problem(409,'Eine Serveraktion läuft bereits; keine zweite gestartet.')
  try:
   world,snap=self.current();root=pathlib.Path(world['root']);identity=self.identity(root,snap['pid'])
   if identity is None:raise Problem(409,'Serverprozess ist bereits beendet.')
   _,_,cfg=self.config(root)
   if cfg.get('TelnetEnabled','').lower()!='true':raise Problem(409,'Lokale native Telnet-Konsole ist deaktiviert; kein Signal-Fallback.')
   if not self.owns_port(identity[0],int(cfg['TelnetPort'])):raise Problem(409,'Telnet-Port gehört nicht nachweislich zum verwalteten Serverprozess.')
   target=self.worlds.restart_target(world)
   self.stuck=None;self.job={'kind':'restart','id':uuid.uuid4().hex,'state':'Validating','world':target['name'],'worldId':target['worldId'],'sourceWorld':world['name'],'sourceWorldId':world['worldId'],'targetBuild':target.get('serverBuild'),'error':None};self.persist();self.worlds.audit.add('server_restart','requested')
   threading.Thread(target=self.worker,args=(world,snap,identity,cfg,target),daemon=True,name='iwe-server-restart').start();return dict(self.job)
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
 def worker(self,world,snap,identity,cfg,target=None):
  try:
   target=world if target is None else target
   target_cfg=self.worlds.preflight_target(target)
   # A destination listener owned by another process must not cost A its uptime.
   for name in ('ServerPort','TelnetPort'):
    if name not in target_cfg:continue
    port=int(target_cfg[name])
    with socket.socket() as probe:
     probe.settimeout(.2)
     if probe.connect_ex(('127.0.0.1',port))==0 and not self.owns_port(identity[0],port):raise Problem(409,'Zielport ist durch eine andere Instanz belegt; Quellwelt bleibt aktiv.')
   if 'ServerPort' in target_cfg:
    start=int(target_cfg['ServerPort']);old=int(cfg['ServerPort'])
    for port in range(start,start+3):
     if old<=port<=old+2:continue
     with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as probe:
      try:probe.bind(('0.0.0.0',port))
      except OSError:raise Problem(409,'UDP-Zielport '+str(port)+' ist belegt; Quellwelt bleibt aktiv.')
   self.shut_down(pathlib.Path(world['root']),identity,cfg,120);self.phase('WaitingForPorts');self.wait_ports(cfg)
   self.phase('Starting');result=self.worlds._start_world(target);root=pathlib.Path(target['root']);self.phase('Initializing')
   log=pathlib.Path(result['log']);deadline=time.monotonic()+600
   while time.monotonic()<deadline:
    if self.worlds.process.poll() is not None:raise Problem(409,'Neuer Serverprozess wurde vor SESSION_READY beendet. Log: '+log.name)
    from worlds import tail_text
    text=tail_text(log,1048576)
    matches=re.findall(r'IWE_SERVER_LAUNCH log=([^\r\n]+)',text)
    if matches:
     native=pathlib.Path(matches[-1]).resolve()
     if native.is_relative_to(root/'logs'):text+='\n'+tail_text(native,1048576)
    if 'WORLD_START_FAILED' in text or 'Failed initializing ModAPI' in text:
     from worlds import native_creation_error
     raise Problem(409,native_creation_error(text)+' · '+log.name)
    bridge=self.worlds.bridge;bridge.refresh();data=bridge.data or {}
    if bridge.online() and data.get('worldId')==target['worldId'] and self.identity(root,data.get('pid')) is not None:
     try:text+='\n'+tail_text(self.native_log(root,data['pid']),1048576)
     except (OSError,ValueError,IndexError,Problem):pass
    if 'WORLD_MANAGER_INITIALIZED' in text and 'SESSION_READY' in text and bridge.online() and data.get('worldId')==target['worldId'] and data.get('instance')!=snap['instance'] and data.get('phase')=='world_ready':
     if data.get('world')!=target_cfg['GameWorld']+'/'+target_cfg['GameName']:raise Problem(409,'Aktiver Weltname/Spielstand entspricht nicht der Zielwelt.')
     if self.identity(root,data.get('pid')) is None:raise Problem(409,'Neue Prozessidentität ist nicht bestätigt.')
     if target.get('serverBuild') and 'modBuild='+target['serverBuild'] not in text:raise Problem(409,'Aktiver IWE-Build entspricht nicht der Ziel-Runtime.')
     if data.get('maxPlayers')!=int(target_cfg['ServerMaxPlayerCount']):raise Problem(409,'Aktive Playerslots entsprechen nicht der gespeicherten Konfiguration.')
     self.worlds.list_at=0;self.phase('Ready');self.worlds.audit.add('server_restart','ready');return
    time.sleep(1)
   raise Problem(409,'Neuer Server erreicht SESSION_READY nicht innerhalb von 600 Sekunden; kein erzwungenes Beenden.')
  except Exception as e:
   self.job={**self.job,'state':'Failed','error':e.message if isinstance(e,Problem) else 'Lifecycle-Fehler: '+type(e).__name__+': '+redact_text(str(e))[:2000]};self.persist();self.worlds.audit.add('server_restart','failed')
  finally:self.lock.release()
