"""Independent local dashboard state, authentication and signed filesystem IPC. Standard library only."""
from __future__ import annotations
import base64,collections,hashlib,hmac,json,math,os,pathlib,re,secrets,stat,threading,time,uuid

MAX_FILE=2*1024*1024
ID=re.compile(r'^[0-9a-f]{32}$')
PLATFORM=re.compile(r'^[A-Za-z][A-Za-z0-9]{0,15}_[A-Za-z0-9:.-]{1,96}$')
METRIC=re.compile(r'\b(captureMs|nativeScanMs|reconcileMs|logicalPrepareMs|logicalReleaseMs|logicalTerrainMs|generationQueueMs|generationPersistMs|nativeTerrainMs|nativeSaveRequestMs|nativeChunksProduced|terrainHeightReads|terrainBiomeReads|terrainDensityWrites|terrainErrors|terrainCacheHits|terrainCacheMisses|terrainActiveJobs|terrainGeneratedChunks|terrainTouchedRegions|lodTileRequests|lodCacheTiles|lodCacheHits|lodCacheMisses|lodCacheEvictions|lodLastBuildMs|playableNativeReady|playableRequired|playableGrantedChunks|playableActive|playableRequests|playableDenied|playableBoundaryOverrides|playableRadiationOverrides|region4ReadyChunks|regionRequiredChunks|m6Desired|m6Ready|m6Pending|m6Requests|m6BoundaryQueries|m6WaitingQueries|m6RadiationQueries)=([0-9]+(?:\.[0-9]+)?)')
DEFAULTS={'Enabled':True,'BindAddress':'127.0.0.1','Port':8081,'PlayerUpdateIntervalMs':500,'WorldUpdateIntervalMs':2000,'MetricsHistorySeconds':600,'BridgeDirectory':'','AutoDiscover':True,'StateDirectory':'artifacts/dashboard/state','DemoMode':False}
HEALTH=('Healthy','Degraded','RecoveryPending','Critical')
class Problem(Exception):
 def __init__(self,status,message):self.status=status;self.message=message;super().__init__(message)
def now_ms():return int(time.time()*1000)
def private_dir(path):
 path=pathlib.Path(path);path.mkdir(parents=True,exist_ok=True)
 if path.is_symlink() or path.stat().st_uid!=os.getuid():raise ValueError('Private state directory must be owned by the current user, without symlinks.')
 os.chmod(path,0o700);return path

def private_read(path,limit=MAX_FILE):
 fd=os.open(path,os.O_RDONLY|os.O_NOFOLLOW)
 try:
  info=os.fstat(fd)
  if not stat.S_ISREG(info.st_mode) or info.st_uid!=os.getuid() or info.st_mode&0o077 or info.st_size>limit:raise ValueError('Unsafe private bridge file permissions or size.')
  with os.fdopen(fd,'rb',closefd=False) as f:return f.read(limit+1)
 finally:os.close(fd)
