"""Bounded administrative world jobs; the C# planner is the sole preview source."""
from __future__ import annotations
import signal,sys
import collections,concurrent.futures,hashlib,json,os,pathlib,re,secrets,socket,subprocess,threading,time,uuid
from managed_runtime import pin_runtime,runtime_source
from core import Problem,atomic_write,private_dir
REPO=pathlib.Path(__file__).resolve().parents[1]
NAME=re.compile(r'^[A-Za-z0-9][A-Za-z0-9 _-]{2,47}$')
def tail_text(path,limit=65536):
 try:
  with pathlib.Path(path).open('rb') as stream:
   stream.seek(0,2);stream.seek(max(0,stream.tell()-limit));return stream.read(limit).decode('utf-8','replace')
 except OSError:return ''
def native_creation_error(text):
 causes=[line.strip() for line in text.splitlines() if any(value in line for value in ('Exception:', ' EXC ', 'World creation build mismatch:', 'WORLD_START_FAILED', 'Failed initializing ModAPI', 'Patch token/signature not reviewed', 'safety budget', 'TimeoutExpired', 'Permission denied', 'No space left on device'))]
 return 'Native creation failed: '+(' | '.join(dict.fromkeys(causes))[:3000] or 'No exception captured; see the retained creation log.')
def creation_progress(text,native=''):
 progress=re.findall(r'IWE_BOOTSTRAP_PROGRESS percent=(\d+)',text)
 if 'SESSION_READY' in native:return 92,'Native Sitzung bereit; Client-Paar wird vorbereitet'
 if native:return 85,'Native Serverinitialisierung'
 if 'IWE_BOOTSTRAP_RASTERS_READY' in text:return 70,'Raster fertig; unabhängige Quell- und Profilprüfung'
 if progress:return 5+min(65,int(progress[-1])*65//100),'Terrain-Bootstrap: '+progress[-1]+' %'
 return 1,'Laufzeit und Generator werden geprüft; regionale Erstplanung'
def creation_pid(request):
 # Recover only this exact fixed worker; never trust a bare persisted PID.
 expected=str(REPO/'tools/create-managed-world.py').encode();request=str(request).encode()
 for entry in pathlib.Path('/proc').iterdir():
  if not entry.name.isdigit():continue
  try:
   args=(entry/'cmdline').read_bytes().split(b'\0')
   if expected in args and request in args:return int(entry.name)
  except OSError:pass
 return None
class Worlds:
 def __init__(self,cfg,bridge,audit):
  self.cfg,self.bridge,self.audit=cfg,bridge,audit;self.root=private_dir(cfg.get('WorldStateDirectory',str(REPO/'artifacts/dashboard/worlds')))
  self.lock=threading.RLock();self.trader_lock=threading.Lock();self.trader_cache=None;self.preview_pool=concurrent.futures.ThreadPoolExecutor(2);self.create_pool=concurrent.futures.ThreadPoolExecutor(1);self.cache=collections.OrderedDict();self.jobs={};self.hits=self.misses=0;self.process=None;self.creation_times=collections.deque();self.schema_cache=None;self.list_cache=None;self.list_at=0
  from lifecycle import Lifecycle
  self.lifecycle=Lifecycle(self)
  from equipment import Equipment
  self.equipment=Equipment(self)
  for file in sorted(self.root.glob('job-*.json'),key=lambda p:p.stat().st_mtime,reverse=True)[:128]:
   try:
    job=json.loads(file.read_text());
    if job['state'] not in ('Ready','Failed','Cancelled'):
     pid=creation_pid(self.root/('request-'+job['id']+'.json'))
     if pid is not None:self.create_pool.submit(self.create_worker,job,pid)
     else:job.update(state='Failed',error=native_creation_error(tail_text(self.root/('creation-'+job['id']+'.log'))+'\n'+tail_text(REPO/'artifacts/integration'/('managed-'+job['id']+'-server')/'logs/bootstrap-first.log'))+' Dashboard interrupted; isolated output retained.');self.save_job(job)
    self.jobs[job['id']]=job
   # One damaged record must not keep the dashboard from starting. The file stays for inspection.
   except (ValueError,KeyError,TypeError,AttributeError,OSError):continue
 def tool(self,payload,timeout=30,job=None):
  exe=REPO/'artifacts/IWE.WorldManager.exe'
  if not exe.is_file():raise Problem(503,'World manager not built. Run tools/build-world-bootstrap.sh and tools/build-world-manager.sh.')
  process=subprocess.Popen(['mono',str(exe)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,cwd=REPO)
  if job is not None:job['_previewProcess']=process
  try:
   output,error=process.communicate(json.dumps(payload),timeout=timeout)
  except subprocess.TimeoutExpired:
   process.kill();process.communicate();raise Problem(503,'Preview exceeded its bounded time budget; reduce zoom.')
  finally:
   if job is not None:job.pop('_previewProcess',None)
  if process.returncode:raise Problem(400,'Planner rejected the configuration: '+error.strip()[:200])
  return json.loads(output)
 def public_schema(self):
  traders=self.trader_catalogue();return dict(self.schema(),traders={'available':'text' in traders,'count':traders.get('count',0),'reason':traders.get('error','')})
 def schema(self):
  if self.schema_cache is None:self.schema_cache=self.tool({'op':'schema'})
  return self.schema_cache
 def draft(self,body):
  if set(body)-{'name','seed','options','sizes','shape','x','z','level','bootstrapSize','traders'}:raise Problem(400,'Unknown world setting.')
  seed=body.get('seed');
  if not isinstance(seed,str) or not re.fullmatch(r'-?(0|[1-9][0-9]{0,9})',seed) or not -2147483648<=int(seed)<=2147483647:raise Problem(400,'Seed must be a signed 32-bit decimal string.')
  options=body.get('options',{});schema={s['key']:s for s in self.schema()['schema']}
  if not isinstance(options,dict) or set(options)-set(schema):raise Problem(400,'Unknown generation option.')
  for k,v in options.items():
   if type(v) is not int or not schema[k]['min']<=v<=schema[k]['max']:raise Problem(400,'Invalid '+k)
  shape=body.get('shape','balanced-v2');sizes=body.get('sizes','20,30,25,20,5')
  if shape not in ('balanced-v2','highlands-v2','natural-v1') or not isinstance(sizes,str) or not re.fullmatch(r'\d{1,3}(,\d{1,3}){4}',sizes) or sum(map(int,sizes.split(',')))!=100:raise Problem(400,'Invalid landscape or settlement weights.')
  bootstrap=body.get("bootstrapSize",1024)
  if type(bootstrap) is not int or bootstrap not in (1024,2048,4096):raise Problem(400,"Unsupported bootstrap size.")
  complete={k:s['value'] for k,s in schema.items()};complete.update(options)
  draft=dict(bootstrapSize=bootstrap,seed=seed,options=','.join(k+':'+str(v) for k,v in sorted(complete.items())),shape=shape,sizes=sizes)
  # Absent or null: a world without planned traders, exactly as before.
  traders=body.get('traders')
  if traders is not None:
   if not isinstance(traders,dict) or set(traders)!={'density','starter','quests'} or traders['density'] not in ('few','normal','many') or any(type(traders[k]) is not bool for k in ('starter','quests')):raise Problem(400,'Invalid trader settings.')
   catalogue=self.trader_catalogue()
   if catalogue.get('error'):raise Problem(400,'Händler nicht verfügbar: '+catalogue['error'])
   draft.update(traders='%s;starter=%d;quests=%d'%(traders['density'],traders['starter'],traders['quests']),traderCatalogue=catalogue['text'])
  return draft
 def trader_catalogue(self):
  """Trader places of the installed game. Read once; a failure is tried again after a minute."""
  with self.trader_lock:
   known=self.trader_cache
   if known and ('text' in known or time.monotonic()-known['at']<60):return known
   output=self.root/'trader-catalogue.txt';output.unlink(missing_ok=True)
   command='if [[ -f config/local.env ]]; then source config/local.env; fi\nexec python3 tools/trader_catalogue.py "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$1"'
   try:
    run=subprocess.run(['bash','-c',command,'iwe-traders',str(output)],cwd=REPO,capture_output=True,text=True,timeout=120)
    value={'text':output.read_text(),'count':len(output.read_text().splitlines())-1} if run.returncode==0 else {'error':(run.stderr.strip().splitlines() or ['Katalog konnte nicht gelesen werden'])[-1][:300]}
   except (OSError,subprocess.TimeoutExpired) as e:value={'error':type(e).__name__}
   self.trader_cache=dict(value,at=time.monotonic());return self.trader_cache
 def preview(self,body):
  layers=body.get("layers",{})
  if not isinstance(layers,dict) or set(layers)-{"biomes","elevation","shading","roads","cities","pois","wilderness","grid","rivers","bridges","traders","quests","landmarks"} or any(type(v) is not bool for v in layers.values()):raise Problem(400,"Invalid preview layers.")
  draft=self.draft({k:v for k,v in body.items() if k!="layers"})
  draft["wilderness"]=layers.get("wilderness",False);draft["quests"]=layers.get("quests",False)
  for key in ('x','z'):
   value=body.get(key,'0')
   if not isinstance(value,str) or not re.fullmatch(r'-?(0|[1-9][0-9]{0,18})',value) or not -2**63<=int(value)<=2**63-1:raise Problem(400,'Exact Int64 preview tile coordinate required.')
   draft[key]=value
  level=body.get('level',3)
  if type(level) is not int or not 0<=level<=7:raise Problem(400,'Preview zoom is 0..7.')
  draft.update(op='preview',level=level);key=hashlib.sha256(json.dumps({'renderer':'world-preview-v4-regions','generator':self.schema()['generation'],'natural':self.schema().get('naturalGeneration'),'terrain':self.schema()['terrain'],'catalog':self.schema()['catalog'],'draft':draft},sort_keys=True).encode()).hexdigest()
  with self.lock:
   if key in self.cache:self.hits+=1;value=self.cache.pop(key);self.cache[key]=value;return {'state':'Ready','data':value,'cacheHit':True}
   for job in self.jobs.values():
    if job.get('key')==key and job['state'] in ('Queued','Generating'):return {'id':job['id'],'state':job['state']}
   if sum(j['state'] in ('Queued','Generating') and j['kind']=='preview' for j in self.jobs.values())>=8:raise Problem(429,'Preview queue is full.')
   self.misses+=1;job=self.new_job('preview');job['key']=key;self.preview_pool.submit(self.preview_worker,job,draft);return {'id':job['id'],'state':'Queued'}
 def preview_worker(self,job,draft):
  try:
   with self.lock:
    if job['state']=='Cancelled':return
    job['state']='Generating'
   value=self.tool(draft,job=job)
   with self.lock:
    if job['state']=='Cancelled':return
    self.cache[job['key']]=value
    while len(self.cache)>64:self.cache.popitem(last=False)
    job.update(state='Ready',data=value)
  except Problem as e:
   if job['state']!='Cancelled':job.update(state='Failed',error=e.message)
  # The pool would keep any other error to itself and the job would look busy for ever.
  except Exception as e:
   if job['state']!='Cancelled':job.update(state='Failed',error='Vorschau fehlgeschlagen: '+type(e).__name__)
   raise
 def new_job(self,kind):
  if len(self.jobs)>=128:
   for key in list(self.jobs):
    if self.jobs[key]['state'] in ('Ready','Failed','Cancelled'):
     self.jobs.pop(key);break
  # Completed preview responses are bounded separately from the tile cache.
  for key in list(self.jobs):
   if len(self.jobs)<128:break
   if self.jobs[key]['kind']=='preview' and self.jobs[key]['state'] in ('Ready','Failed','Cancelled'):self.jobs.pop(key)
  job={'id':uuid.uuid4().hex,'kind':kind,'state':'Queued','progress':0,'created':time.time()};self.jobs[job['id']]=job;return job
 def result(self,ident):
  with self.lock:
   if not isinstance(ident,str) or not re.fullmatch(r'[a-f0-9]{32}',ident) or ident not in self.jobs:raise Problem(404,'Unknown generation job.')
   return {k:v for k,v in self.jobs[ident].items() if not k.startswith('_')}
 def save_job(self,job):
  with self.lock:raw=json.dumps({k:v for k,v in job.items() if not k.startswith('_')}).encode()
  atomic_write(self.root/('job-'+job['id']+'.json'),raw)
 def create(self,body):
  # Not a setting of the generator: it is kept beside the profile and never part of its fingerprint.
  body=dict(body);mode=body.pop('equipment','modern');draft=self.draft(body);name=body.get('name')
  if not isinstance(name,str) or not NAME.fullmatch(name) or name!=name.strip():raise Problem(400,'Name: 3–48 letters, digits, spaces, hyphens or underscores.')
  self.equipment.validate_choice(mode,name)
  with self.lock:
   if any(j['kind']=='world' and j['state'] not in ('Ready','Failed','Cancelled') for j in self.jobs.values()):raise Problem(409,'A world creation job is already active.')
   now=time.monotonic()
   while self.creation_times and now-self.creation_times[0]>60:self.creation_times.popleft()
   if len(self.creation_times)>=4:raise Problem(429,'At most four creation attempts per minute are allowed.')
   if any(w['name'].casefold()==name.casefold() for w in self.list()['worlds']):raise Problem(409,'World name already exists.')
   # Native parsing and fingerprinting validate the exact same configuration again.
   validated=self.tool(dict(draft,op='validate'));self.creation_times.append(now);job=self.new_job('world');job.update(name=name,equipment=mode,configuration=draft,fingerprint=validated['fingerprint']);self.save_job(job);self.audit.add('world_create','queued');self.create_pool.submit(self.create_worker,job);return dict(job)
 def create_worker(self,job,resume_pid=None):
  ident=job['id'];request=self.root/('request-'+ident+'.json');log=self.root/('creation-'+ident+'.log');prefix='managed-'+ident
  try:
   if resume_pid is None:atomic_write(request,json.dumps(job['configuration']).encode())
   with self.lock:
    if job['state']=='Cancelled':return
    job.update(state='Generating',progress=1);self.save_job(job)
   process=None
   native=REPO/'artifacts/integration'/(prefix+'-server')/'logs/bootstrap-first.log'
   if resume_pid is None:
    with log.open('x') as output:
     process=subprocess.Popen(['python3',str(REPO/'tools/create-managed-world.py'),str(request),prefix],cwd=REPO,stdout=output,stderr=subprocess.STDOUT,start_new_session=True)
    pid=process.pid
   else:pid=resume_pid
   job['processId']=pid;self.save_job(job)
   while (process.poll() is None if process is not None else creation_pid(request)==pid):
    job['elapsedSeconds']=round(time.time()-job['created'],1)
    job['updated']=time.time()
    text=tail_text(log);native_text=tail_text(native)
    job['progress'],job['phase']=creation_progress(text,native_text)
    if 'Failed initializing ModAPI' in native_text or 'WORLD_START_FAILED' in native_text:job['diagnostic']=native_creation_error(native_text);job['phase']='Native Initialisierung fehlgeschlagen; Prozessabschluss wird erfasst'
    job['logBytes']=log.stat().st_size if log.exists() else 0
    if job['state']=='Cancelled' or job['elapsedSeconds']>1800:
     # Never signal the terminal's group when recovering a legacy orphan.
     if os.getpgid(pid)!=pid:raise RuntimeError('Legacy creation worker cannot be safely cancelled as a process group; output retained, PID '+str(pid))
     os.killpg(pid,signal.SIGTERM)
     deadline=time.monotonic()+20
     while creation_pid(request)==pid and time.monotonic()<deadline:time.sleep(.1)
     try:os.killpg(pid,signal.SIGKILL)
     except ProcessLookupError:pass
     if process is not None:process.wait(timeout=5)
     if job['state']=='Cancelled':self.save_job(job);return
     raise RuntimeError('World creation exceeded the 30-minute safety budget; isolated output retained.')
    # Progress only: a full disk must not declare a running creation as failed. The result itself is saved without this exception.
    try:self.save_job(job)
    except OSError:pass
    time.sleep(1)
   if job['state']=='Cancelled':self.save_job(job);return
   if process is not None and process.returncode:
    raise RuntimeError(native_creation_error(tail_text(native)+'\n'+tail_text(log)))
   # Exit zero is insufficient: require native readiness and a complete pair.
   result=native.with_name('bootstrap-first-result.json')
   evidence=json.loads(result.read_text()) if result.is_file() else {}
   if evidence.get('missing_markers') or evidence.get('iwe_errors') or evidence.get('interrupted') or evidence.get('exit_code')!=0:
    raise RuntimeError(native_creation_error(tail_text(native)+'\n'+tail_text(log)))
   proof=tail_text(native,2*1024*1024)
   if not all(marker in proof for marker in ('WORLD_MANAGER_INITIALIZED','SESSION_READY')):raise RuntimeError('Native initialization incomplete: WORLD_MANAGER_INITIALIZED / SESSION_READY missing.')
   with self.lock:
    if job['state']=='Cancelled':self.save_job(job);return
    job.update(state='Finalizing',progress=97);self.save_job(job)
   server=REPO/'artifacts/integration'/(prefix+'-server');client=REPO/'artifacts/integration'/(prefix+'-client')
   for root in (server,client):
    if not (root/'.iwe-world').is_file() or not (root/'.iwe-test-environment').is_file():raise RuntimeError('Incomplete native prepared pair.')
   source=pin_runtime(REPO,server,client)
   world_id=dict(l.split('=',1) for l in (server/'.iwe-world').read_text().splitlines() if '=' in l)['id'];self.equipment.fix((server,client),world_id,job.get('equipment','modern'),job['name'])
   metadata={'sourceRoot':str(source),'id':ident,'name':job['name'],'root':str(server),'clientRoot':str(client),'configuration':job['configuration'],'fingerprint':job['fingerprint'],'created':job['created'],'state':'Ready'}
   atomic_write(self.root/('world-'+ident+'.json'),json.dumps(metadata).encode());job.update(state='Ready',progress=100,worldId=ident);self.list_at=0;self.save_job(job);self.audit.add('world_create','ready')
  except Exception as error:job.pop('_process',None);job.update(state='Failed',error=str(error));self.save_job(job);self.audit.add('world_create','failed')
 def cancel(self,ident):
  with self.lock:
   job=self.result(ident)
   if job['state'] in ('Queued','Generating'):
    self.jobs[ident]['state']='Cancelled';self.audit.add('world_cancel','accepted')
    process=self.jobs[ident].get('_previewProcess')
    if process is not None and process.poll() is None:process.terminate()
   return self.result(ident)
 def selected(self):
  path=self.root/'selected.json'
  if not path.is_file():return None
  try:
   value=json.loads(path.read_text())
   if type(value) is not dict or not isinstance(value.get('id'),str):raise ValueError()
   return value
  except (OSError,ValueError):raise Problem(409,'Gespeicherte Weltauswahl ist beschädigt. Welt erneut auswählen; die Welt selbst ist nicht betroffen.')
 def list(self):
  with self.lock:
   if self.list_cache is not None and time.monotonic()-self.list_at<15:return self.list_cache
   found={};managed={}
   for file in self.root.glob('world-*.json'):
    try:
     value=json.loads(file.read_text());managed[pathlib.Path(value['root'])]=value
    except (ValueError,KeyError,TypeError,OSError):continue
   candidates=list(REPO.glob('artifacts/integration/*-server/.iwe-world'))+list(REPO.glob('artifacts/releases/client/*/source/artifacts/integration/*-server/.iwe-world'))
   for configured in self.cfg.get('WorldSearchRoots',[]):
    base=pathlib.Path(configured).resolve();candidates+=list(base.glob('*-server/.iwe-world'))
   active=self.bridge.root.parents[2] if self.bridge.root and len(self.bridge.root.parents)>2 else None
   if active and (active/'.iwe-world').is_file():candidates.append(active/'.iwe-world')
   schema=self.schema()
   for file in sorted(set(candidates))[:512]:
    try:
     if file.stat().st_size>4096:continue
     fields=dict(line.split('=',1) for line in file.read_text().splitlines()[1:] if '=' in line);root=file.parent
     clientRoot=root.with_name(root.name[:-7]+'-client');reasons=[]
     def read_fields(path):return dict(line.split('=',1) for line in path.read_text().splitlines() if '=' in line)
     def package(path):
      try:return json.loads(path.read_text()) if path.is_file() else {}
      except (ValueError,OSError):return {}
     advanced=read_fields(root/'.iwe-advanced-profile') if (root/'.iwe-advanced-profile').is_file() else {}
     coherent=read_fields(root/'.iwe-coherent-profile')
     configuration=None if 'options' not in coherent else {key:int(value) for key,value in (p.split(':') for p in coherent['options'].split(','))}
     serverPackage=package(root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json');clientPackage=package(clientRoot/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json')
     if not (clientRoot/'.iwe-world').is_file():reasons.append('Passender Client fehlt; Vorbereitung unvollständig')
     else:
      for name in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile'):
       if not (root/name).is_file() or not (clientRoot/name).is_file() or (root/name).read_bytes()!=(clientRoot/name).read_bytes():reasons.append('Client-/Server-Weltprofil unterscheidet sich');break
     if serverPackage.get('role')!='server' or clientPackage.get('role')!='client' or serverPackage.get('modBuild')!=clientPackage.get('modBuild'):reasons.append('Client-/Server-Build fehlt oder unterscheidet sich')
     for folder,role in ((root,'server'),(clientRoot,'client')):
      terrainPackage=package(folder/'runtime/Mods/ZZ_InfiniteWorldTerrain/IWE.Package.json')
      if terrainPackage.get('role')!=role or terrainPackage.get('modBuild')!=serverPackage.get('modBuild'):reasons.append('Terrain-/Core-Paket passt nicht: '+role)
     try:source=runtime_source(root)
     except (ValueError,KeyError,OSError) as error:reasons.append('Gepinnter Launcher ungültig: '+str(error));source=root.parents[2]
     identity=tail_text(source/'InfiniteWorld.Core/BuildIdentity.Generated.cs',32768)
     if ('Id="'+str(serverPackage.get('modBuild'))+'"') not in identity:reasons.append('Passender Launcher-Quellstand fehlt; Runtime nicht still aktualisiert')
     natural=coherent.get('shape')=='natural-v1';generation='NaturalGenerationId' if natural else 'AdvancedGenerationId'
     if (generation+'="'+advanced.get('implementation','missing')+'"') not in identity:reasons.append('Generatorimplementierung passt nicht zum Launcher')
     proofPath=root/'logs/bootstrap-first-result.json';proof=package(proofPath)
     ready=proof.get('exit_code')==0 and not proof.get('interrupted') and not proof.get('missing_markers') and not proof.get('iwe_errors')
     if not ready:reasons.append('Nativer Bootstrap nicht erfolgreich bestätigt')
     m=managed.get(root,{})
     latest=fields.get('implementation')==schema['terrain'] and advanced.get('implementation')==schema['naturalGeneration' if natural else 'generation'] and serverPackage.get('modBuild')==schema['build']
     world={'id':m.get('id',hashlib.sha256(str(root).encode()).hexdigest()[:32]),'name':m.get('name',root.name),'worldId':fields['id'],'seed':fields['seed'],'profile':fields['profile'],'created':fields['createdUtc'],'bootstrapSize':fields['size'],'generatorVersion':advanced.get('version'),'implementation':advanced.get('implementation'),'serverBuild':serverPackage.get('modBuild'),'clientBuild':clientPackage.get('modBuild'),'location':str(root),'clientLocation':str(clientRoot),'registered':bool(m),'latestCompatible':latest,'compatibilityReasons':list(dict.fromkeys(reasons)),'gameVersion':(serverPackage.get('profile') or {}).get('id','').removesuffix('-server') or None,'compatible':not reasons,'state':'Ready' if not reasons else 'Incompatible or incomplete','configuration':configuration,'landscape':coherent.get('shape'),'regionalSettings':advanced.get('regionalSettings'),'active':root==active and self.bridge.online(),'sizeOnDisk':None,'generatedRegions':None,'lastPlayed':None,'root':str(root),'clientRoot':str(clientRoot)}
     found[world['id']]=world
    except (ValueError,KeyError,OSError):continue
   try:selected=self.selected()
   except Problem:selected=None
   self.list_cache={'worlds':list(found.values())[:512],'selected':selected,'previewCacheTiles':len(self.cache),'previewCacheHits':self.hits,'previewCacheMisses':self.misses};self.list_at=time.monotonic();return self.list_cache
 def import_world(self,ident):
  # Import is metadata-only and accepts only a server-discovered candidate ID.
  self.list_at=0;world=next((w for w in self.list()['worlds'] if w['id']==ident),None)
  if world is None:raise Problem(404,'Unknown discovered world.')
  if not world['compatible']:raise Problem(409,'Cannot register incomplete/incompatible world: '+'; '.join(world['compatibilityReasons']))
  if not world['registered']:
   metadata={'id':world['id'],'name':world['name'],'root':world['root'],'clientRoot':world['clientRoot'],'created':world['created'],'state':'Ready','imported':True}
   atomic_write(self.root/('world-'+ident+'.json'),json.dumps(metadata).encode());self.list_at=0;self.audit.add('world_import','registered_metadata_only')
  return {'id':ident,'state':'Registered','filesMoved':False}
 def select(self,ident):
  if self.lifecycle.lock.locked():raise Problem(409,'Serveraktion läuft; Weltauswahl ist vorübergehend gesperrt.')
  self.list_at=0;world=next((w for w in self.list()['worlds'] if w['id']==ident),None)
  if world is None:raise Problem(404,'Unknown world.')
  if not world['compatible']:raise Problem(409,'Runtime pair is incompatible or incomplete: '+'; '.join(world['compatibilityReasons']))
  selection={'id':ident,'name':world['name'],'root':world['root'],'clientRoot':world['clientRoot'],'restartRequired':True};atomic_write(self.root/'selected.json',json.dumps(selection).encode());self.list_at=0;self.audit.add('world_select','pending_restart');return selection
 def start(self):
  if not self.lifecycle.lock.acquire(False):raise Problem(409,'Eine Serveraktion läuft bereits; keine zweite gestartet.')
  try:
   if self.bridge.online() or self.process is not None and self.process.poll() is None:raise Problem(409,'A server is running; no second process started.')
   selection=self.selected()
   if selection is None:raise Problem(409,'Select a world first.')
   self.list_at=0;world=next((w for w in self.list()['worlds'] if w['id']==selection['id']),None)
   if world is None or not world['compatible']:raise Problem(409,'Selected runtime is incompatible.')
   return self._start_world(world)
  finally:self.lifecycle.lock.release()
 def restart_target(self,current):
  selected=self.selected()
  if selected is None:return dict(current)
  self.list_at=0
  target=next((w for w in self.list()['worlds'] if w['id']==selected['id']),None)
  if target is None or not target['compatible']:raise Problem(409,'Gewählte Zielwelt fehlt oder ist inkompatibel; aktive Welt wurde nicht gestoppt.')
  return dict(target)
 @staticmethod
 def may_start(root):
  from equipment import start_problem
  fields=dict(l.split('=',1) for l in (root/'.iwe-world').read_text().splitlines() if '=' in l);problem=start_problem(root,fields['id'])
  if problem:raise Problem(409,problem)
 def preflight_target(self,target):
  root=pathlib.Path(target['root']);self.may_start(root);source=runtime_source(root)
  fields=dict(line.split('=',1) for line in (root/'.iwe-world').read_text().splitlines() if '=' in line)
  _,_,cfg=self.lifecycle.config(root)
  if cfg.get('GameWorld')!=fields['name'] or cfg.get('GameName')!='IWE_'+fields['profile'][:16]:raise Problem(409,'GameWorld/GameName passen nicht zur Zielwelt.')
  env=os.environ.copy();env.update(IWE_WORLD_SERVER=str(root),IWE_WORLD_CLIENT=target['clientRoot'])
  log_path=self.root/('preflight-'+secrets.token_hex(8)+'.log')
  with log_path.open('w') as log:
   try:
    process=subprocess.Popen(['bash',str(source/'tools/run-iwe-world.sh'),'check'],cwd=source,env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
    process.wait(timeout=900)
   except subprocess.TimeoutExpired:
    os.killpg(process.pid,signal.SIGTERM)
    try:process.wait(timeout=10)
    except subprocess.TimeoutExpired:os.killpg(process.pid,signal.SIGKILL);process.wait()
    raise Problem(409,'Readonly-Zielweltprüfung überschreitet 900 Sekunden; aktive Welt bleibt erhalten. Log: '+log_path.name)
  if process.returncode:raise Problem(409,'Zielweltprüfung fehlgeschlagen; kein Ersatzstart. '+tail_text(log_path,3000))
  return cfg
 def _start_world(self,selection):
  with self.lock:
   if self.bridge.online() or self.process is not None and self.process.poll() is None:raise Problem(409,'A server is running; no second process started.')
   root=pathlib.Path(selection['root']);self.may_start(root);source=runtime_source(root)
   import xml.etree.ElementTree as ET
   port=int(next(n.get('value') for n in ET.parse(root/'runtime/serverconfig.xml').getroot() if n.get('name')=='ServerPort'))
   with socket.socket() as check:
    if check.connect_ex(('127.0.0.1',port))==0:raise Problem(409,'Server port '+str(port)+' is occupied; no server was stopped.')
   if not (source/'tools/run-iwe-world.sh').is_file():raise Problem(409,'Matching launcher is unavailable.')
   features='1' if any(line.startswith('features=') for line in (root/'.iwe-advanced-profile').read_text().splitlines()) else '0'
   env=os.environ.copy();env.update(IWE_WORLD_SERVER=str(root),IWE_WORLD_CLIENT=selection['clientRoot'],IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1',IWE_PLAYER_DIAGNOSTICS='1')
   sys.path.insert(0,str(REPO/'tools'))
   from client_graphics import isolate_test_components
   env=isolate_test_components(root,env)
   log_path=self.root/('server-'+secrets.token_hex(8)+'.log');log=log_path.open('w')
   self.bridge.rebind(root/'userdata/IWE/Admin');self.list_at=0
   try:self.process=subprocess.Popen([sys.executable,str(REPO/'tools/server_supervisor.py'),'--root',str(root),'--','bash',str(source/'tools/run-iwe-world.sh'),'server','live'],cwd=source,env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
   finally:log.close()
   self.bridge.refresh();self.audit.add('world_start','requested');return {'state':'Starting','name':selection['name'],'log':str(log_path)}
 def close(self):self.preview_pool.shutdown(wait=False,cancel_futures=True);self.create_pool.shutdown(wait=False,cancel_futures=True)