def atomic_write(path,data):
 path=pathlib.Path(path);temp=path.with_name(path.name+'.'+uuid.uuid4().hex+'.tmp')
 fd=os.open(temp,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 try:
  with os.fdopen(fd,'wb') as f:f.write(data);f.flush();os.fsync(f.fileno())
  os.replace(temp,path)
 finally:
  if temp.exists():temp.unlink()
def sign(value,key):
 body=json.dumps(value,separators=(',',':'),ensure_ascii=True,allow_nan=False).encode()
 return json.dumps({'body':base64.b64encode(body).decode(),'mac':hmac.new(key,body,hashlib.sha256).hexdigest()},separators=(',',':')).encode()
def verify(raw,key):
 if len(raw)>MAX_FILE:raise ValueError('Bridge file exceeds limit.')
 envelope=json.loads(raw);body=base64.b64decode(envelope['body'],validate=True)
 if not hmac.compare_digest(hmac.new(key,body,hashlib.sha256).hexdigest(),envelope.get('mac','')):raise ValueError('Bridge signature mismatch.')
 return json.loads(body,parse_constant=lambda _: (_ for _ in ()).throw(ValueError('Non-finite JSON')))
def config_load(path):
 raw=json.loads(pathlib.Path(path).read_text());cfg=DEFAULTS|raw.get('Dashboard',{})
 if cfg['BindAddress']!='127.0.0.1':raise ValueError('Only 127.0.0.1 is supported. Use an authenticated TLS proxy/VPN for remote access.')
 if type(cfg['Port']) is not int or not 1024<=cfg['Port']<=65535:raise ValueError('Port must be 1024..65535.')
 for key,low,high in [('PlayerUpdateIntervalMs',250,5000),('WorldUpdateIntervalMs',1000,10000),('MetricsHistorySeconds',30,3600)]:
  if type(cfg[key]) is not int or not low<=cfg[key]<=high:raise ValueError('Invalid '+key)
 for field in ('Enabled','DemoMode','AutoDiscover'):
  if type(cfg[field]) is not bool:raise ValueError('Invalid '+field)
 return cfg

def exact_coordinate(value):
 if not isinstance(value,str) or not re.fullmatch(r'0|-?[1-9][0-9]*',value) or not -(1<<63)<=int(value)<(1<<63):raise ValueError('Coordinates must be exact Int64 decimal strings.')
 return value

COMPATIBILITY={'Verified','CompatibleCandidate','PartiallyCompatible','Incompatible','Unknown'}
def compatibility_valid(c):
 return type(c) is dict and c.get('status') in COMPATIBILITY and all(type(c.get(k)) is bool for k in ('tested','worldAllowed')) and c['tested']==(c['status']=='Verified') and isinstance(c.get('gameVersion'),str) and type(c.get('components')) is list and len(c['components'])<=32 and all(type(r) is dict and isinstance(r.get('name'),str) and type(r.get('enabled')) is bool for r in c['components'])
def validate_snapshot(s):
 if type(s) is not dict or s.get('schema')!=1 or not ID.fullmatch(s.get('instance','')) or type(s.get('online')) is not bool or type(s.get('utcMs')) is not int:raise ValueError('Unsupported snapshot schema.')
 for field,limit in [('players',4096),('regions',256),('chunks',4096),('admins',2048),('logs',256)]:
  if type(s.get(field)) is not list or len(s[field])>limit:raise ValueError('Invalid '+field)
 for player in s['players']:
  if type(player.get('entityId')) is not int:raise ValueError('Invalid entity ID.')
  for field in ('globalX','globalZ','regionX','regionZ','chunkX','chunkZ'):
   if player.get(field) is not None:exact_coordinate(player[field])
 for field in ('regions','chunks'):
  for row in s[field]:exact_coordinate(row['x']);exact_coordinate(row['z'])
 health=s.get('health')
 if health is not None and (type(health) is not dict or health.get('state') not in HEALTH or not isinstance(health.get('reason'),str) or type(health.get('gauges')) is not list or len(health['gauges'])>64):raise ValueError('Invalid health record.')
 compatibility=s.get('compatibility')
 if compatibility is not None and not compatibility_valid(compatibility):raise ValueError('Invalid compatibility record.')
 seasons=s.get('seasons')
 if seasons is not None and not seasons_valid(seasons):raise ValueError('Invalid season record.')
 farming=s.get('farming')
 if farming is not None and not farming_valid(farming):raise ValueError('Invalid farming record.')
 climate=s.get('climate')
 if climate is not None and not climate_valid(climate):raise ValueError('Invalid climate record.')
 weather=s.get('weather')
 if weather is not None and not weather_valid(weather):raise ValueError('Invalid weather record.')
 moon=s.get('moon')
 if moon is not None and not moon_valid(moon):raise ValueError('Invalid blood moon record.')
 water=s.get('water')
 if water is not None and not water_valid(water):raise ValueError('Invalid irrigation record.')
 for row in s['logs']:
  if not isinstance(row.get('id'),str) or type(row.get('utcMs')) is not int or not isinstance(row.get('message'),str):raise ValueError('Invalid log record.')
 return s

FARM_FIELDS=('farmEnabled','farmForestOnly','farmWinterRest','farmFrostDamage','farmSpeed','farmRevision')
CLIMATE_FIELDS=('climateLight','climateNetworks','climateSurvival','climateRevision')
SEASON_STATES=('NotStarted','Off','Active','Faulted','Stopped')
WATER_FIELDS=('waterEnabled','waterDrought','waterUse','waterRain','waterRevision')
WEATHER_EVENTS=('ColdSnap','Heatwave','Drought','HeavyRain','Blizzard','Thunderstorm','DenseFog','DustStorm','ToxicStorm')
WEATHER_LIMITS={'every':(1,1000),'shortest':(1,720),'longest':(1,720),'pause':(1,24000),'intensity':(25,150),'seasons':(1,15),'biomes':(1,31),'temperature':(-25,25),'rain':(-1,100),'fog':(-1,60),'wind':(-1,100)}
WEATHER_TEXT={'every':'Die Häufigkeit muss 1 bis 1000 Tage sein.','shortest':'Die Dauer muss 1 bis 720 Stunden sein.','longest':'Die Dauer muss 1 bis 720 Stunden sein.','pause':'Die Pause muss 1 bis 24000 Stunden sein.','intensity':'Die Stärke muss 25 bis 150 Prozent sein.','seasons':'Mindestens eine Jahreszeit wählen.','biomes':'Mindestens ein Biom wählen.','temperature':'Die Temperaturänderung muss -25 bis 25 Grad sein.','rain':'Der Niederschlag muss 0 bis 100 Prozent sein.','fog':'Der Nebel muss 0 bis 60 Prozent sein.','wind':'Der Wind muss 0 bis 100 Prozent sein.'}
WEATHER_RULE=('enabled',*WEATHER_LIMITS,'storm')
def weather_name(k):return 'weather'+k[0].upper()+k[1:]
WEATHER_SETTINGS=tuple(weather_name(k) for k in (*WEATHER_RULE,'revision'))
WEATHER_FIELDS=('weatherEvent','weatherHours',*WEATHER_SETTINGS)
WEATHER_ACTIONS={'weather_configure':{'weatherEvent',*WEATHER_SETTINGS},'weather_start':{'weatherEvent','weatherHours'},'weather_end':{'weatherEvent'}}
def weather_problem(v):
 if any(type(v.get(k)) is not bool for k in ('enabled','storm')):return 'Ungültige Schalter für das Wetterereignis.'
 for k,(low,high) in WEATHER_LIMITS.items():
  if type(v.get(k)) is not int or not low<=v[k]<=high:return WEATHER_TEXT[k]
 return 'Die kürzeste Dauer ist länger als die längste.' if v['shortest']>v['longest'] else None
def weather_valid(v):
 whole=lambda r,*names:all(type(r.get(n)) is int and r[n]>=0 for n in names)
 span=lambda r:type(r) is dict and r.get('id') in WEATHER_EVENTS and isinstance(r.get('name'),str) and whole(r,'biomes','begin','end') and 1<=r['biomes']<=31 and real(r.get('strength'),0,1) and all(type(r.get(k)) is bool for k in ('admin','cut'))
 row=lambda r:type(r) is dict and r.get('id') in WEATHER_EVENTS and all(isinstance(r.get(k),str) for k in ('name','effect')) and all(type(r.get(k)) is bool for k in ('stormPossible','wide')) and whole(r,'next') and (r.get('waiting') is None or isinstance(r['waiting'],str)) and weather_problem(r) is None
 return type(v) is dict and type(v.get('active')) is bool and whole(v,'now','revision') and (v.get('problem') is None or isinstance(v['problem'],str)) and type(v.get('events')) is list and tuple(r.get('id') if type(r) is dict else None for r in v['events'])==WEATHER_EVENTS and all(map(row,v['events'])) and all(type(v.get(k)) is list and len(v[k])<=n and all(map(span,v[k])) for k,n in (('running',9),('past',30)))
MOON_FIELDS=('moonMode','moonInterval','moonMinimum','moonMaximum','moonBreak','moonRevision')
MOON_MODES=('Game','Off','Fixed','Random')
def moon_problem(mode,interval,minimum,maximum,pause):
 if mode not in MOON_MODES:return 'Unbekannter Modus.'
 if any(type(n) is not int for n in (interval,minimum,maximum,pause)):return 'Nur ganze Zahlen sind möglich.'
 if not 1<=interval<=10000:return 'Der feste Abstand muss 1 bis 10000 Tage sein.'
 if not (1<=minimum<=10000 and 1<=maximum<=10000):return 'Der kleinste und der größte Abstand müssen 1 bis 10000 Tage sein.'
 if not 0<=pause<=9999:return 'Die Mindestpause muss 0 bis 9999 Nächte sein.'
 if minimum>maximum:return f'Der kleinste Abstand ({minimum}) ist größer als der größte ({maximum}).'
 if pause+1>maximum:return f'Kein Tag ist möglich: {pause} Nächte Pause verlangen mindestens {pause+1} Tage Abstand, der größte Abstand ist aber {maximum}.'
 return None
def real(x,low,high):return type(x) in (int,float) and low<=x<=high
def water_valid(v):
 rows=lambda k,limit,names,numbers:type(v.get(k)) is list and len(v[k])<=limit and all(type(r) is dict and all(isinstance(r.get(n),str) for n in names) and all(real(r.get(n),-1e9,1e9) for n in numbers) for r in v[k])
 return type(v) is dict and all(type(v.get(k)) is bool for k in ('enabled','active','drought')) and type(v.get('use')) is int and 10<=v['use']<=500 and real(v.get('rain'),.1,50) and all(type(v.get(k)) is int and v[k]>=0 for k in ('revision','networkCount','sprinklers','soils')) and real(v.get('litres'),0,1e12) and real(v.get('capacity'),0,1e12) and (v.get('problem') is None or isinstance(v['problem'],str)) and rows('biomes',16,('name',),('days','factor','amount','hours')) and all(type(r.get('raining')) is bool for r in v['biomes']) and rows('circuits',64,('text',),('x','y','z')) and all(type(r.get('working')) is bool for r in v['circuits']) and rows('species',64,('name','biomes','range','best'),('frost','water'))
def moon_valid(v):
 return type(v) is dict and moon_problem(v.get('mode'),v.get('interval'),v.get('minimum'),v.get('maximum'),v.get('break')) is None and all(type(v.get(k)) is bool for k in ('managed','waiting','active')) and all(type(v.get(k)) is int and v[k]>=0 for k in ('revision','day','hour','next','held','dusk','dawn','enemies')) and type(v.get('warning')) is int and -1<=v['warning']<=24 and isinstance(v.get('explanation'),str) and type(v.get('forecast')) is list and len(v['forecast'])<=12 and all(type(d) is int and d>0 for d in v['forecast']) and (v.get('problem') is None or isinstance(v['problem'],str))
def seasons_valid(v):
 return type(v) is dict and v.get('state') in SEASON_STATES and type(v.get('enabled')) is bool and v['enabled']==(v['state']=='Active') and v.get('season') in ('Spring','Summer','Autumn','Winter') and type(v.get('cycleDays')) is int and 4<=v['cycleDays']<=1000 and type(v.get('revision')) is int and v['revision']>=0 and type(v.get('dayOfCycle')) is int and all(type(v.get(k)) in (int,float) and 0<=v[k]<=1 for k in ('progress','seasonProgress')) and (v.get('problem') is None or isinstance(v['problem'],str))
def farming_valid(v):
 number=lambda x:type(x) in (int,float) and -1000<=x<=1000;text=lambda x:x is None or isinstance(x,str)
 if type(v) is not dict or any(type(v.get(k)) is not bool for k in ('connected','enabled','active','forestOnly','winterRest','frostDamage')) or type(v.get('speed')) is not int or not 25<=v['speed']<=400 or any(type(v.get(k)) is not int or v[k]<0 for k in ('revision','plants','roomCount')) or not text(v.get('problem')):return False
 if any(type(v.get(k)) is not list or len(v[k])>limit or any(type(r) is not dict for r in v[k]) for k,limit in (('causes',32),('biomes',16),('rooms',64))):return False
 return all(isinstance(r.get('text'),str) and type(r.get('count')) is int and r['count']>=0 for r in v['causes']) and all(isinstance(r.get('name'),str) and isinstance(r.get('reason'),str) and number(r.get('temperature')) and number(r.get('growth')) for r in v['biomes']) and all(type(r.get(k)) is int for r in v['rooms'] for k in ('x','y','z','cells')) and all(type(r.get('usable')) is bool and text(r.get('text')) and text(r.get('devices')) and number(r.get('inside')) and number(r.get('outside')) for r in v['rooms'])
def climate_valid(v):
 number=lambda x,low,high:type(x) in (int,float) and low<=x<=high
 if type(v) is not dict or any(type(v.get(k)) is not bool for k in ('connected','active','light','networks','survival')) or any(type(v.get(k)) is not int or v[k]<0 for k in ('revision','lamps','networkCount')) or not (v.get('problem') is None or isinstance(v['problem'],str)):return False
 if any(type(v.get(k)) is not list or len(v[k])>64 or any(type(r) is not dict for r in v[k]) for k in ('circuits','bodies')):return False
 return all(all(type(r.get(k)) is int for k in ('x','y','z')) and type(r.get('working')) is bool and isinstance(r.get('text'),str) for r in v['circuits']) and all(isinstance(r.get('name'),str) and isinstance(r.get('state'),str) and number(r.get('felt'),-1000,1000) and all(number(r.get(k),0,1) for k in ('wet','cold','heat')) for r in v['bodies'])
class Auth:
 def __init__(self,state):
  self.path=state/'credentials.json';self.sessions={};self.failures=collections.deque(maxlen=64);self.lock=threading.RLock()
  self.credentials=json.loads(private_read(self.path)) if self.path.exists() else None
 def set_password(self,password):
  if len(password)<14 or len(password)>256:raise ValueError('Use a password with 14..256 characters.')
  salt=secrets.token_bytes(16);iterations=600000
  value={'salt':salt.hex(),'iterations':iterations,'hash':hashlib.pbkdf2_hmac('sha256',password.encode(),salt,iterations).hex()}
  atomic_write(self.path,json.dumps(value).encode());self.credentials=value
  with self.lock:self.sessions.clear()
 def login(self,password):
  if not isinstance(password,str) or len(password)>256:raise Problem(401,'Anmeldung fehlgeschlagen.')
  with self.lock:
   now=time.monotonic()
   while self.failures and self.failures[0]<now-60:self.failures.popleft()
   if len(self.failures)>=5:raise Problem(429,'Zu viele Anmeldeversuche. Bitte eine Minute warten.')
   c=self.credentials
   valid=c is not None and hmac.compare_digest(hashlib.pbkdf2_hmac('sha256',password.encode(),bytes.fromhex(c['salt']),c['iterations']).hex(),c['hash'])
   if not valid:self.failures.append(now);raise Problem(401,'Anmeldung fehlgeschlagen.')
   self._expire(now)
   if len(self.sessions)>=16:raise Problem(429,'Zu viele aktive Sitzungen.')
   token=secrets.token_urlsafe(32);csrf=secrets.token_urlsafe(32)
   self.sessions[hashlib.sha256(token.encode()).hexdigest()]={'csrf':csrf,'expires':now+3600}
   return token,csrf
 def _expire(self,now):
  for key in list(self.sessions):
   if self.sessions[key]['expires']<now:del self.sessions[key]
 def require(self,token,csrf=None,write=False):
  with self.lock:
   self._expire(time.monotonic());session=self.sessions.get(hashlib.sha256((token or '').encode()).hexdigest())
   if session is None:raise Problem(401,'Bitte anmelden.')
   if write and (not isinstance(csrf,str) or not hmac.compare_digest(csrf,session['csrf'])):raise Problem(403,'CSRF-Prüfung fehlgeschlagen.')
   return session.copy()
 def logout(self,token):
  with self.lock:self.sessions.pop(hashlib.sha256((token or '').encode()).hexdigest(),None)

class Audit:
 def __init__(self,state):self.state=state;self.lock=threading.Lock()
 def add(self,action,outcome,target=None,command=None):
  event={'utcMs':now_ms(),'actor':'admin','action':action,'outcome':outcome,'target':target,'commandId':command}
  with self.lock:
   p=self.state/'audit.jsonl'
   if p.exists() and p.stat().st_size>1024*1024:
    old=self.state/'audit.2.jsonl';previous=self.state/'audit.1.jsonl'
    if previous.exists():os.replace(previous,old)
    os.replace(p,previous)
   fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_APPEND|os.O_NOFOLLOW,0o600)
   with os.fdopen(fd,'a') as f:f.write(json.dumps(event,ensure_ascii=True)+'\n')

class Bridge:
 def __init__(self,cfg,audit):
  self.cfg=cfg;self.audit=audit;self.root=pathlib.Path(cfg['BridgeDirectory']).expanduser().absolute() if cfg['BridgeDirectory'] else None
  self.lock=threading.RLock();self.data=None;self.error='Noch keine verifizierten Serverdaten.';self.key=None;self.signature=None;self.awaiting_instance=False
  self.logs=collections.deque(maxlen=1000);self.seen_logs=set();self.seen_order=collections.deque();self.metrics={k:collections.deque(maxlen=2048) for k in ('captureMs','nativeScanMs','reconcileMs','logicalPrepareMs','logicalReleaseMs','logicalTerrainMs','generationQueueMs','generationPersistMs','nativeTerrainMs','nativeSaveRequestMs','nativeChunksProduced','terrainHeightReads','terrainBiomeReads','terrainDensityWrites','terrainErrors','terrainCacheHits','terrainCacheMisses','terrainActiveJobs','terrainGeneratedChunks','terrainTouchedRegions','lodTileRequests','lodCacheTiles','lodCacheHits','lodCacheMisses','lodCacheEvictions','lodLastBuildMs','nativeChunks','cpuPercent','ramBytes','playableNativeReady','playableRequired','playableGrantedChunks','playableActive','playableRequests','playableDenied','playableBoundaryOverrides','playableRadiationOverrides','region4ReadyChunks','regionRequiredChunks','m6Desired','m6Ready','m6Pending','m6Requests','m6BoundaryQueries','m6WaitingQueries','m6RadiationQueries')};self.commands=collections.OrderedDict();self.stop_event=threading.Event();self.thread=None;self.last_system_sample=0;self.player_terrain={};self.playable_state=None
 def start(self):
  self.thread=threading.Thread(target=self._loop,name='iwe-admin-snapshot-reader',daemon=True);self.thread.start()
 def close(self):
  self.stop_event.set()
  if self.thread:self.thread.join(timeout=2)
 def _loop(self):
  while not self.stop_event.wait(.25):self.refresh()
 def discover(self):
  """Only live same-user dedicated processes; never recursively search user data."""
  candidates=[]
  for proc in pathlib.Path('/proc').iterdir():
   if not proc.name.isdecimal():continue
   try:
    if proc.stat().st_uid!=os.getuid():continue
    args=(proc/'cmdline').read_bytes().decode().split('\0')
    if not args or '7DaysToDieServer' not in pathlib.Path(args[0]).name:continue
    folder=next((v.split('=',1)[1] for v in args if v.lower().startswith('-userdatafolder=')),None)
    if not folder:continue
    root=pathlib.Path(folder).absolute()/'IWE/Admin';info=root.lstat()
    if not stat.S_ISDIR(info.st_mode) or info.st_uid!=os.getuid() or info.st_mode&0o077:continue
    key=bytes.fromhex(private_read(root/'shared.key',128).decode().strip())
    if len(key)!=32:continue
    snap=validate_snapshot(verify(private_read(root/'snapshot.json'),key))
    if snap['pid']!=int(proc.name) or not snap['online'] or not -2000<=now_ms()-snap['utcMs']<=5000:continue
    if root not in candidates:candidates.append(root)
   except (OSError,ValueError,KeyError,UnicodeError):continue
  if len(candidates)>1:raise ValueError('Mehrere aktive verifizierte Server: BridgeDirectory explizit konfigurieren.')
  return candidates[0] if candidates else None
 def rebind(self,root):
  with self.lock:
   self.root=pathlib.Path(root);self.cfg['BridgeDirectory']=str(self.root)
   self.data=None;self.key=None;self.signature=None;self.awaiting_instance=True;self.error='Neue Serverinstanz wird initialisiert.'
   self.logs.clear();self.seen_logs.clear();self.seen_order.clear();self.player_terrain.clear();self.playable_state=None;self.commands.clear();self.last_system_sample=0
   for series in self.metrics.values():series.clear()
 def refresh(self):
  if self.cfg.get('DemoMode'):
   with self.lock:self._accept(demo_snapshot());self.error=None
   return
  discovering=False
  try:
   with self.lock:discovering=not self.cfg['BridgeDirectory'] and self.cfg.get('AutoDiscover',True)
   if discovering:
    candidate=self.discover()
    with self.lock:
     # The server that ended keeps its last signed snapshot. It says whether the end was regular; without a fresh time it never counts as online.
     if not self.cfg['BridgeDirectory'] and candidate:self.root=candidate
     if not self.cfg['BridgeDirectory'] and self.root is None:self.error='Keine aktive signierte Bridge gefunden. Server mit IWE starten oder BridgeDirectory prüfen.';return
   with self.lock:root=self.root
   if root is None:raise ValueError('BridgeDirectory ist noch nicht konfiguriert.')
   info=root.lstat()
   if not stat.S_ISDIR(info.st_mode) or info.st_uid!=os.getuid() or info.st_mode&0o077:raise ValueError('Bridge-Verzeichnis muss privat (0700) und im Besitz dieses Benutzers sein.')
   key=bytes.fromhex(private_read(root/'shared.key',128).decode().strip())
   if len(key)!=32:raise ValueError('Ungültiger Bridge-Schlüssel.')
   raw=private_read(root/'snapshot.json');digest=hashlib.sha256(raw).digest()
   with self.lock:
    if self.root!=root:return
    self.key=key
    if digest!=self.signature:
     snapshot=validate_snapshot(verify(raw,key))
     if self.awaiting_instance and (not snapshot['online'] or not -2000<=now_ms()-snapshot['utcMs']<=5000):return
     self.awaiting_instance=False;self._accept(snapshot);self.signature=digest
    self.error=None
  except FileNotFoundError:
   with self.lock:
    if ('root' in locals() and self.root!=root) or discovering and self.cfg['BridgeDirectory']:return
    self.error='Bridge-Pfad oder Snapshot fehlt: '+str(self.root)+'. Konfiguration und aktive Serverinstanz prüfen.'
  except Exception as exc:
   with self.lock:
    if ('root' in locals() and self.root!=root) or discovering and self.cfg['BridgeDirectory']:return
    self.error='Bridge-Verifikation fehlgeschlagen ('+type(exc).__name__+'): '+redact_text(str(exc))
 def _accept(self,s):
  previous=self.data
  if previous and previous['instance']!=s['instance']:
   self.logs.clear();self.seen_logs.clear();self.seen_order.clear();self.player_terrain.clear();self.playable_state=None
   for series in self.metrics.values():series.clear()
  self.data=s
  active_ids={p['entityId'] for p in s['players']}
  self.player_terrain={k:v for k,v in self.player_terrain.items() if k in active_ids}
  for row in s['logs']:
   ident=(s['instance'],row['id'])
   if ident in self.seen_logs:continue
   self.seen_logs.add(ident);self.seen_order.append(ident)
   while len(self.seen_order)>4096:self.seen_logs.discard(self.seen_order.popleft())
   outside=re.search(r'COHERENT_PLAYER_OUTSIDE entity=(\d+)',row['message'])
   if outside:self.player_terrain.pop(int(outside[1]),None)
   biome=re.search(r'COHERENT_PLAYER_BIOME entity=(\d+) biome=(Forest|Desert|Snow|Burnt|Wasteland) surface=([A-Za-z0-9_]+) landscape=([A-Za-z]+)',row['message'])
   if biome and int(biome[1]) in active_ids:self.player_terrain[int(biome[1])]={'biome':biome[2],'surface':biome[3],'landscape':biome[4],'utcMs':row['utcMs']}
   state=re.search(r'PLAYABLE_(?:STATE|METRIC).*?state=(Unknown|Planned|Preparing|Ready|Playable|Releasing)\b',row['message'])
   if state:self.playable_state={'state':state[1],'utcMs':row['utcMs']}
   safe=row.copy();safe['message']=redact_text(safe['message']);self.logs.append(safe)
   for name,value in METRIC.findall(row['message']):self.metrics[name].append((row['utcMs'],float(value)))
  if s['utcMs']-self.last_system_sample>=2000:
   for name in ('nativeChunks','cpuPercent','ramBytes'):
    value=s.get(name)
    if isinstance(value,(int,float)) and not isinstance(value,bool) and math.isfinite(value):self.metrics[name].append((s['utcMs'],value))
   self.last_system_sample=s['utcMs']
  cutoff=now_ms()-self.cfg['MetricsHistorySeconds']*1000
  for series in self.metrics.values():
   while series and series[0][0]<cutoff:series.popleft()
 def online(self):
  return bool(self.data and not self.error and self.data['online'] and -2000<=now_ms()-self.data['utcMs']<=5000)
 def status(self):
  with self.lock:
   s=self.data;online=self.online()
   if not s:return {'online':False,'stale':True,'reason':self.error,'simulation':self.cfg.get('DemoMode',False),'data':None,'health':{'state':'Unknown','reason':'no-data'},'metrics':{},'capabilities':{'set_permission':True,'kick':True,'ban':False,'unban':False,'teleport':False}}
   data={k:v for k,v in s.items() if k not in ('players','admins','regions','chunks','logs')}
   data.update(playerCount=sum(bool(p.get('connected')) for p in s['players']),logicalRegionCount=len(s['regions']),activeRegions=sum(r['state']=='Active' for r in s['regions']),preparedRegions=sum(r['prepared'] for r in s['regions']),inactiveRegions=sum(r['state']=='Inactive' for r in s['regions']))
   # Derived only from the signed native snapshot; absence is not evidence of zero persisted chunks.
   size=s.get('bootstrapSize');outer=None
   if isinstance(size,int) and size>0 and size%32==0:
    half=size//32
    outer=[p for p in s['chunks'] if not (-half<=int(p['x'])<half and -half<=int(p['z'])<half)]
   data['observedOutsideBootstrapChunks']=len(outer) if outer is not None else None
   data['outsideChunkCountIsLowerBound']=bool(s.get('chunkMapTruncated'))
   data['playableExpansionVerified']=False
   data['playableCorridorState']=self.playable_state['state'] if self.playable_state and online and now_ms()-self.playable_state['utcMs']<5000 else None
   data['playersOutsideBootstrap']=sum(1 for p in s['players'] if p.get('connected') and isinstance(p.get('globalX'),str) and isinstance(p.get('globalZ'),str) and isinstance(size,int) and not (-size//2<=int(p['globalX'])<size//2 and -size//2<=int(p['globalZ'])<size//2)) if isinstance(size,int) else None
   metrics={}
   for name,series in self.metrics.items():
    values=[p[1] for p in series];ordered=sorted(values)
    metrics[name]={'current':values[-1] if values else None,'average':sum(values)/len(values) if values else None,'p95':ordered[math.ceil(.95*len(ordered))-1] if ordered else None,'maximum':ordered[-1] if ordered else None,'samples':len(values),'history':list(series)}
    if name=='nativeChunksProduced':metrics[name]['observedRatePerSecond']=(sum(values[1:])*1000/(series[-1][0]-series[0][0])) if len(values)>1 and series[-1][0]>series[0][0] else None
   # A process that answers is not healthy by itself, and the last known state of a silent one is not its present state.
   health=s.get('health') or {'state':'NotReported','reason':'server-without-health-report'}
   if not online:health=health|{'state':'Unknown','reason':'server-offline' if not s['online'] else 'no-current-snapshot'}
   data['health']=health
   return {'online':online,'stale':not online,'health':health,'reason':self.error if self.error else None if online else ('Server hat regulär Offline gemeldet.' if not s['online'] else 'Bridge-Heartbeat abgelaufen: Snapshot ist veraltet; aktive Instanz und BridgeDirectory prüfen.'),'bridgeDirectory':str(self.root) if self.root else None,'simulation':bool(s.get('simulation')),'data':data,'metrics':metrics,'generation':{k:metrics.get(k,{}).get('current') for k in ('terrainActiveJobs','terrainGeneratedChunks','terrainTouchedRegions','terrainErrors','terrainCacheHits','terrainCacheMisses','lodCacheTiles')},'capabilities':{'set_permission':True,'kick':True,'ban':False,'unban':False,'teleport':False}}
 def players(self):
  with self.lock:return {'online':self.online(),'players':[p|{'terrain':self.player_terrain.get(p['entityId']) if now_ms()-self.player_terrain.get(p['entityId'],{}).get('utcMs',0)<=5000 else None} for p in self.data['players']] if self.data else [],'admins':self.data['admins'] if self.data else []}
 def world(self):
  with self.lock:return {'online':self.online(),'regions':self.data['regions'] if self.data else [],'chunks':self.data['chunks'] if self.data else [],'chunkMapTruncated':bool(self.data and self.data.get('chunkMapTruncated'))}
 def log_rows(self):
  with self.lock:return list(self.logs)
 def submit(self,request):
  allowed={'action','target','entityId','permissionLevel','confirmed','acknowledgeLastAdmin','seasonsEnabled','seasonDays','seasonRevision',*FARM_FIELDS,*CLIMATE_FIELDS,*MOON_FIELDS,*WATER_FIELDS,*WEATHER_FIELDS}
  if type(request) is not dict or set(request)-allowed:raise Problem(400,'Unbekannte Aktionsfelder.')
  action=request.get('action');target=request.get('target')
  if action not in ('set_permission','kick','recover_quarantine','season_configure','season_reset','season_resync','farm_configure','climate_configure','moon_configure','water_configure',*WEATHER_ACTIONS):raise Problem(400,'Diese Aktion wird noch nicht unterstützt.')
  if action=='recover_quarantine' and (target!='IWE_quarantine' or request.get('entityId') is not None):raise Problem(400,'Ungültiges Ziel für die Quarantäne-Freigabe.')
  season={k:request[k] for k in ('seasonsEnabled','seasonDays','seasonRevision') if request.get(k) is not None};expected={'season_configure':{'seasonsEnabled','seasonDays','seasonRevision'},'season_reset':{'seasonRevision'},'season_resync':{'seasonRevision'}}.get(action,set())
  if set(season)!=expected:raise Problem(400,'Unpassende Jahreszeiten-Felder.')
  if expected and (target!='IWE_seasons' or request.get('entityId') is not None or type(season['seasonRevision']) is not int or season['seasonRevision']<0):raise Problem(400,'Ungültiges Ziel für die Jahreszeiten.')
  if action=='season_configure' and (type(season['seasonsEnabled']) is not bool or type(season['seasonDays']) is not int or not 4<=season['seasonDays']<=1000):raise Problem(400,'Der Zyklus muss 4 bis 1000 Tage haben.')
  farm={k:request[k] for k in FARM_FIELDS if request.get(k) is not None}
  if set(farm)!=(set(FARM_FIELDS) if action=='farm_configure' else set()):raise Problem(400,'Unpassende Anbau-Felder.')
  if farm and (target!='IWE_farming' or request.get('entityId') is not None or any(type(farm[k]) is not bool for k in FARM_FIELDS[:4]) or type(farm['farmRevision']) is not int or farm['farmRevision']<0):raise Problem(400,'Ungültige Anbauregeln.')
  if farm and (type(farm['farmSpeed']) is not int or not 25<=farm['farmSpeed']<=400):raise Problem(400,'Die Wachstumsgeschwindigkeit muss 25 bis 400 Prozent sein.')
  climate={k:request[k] for k in CLIMATE_FIELDS if request.get(k) is not None}
  if set(climate)!=(set(CLIMATE_FIELDS) if action=='climate_configure' else set()):raise Problem(400,'Unpassende Klima-Felder.')
  if climate and (target!='IWE_climate' or request.get('entityId') is not None or any(type(climate[k]) is not bool for k in CLIMATE_FIELDS[:3]) or type(climate['climateRevision']) is not int or climate['climateRevision']<0):raise Problem(400,'Ungültige Klimaregeln.')
  water={k:request[k] for k in WATER_FIELDS if request.get(k) is not None}
  if set(water)!=(set(WATER_FIELDS) if action=='water_configure' else set()):raise Problem(400,'Unpassende Bewässerungs-Felder.')
  if water:
   if target!='IWE_water' or request.get('entityId') is not None or any(type(water[k]) is not bool for k in WATER_FIELDS[:2]) or type(water['waterRevision']) is not int or water['waterRevision']<0:raise Problem(400,'Ungültige Bewässerungsregeln.')
   if type(water['waterUse']) is not int or not 10<=water['waterUse']<=500:raise Problem(400,'Der Wasserverbrauch muss 10 bis 500 Prozent sein.')
   if not real(water['waterRain'],.1,50):raise Problem(400,'Die wirksame Regenmenge muss 0,1 bis 50 mm sein.')
  weather={k:request[k] for k in WEATHER_FIELDS if request.get(k) is not None}
  if set(weather)!=WEATHER_ACTIONS.get(action,set()):raise Problem(400,'Unpassende Wetter-Felder.')
  if weather:
   if target!='IWE_weather' or request.get('entityId') is not None or weather['weatherEvent'] not in WEATHER_EVENTS:raise Problem(400,'Unbekanntes Wetterereignis.')
   if action=='weather_start' and (type(weather['weatherHours']) is not int or not 0<=weather['weatherHours']<=720):raise Problem(400,'Die Dauer muss 1 bis 720 Stunden sein, oder 0 für eine zufällige.')
   if action=='weather_configure':
    wrong=weather_problem({k:weather[weather_name(k)] for k in WEATHER_RULE})
    if wrong:raise Problem(400,wrong)
    if type(weather['weatherRevision']) is not int or weather['weatherRevision']<0:raise Problem(400,'Ungültiger Stand des Wetterplans.')
  moon={k:request[k] for k in MOON_FIELDS if request.get(k) is not None}
  if set(moon)!=(set(MOON_FIELDS) if action=='moon_configure' else set()):raise Problem(400,'Unpassende Blutmond-Felder.')
  if moon:
   if target!='IWE_moon' or request.get('entityId') is not None or type(moon['moonRevision']) is not int or moon['moonRevision']<0:raise Problem(400,'Ungültiges Ziel für den Blutmond-Plan.')
   wrong=moon_problem(*(moon[k] for k in MOON_FIELDS[:5]))
   if wrong:raise Problem(400,wrong)
  if not isinstance(target,str) or not PLATFORM.fullmatch(target):raise Problem(400,'Ungültige kanonische Plattform-ID.')
  entity=request.get('entityId')
  if entity is not None and (type(entity) is not int or not 0<=entity<=2147483647):raise Problem(400,'Ungültige Entity-ID.')
  if request.get('confirmed') is not True:raise Problem(400,'Die Aktion muss ausdrücklich bestätigt werden.')
  if type(request.get('acknowledgeLastAdmin',False)) is not bool:raise Problem(400,'Ungültige Bestätigung.')
  level=request.get('permissionLevel')
  if action=='set_permission' and (type(level) is not int or not 0<=level<=1000):raise Problem(400,'Berechtigungslevel muss zwischen 0 und 1000 liegen.')
  if action=='kick' and entity is None:raise Problem(400,'Kick erfordert eine verbundene Entity-ID.')
  with self.lock:
   if self.cfg.get('DemoMode') or (self.data and self.data.get('simulation')):raise Problem(409,'Demo-Modus führt keine Serveraktionen aus.')
   if not self.online() or self.data.get('phase')!='world_ready':raise Problem(409,'Server ist offline oder die Welt ist noch nicht bereit.')
   if expected and not self.data.get('seasons'):raise Problem(409,'Der laufende Server hat kein Jahreszeiten-Modul.')
   if expected and self.data['seasons']['revision']!=season['seasonRevision']:raise Problem(409,'Die Jahreszeiten wurden inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if farm and not (self.data.get('farming') or {}).get('connected'):raise Problem(409,'Der laufende Server hat keinen saisonalen Anbau.')
   if farm and self.data['farming']['revision']!=farm['farmRevision']:raise Problem(409,'Die Anbauregeln wurden inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if climate and not (self.data.get('climate') or {}).get('connected'):raise Problem(409,'Der laufende Server hat kein Raumklima.')
   if climate and self.data['climate']['revision']!=climate['climateRevision']:raise Problem(409,'Die Klimaregeln wurden inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if water and not self.data.get('water'):raise Problem(409,'Der laufende Server hat keine Bewässerung.')
   if water and self.data['water']['revision']!=water['waterRevision']:raise Problem(409,'Die Anbauregeln wurden inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if weather and not self.data.get('weather'):raise Problem(409,'Der laufende Server hat kein Extremwetter.')
   if action=='weather_configure' and self.data['weather']['revision']!=weather['weatherRevision']:raise Problem(409,'Der Wetterplan wurde inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if moon and not self.data.get('moon'):raise Problem(409,'Der laufende Server hat keinen Blutmond-Planer.')
   if moon and self.data['moon']['revision']!=moon['moonRevision']:raise Problem(409,'Der Blutmond-Plan wurde inzwischen geändert. Anzeige prüfen und erneut speichern.')
   if entity is not None and not any(p['entityId']==entity and target in (p.get('platformId'),p.get('crossplatformId')) and p.get('connected') for p in self.data['players']):raise Problem(409,'Spieler ist nicht mehr verbunden. Liste aktualisieren.')
   self._prune_commands()
   if sum(c['result'] is None for c in self.commands.values())>=32:raise Problem(429,'Befehlswarteschlange ist voll.')
   ident=uuid.uuid4().hex;stamp=now_ms();command={'id':ident,'instance':self.data['instance'],'issuedUtcMs':stamp,'expiresUtcMs':stamp+15000,'actor':'admin','action':action,'target':target,'entityId':entity,'permissionLevel':level,'confirmed':True,'acknowledgeLastAdmin':request.get('acknowledgeLastAdmin',False)}|season|farm|climate|water|weather|moon
   self.audit.add(action,'queued',target,ident)
   atomic_write(self.root/('request-'+ident+'.json'),sign(command,self.key));self.commands[ident]={'command':command,'result':None}
   return {'id':ident,'status':'queued'}
 def _prune_commands(self):
  for ident,item in list(self.commands.items()):
   if item['result'] is None and item['command']['expiresUtcMs']<now_ms()-5000:
    item['result']={'id':ident,'status':'unconfirmed','success':False,'message':'Keine bestätigte Ausführung. Serverstatus und effektive Rechte prüfen; nicht automatisch wiederholen.'}
    self.audit.add(item['command']['action'],'unconfirmed',item['command']['target'],ident)
  while len(self.commands)>128:self.commands.popitem(last=False)
 def result(self,ident):
  if not ID.fullmatch(ident):raise Problem(400,'Ungültige Befehls-ID.')
  with self.lock:
   self._prune_commands();item=self.commands.get(ident)
   if item is None:raise Problem(404,'Befehl ist unbekannt oder abgelaufen.')
   path=self.root/('result-'+ident+'.json')
   if item['result'] is None and path.exists():
    try:
     result=verify(private_read(path),self.key)
     if result.get('id')!=ident or result.get('instance')!=item['command']['instance']:raise ValueError('Stale result')
     item['result']=result;self.audit.add(item['command']['action'],result.get('status','unknown'),item['command']['target'],ident);path.unlink()
    except (ValueError,OSError):raise Problem(502,'Ungültige Serverantwort; aktuellen Status prüfen.')
   return item['result'] or {'id':ident,'status':'pending'}

def redact_text(text):
 text=str(text)
 pattern=r"(?i)((?:password|passwd|token|secret|api[_-]?key|ticket)\s*[\"']?\s*[:=]\s*)(?:\"[^\"\r\n]*\"|'[^'\r\n]*'|[^\s,;}]+)"
 text=re.sub(pattern,lambda m:m.group(1)+'[redacted]',text)
 text=re.sub(r'(?i)(authorization\s*["\']?\s*[:=]\s*)(?:"[^"\r\n]*"|\'[^\'\r\n]*\'|(?:bearer\s+)?[^\s,]+)',lambda m:m.group(1)+'[redacted]',text)
 return re.sub(r'eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+','[redacted-jwt]',text)
def diagnostic_export(bridge):
 value={'status':bridge.status(),'logs':bridge.log_rows(),'notes':['IWE diagnostics only; no raw authentication logs.','Positions/metrics are sampled. Native streaming remains owned by 7DTD.']}
 # No player names, platform IDs, passwords, cookies, transport keys or raw command bodies are included.
 def clean(item):
  if isinstance(item,str):return re.sub(r'(?:Steam|EOS)_[A-Za-z0-9:.-]+','[platform-id]',redact_text(item))
  if isinstance(item,list):return [clean(v) for v in item]
  if isinstance(item,dict):return {k:('[redacted]' if re.search(r'(?i)password|secret|token|cookie|authorization|shared.key',k) else clean(v)) for k,v in item.items()}
  return item
 return clean(value)

def demo_snapshot():
 players=[];regions=[]
 for i,(x,z) in enumerate([(829,1403),(1601,1500),(9007199254741999,-9007199254741999)]):
  players.append({'name':['Mara','Jonas','Int64-Test'][i],'platformId':'Steam_7656119800000000'+str(i),'crossplatformId':None,'entityId':171+i,'clientNumber':i+1,'connected':True,'connectionState':'simulated','joinedUtcMs':now_ms()-120000,'ping':24+i*11,'x':str(x),'y':'89','z':str(z),'globalX':str(x),'globalZ':str(z),'regionX':str(x//512),'regionZ':str(z//512),'chunkX':str(x//16),'chunkZ':str(z//16),'localUnityPosition':None,'permissionLevel':0 if i==0 else 1000,'isAdmin':i==0})
  regions.append({'x':str(x//512),'z':str(z//512),'state':'Active','references':1,'nativeChunks':100 if i<2 else 0,'players':1,'generated':True,'prepared':True,'saved':True,'unloading':False,'dataKind':'logical-fixture'})
 return {'regionSize':512,'chunkSize':16,'schema':1,'instance':'d'*32,'utcMs':now_ms(),'online':True,'phase':'world_ready','simulation':True,'pid':0,'serverName':'IWE Demo · keine Serververbindung','world':'Simulierte Testregionen','seed':'42','gameVersion':'3.4.0 b9 (simuliert)','iweVersion':'0.1.0','uptimeSeconds':5421,'cpuPercent':7.2,'ramBytes':2_420_000_000,'managedBytes':180_000_000,'gcCollections':[20,3,1],'tickRate':None,'maxPlayers':8,'players':players,'admins':[{'name':'Mara','platformId':players[0]['platformId'],'directLevel':0}],'regions':regions,'chunks':[{'x':str(x),'z':str(z)} for x in range(48,65) for z in range(80,97)],'nativeChunks':289,'observedAdded':17,'observedRemoved':17,'chunksUtcMs':now_ms(),'chunkMapTruncated':False,'pendingLoads':0,'pendingUnloads':0,'references':3,'backgroundState':'idle','persistenceState':'ready','lastSaveUtcMs':now_ms()-10000,'failedOperations':0,'logs':[{'id':str(int(time.time()/2)),'utcMs':now_ms(),'level':'INFO','component':'DEMO','message':'SIMULATION captureMs=0.42 nativeScanMs=0.19 reconcileMs=1.2'}]}
