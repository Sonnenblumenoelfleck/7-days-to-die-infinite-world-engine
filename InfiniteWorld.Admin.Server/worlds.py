"""Bounded administrative world jobs; the C# planner is the sole preview source."""
from __future__ import annotations
import collections,concurrent.futures,hashlib,json,os,pathlib,re,secrets,socket,subprocess,threading,time,uuid
from core import Problem,atomic_write,private_dir
REPO=pathlib.Path(__file__).resolve().parents[1]
NAME=re.compile(r'^[A-Za-z0-9][A-Za-z0-9 _-]{2,47}$')
def native_creation_error(text):
 causes=[line.strip() for line in text.splitlines() if 'Exception:' in line or ' EXC ' in line or 'World creation build mismatch:' in line or 'WORLD_START_FAILED' in line]
 return 'Native creation failed: '+(' | '.join(dict.fromkeys(causes))[:3000] or 'No exception captured; see the retained creation log.')
class Worlds:
 def __init__(self,cfg,bridge,audit):
  self.cfg,self.bridge,self.audit=cfg,bridge,audit;self.root=private_dir(cfg.get('WorldStateDirectory',str(REPO/'artifacts/dashboard/worlds')))
  self.lock=threading.RLock();self.preview_pool=concurrent.futures.ThreadPoolExecutor(2);self.create_pool=concurrent.futures.ThreadPoolExecutor(1);self.cache=collections.OrderedDict();self.jobs={};self.hits=self.misses=0;self.process=None;self.creation_times=collections.deque();self.schema_cache=None;self.list_cache=None;self.list_at=0
  for file in sorted(self.root.glob('job-*.json'),key=lambda p:p.stat().st_mtime,reverse=True)[:128]:
   try:
    job=json.loads(file.read_text());
    if job['state'] not in ('Ready','Failed','Cancelled'):job.update(state='Failed',error='Dashboard interrupted; incomplete isolated output preserved.')
    self.jobs[job['id']]=job
   except (ValueError,KeyError):continue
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
 def schema(self):
  if self.schema_cache is None:self.schema_cache=self.tool({'op':'schema'})
  return self.schema_cache
 def draft(self,body):
  if set(body)-{'name','seed','options','sizes','shape','x','z','level','bootstrapSize'}:raise Problem(400,'Unknown world setting.')
  seed=body.get('seed');
  if not isinstance(seed,str) or not re.fullmatch(r'-?(0|[1-9][0-9]{0,9})',seed) or not -2147483648<=int(seed)<=2147483647:raise Problem(400,'Seed must be a signed 32-bit decimal string.')
  options=body.get('options',{});schema={s['key']:s for s in self.schema()['schema']}
  if not isinstance(options,dict) or set(options)-set(schema):raise Problem(400,'Unknown generation option.')
  for k,v in options.items():
   if type(v) is not int or not schema[k]['min']<=v<=schema[k]['max']:raise Problem(400,'Invalid '+k)
  shape=body.get('shape','balanced-v2');sizes=body.get('sizes','20,30,25,20,5')
  if shape not in ('balanced-v2','highlands-v2') or not isinstance(sizes,str) or not re.fullmatch(r'\d{1,3}(,\d{1,3}){4}',sizes) or sum(map(int,sizes.split(',')))!=100:raise Problem(400,'Invalid landscape or settlement weights.')
  bootstrap=body.get("bootstrapSize",1024)
  if type(bootstrap) is not int or bootstrap not in (1024,2048,4096):raise Problem(400,"Unsupported bootstrap size.")
  complete={k:s['value'] for k,s in schema.items()};complete.update(options)
  return dict(bootstrapSize=bootstrap,seed=seed,options=','.join(k+':'+str(v) for k,v in sorted(complete.items())),shape=shape,sizes=sizes)
 def preview(self,body):
  draft=self.draft(body)
  for key in ('x','z'):
   value=body.get(key,'0')
   if not isinstance(value,str) or not re.fullmatch(r'-?(0|[1-9][0-9]{0,18})',value) or not -2**63<=int(value)<=2**63-1:raise Problem(400,'Exact Int64 preview tile coordinate required.')
   draft[key]=value
  level=body.get('level',3)
  if type(level) is not int or not 0<=level<=7:raise Problem(400,'Preview zoom is 0..7.')
  draft.update(op='preview',level=level);key=hashlib.sha256(json.dumps({'renderer':'world-preview-v1','generator':self.schema()['generation'],'terrain':self.schema()['terrain'],'catalog':self.schema()['catalog'],'draft':draft},sort_keys=True).encode()).hexdigest()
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
 def save_job(self,job):atomic_write(self.root/('job-'+job['id']+'.json'),json.dumps(job).encode())
 def create(self,body):
  draft=self.draft(body);name=body.get('name')
  if not isinstance(name,str) or not NAME.fullmatch(name) or name!=name.strip():raise Problem(400,'Name: 3–48 letters, digits, spaces, hyphens or underscores.')
  with self.lock:
   if any(j['kind']=='world' and j['state'] not in ('Ready','Failed','Cancelled') for j in self.jobs.values()):raise Problem(409,'A world creation job is already active.')
   now=time.monotonic()
   while self.creation_times and now-self.creation_times[0]>60:self.creation_times.popleft()
   if len(self.creation_times)>=4:raise Problem(429,'At most four creation attempts per minute are allowed.')
   if any(w['name'].casefold()==name.casefold() for w in self.list()['worlds']):raise Problem(409,'World name already exists.')
   # Native parsing and fingerprinting validate the exact same configuration again.
   validated=self.tool(dict(draft,op='validate'));self.creation_times.append(now);job=self.new_job('world');job.update(name=name,configuration=draft,fingerprint=validated['fingerprint']);self.save_job(job);self.audit.add('world_create','queued');self.create_pool.submit(self.create_worker,job);return dict(job)
 def create_worker(self,job):
  ident=job['id'];request=self.root/('request-'+ident+'.json');log=self.root/('creation-'+ident+'.log');prefix='managed-'+ident
  atomic_write(request,json.dumps(job['configuration']).encode())
  try:
   with self.lock:
    if job['state']=='Cancelled':return
    job.update(state='Generating',progress=1);self.save_job(job)
   with log.open('w') as output:
    process=subprocess.Popen(['python3',str(REPO/'tools/create-managed-world.py'),str(request),prefix],cwd=REPO,stdout=output,stderr=subprocess.STDOUT,start_new_session=True)
    while process.poll() is None:
     if job['state']=='Cancelled':
      import signal
      os.killpg(process.pid,signal.SIGTERM)
      try:process.wait(timeout=20)
      except subprocess.TimeoutExpired:os.killpg(process.pid,signal.SIGKILL);process.wait(timeout=5)
      break
     job['elapsedSeconds']=round(time.time()-job['created'],1)
     if job['elapsedSeconds']>1800:
      import signal
      os.killpg(process.pid,signal.SIGTERM);process.wait(timeout=20);raise RuntimeError('World creation exceeded the 30-minute safety budget; isolated output retained.')
     # Report only bootstrap progress actually emitted by the existing tool.
     lines=log.read_text(errors='replace')[-12000:];progress=re.findall(r'IWE_BOOTSTRAP_PROGRESS percent=(\d+)',lines)
     if progress:job['progress']=min(95,int(progress[-1]))
     time.sleep(.5)
    job.pop('_process',None)
    if job['state']=='Cancelled':self.save_job(job);return
    if process.returncode:
     native=REPO/'artifacts/integration'/(prefix+'-server')/'logs/bootstrap-first.log'
     text=(native.read_text(errors='replace') if native.is_file() else '')+'\n'+log.read_text(errors='replace')[-16000:]
     raise RuntimeError(native_creation_error(text))
   with self.lock:
    if job['state']=='Cancelled':self.save_job(job);return
    job.update(state='Finalizing',progress=97);self.save_job(job)
   server=REPO/'artifacts/integration'/(prefix+'-server');client=REPO/'artifacts/integration'/(prefix+'-client')
   for root in (server,client):
    if not (root/'.iwe-world').is_file() or not (root/'.iwe-test-environment').is_file():raise RuntimeError('Incomplete native prepared pair.')
   metadata={'id':ident,'name':job['name'],'root':str(server),'clientRoot':str(client),'configuration':job['configuration'],'fingerprint':job['fingerprint'],'created':job['created'],'state':'Ready'}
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
  return json.loads(path.read_text()) if path.is_file() else None
 def list(self):
  with self.lock:
   if self.list_cache is not None and time.monotonic()-self.list_at<15:return self.list_cache
   found={};managed={}
   for file in self.root.glob('world-*.json'):
    try:
     value=json.loads(file.read_text());managed[pathlib.Path(value['root'])]=value
    except (ValueError,KeyError):continue
   candidates=list(REPO.glob('artifacts/integration/*-server/.iwe-world'))+list(REPO.glob('artifacts/releases/client/*/source/artifacts/integration/*-server/.iwe-world'))
   for configured in self.cfg.get('WorldSearchRoots',[]):
    base=pathlib.Path(configured).resolve();candidates+=list(base.glob('*-server/.iwe-world'))
   active=self.bridge.root.parents[2] if self.bridge.root and len(self.bridge.root.parents)>2 else None
   if active and (active/'.iwe-world').is_file():candidates.append(active/'.iwe-world')
   schema=self.schema()
   for file in candidates:
    try:
     if file.stat().st_size>4096:continue
     fields=dict(line.split('=',1) for line in file.read_text().splitlines()[1:] if '=' in line);root=file.parent
     if root.name.startswith('managed-') and root not in managed:continue
     clientRoot=root.with_name(root.name[:-7]+'-client')
     if not (clientRoot/'.iwe-world').is_file():continue
     clientFields=dict(line.split('=',1) for line in (clientRoot/'.iwe-world').read_text().splitlines()[1:] if '=' in line)
     if clientFields.get('id')!=fields.get('id') or clientFields.get('profile')!=fields.get('profile'):continue
     profile=root/'.iwe-advanced-profile';advanced=dict(line.split('=',1) for line in profile.read_text().splitlines() if '=' in line) if profile.is_file() else {}
     coherent=dict(line.split('=',1) for line in (root/'.iwe-coherent-profile').read_text().splitlines()[1:] if '=' in line);configuration=None if 'options' not in coherent else {key:int(value) for key,value in (p.split(':') for p in coherent['options'].split(','))}
     package=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());clientPackage=json.loads((root.with_name(root.name[:-7]+'-client')/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());m=managed.get(root,{});world={'id':m.get('id',hashlib.sha256(str(root).encode()).hexdigest()[:32]),'name':m.get('name',root.name),'worldId':fields['id'],'seed':fields['seed'],'profile':fields['profile'],'created':fields['createdUtc'],'bootstrapSize':fields['size'],'generatorVersion':advanced.get('version'),'implementation':advanced.get('implementation'),'configuration':configuration,'landscape':coherent.get('shape'),'regionalSettings':advanced.get('regionalSettings'),'compatible':fields.get('implementation')==schema['terrain'] and advanced.get('implementation')==schema['generation'] and package['modBuild']==schema['build'] and clientPackage['modBuild']==schema['build'] and package['role']=='server' and clientPackage['role']=='client','active':root==active and self.bridge.online(),'sizeOnDisk':None,'generatedRegions':None,'lastPlayed':None,'root':str(root),'clientRoot':str(root.with_name(root.name[:-7]+'-client'))}
     found[world['id']]=world
    except (ValueError,KeyError,OSError):continue
   self.list_cache={'worlds':list(found.values())[:512],'selected':self.selected(),'previewCacheTiles':len(self.cache),'previewCacheHits':self.hits,'previewCacheMisses':self.misses};self.list_at=time.monotonic();return self.list_cache
 def select(self,ident):
  self.list_at=0;world=next((w for w in self.list()['worlds'] if w['id']==ident),None)
  if world is None:raise Problem(404,'Unknown world.')
  if not world['compatible']:raise Problem(409,'Generator/build differs. Use its matching release; no migration or overwrite performed.')
  selection={'id':ident,'name':world['name'],'root':world['root'],'clientRoot':world['clientRoot'],'restartRequired':True};atomic_write(self.root/'selected.json',json.dumps(selection).encode());self.list_at=0;self.audit.add('world_select','pending_restart');return selection
 def start(self):
  with self.lock:
   selection=self.selected()
   if selection is None:raise Problem(409,'Select a world first.')
   if self.bridge.online() or self.process is not None and self.process.poll() is None:raise Problem(409,'A server is running. Stop it explicitly before switching worlds.')
   with socket.socket() as check:
    if check.connect_ex(('127.0.0.1',26910))==0:raise Problem(409,'Port 26910 is occupied; no server was stopped.')
   self.select(selection['id']);root=pathlib.Path(selection['root']);source=root.parents[2]
   if not (source/'tools/run-iwe-world.sh').is_file():raise Problem(409,'Matching launcher is unavailable.')
   features='1' if any(line.startswith('features=') for line in (root/'.iwe-advanced-profile').read_text().splitlines()) else '0'
   env=os.environ.copy();env.update(IWE_WORLD_SERVER=str(root),IWE_WORLD_CLIENT=selection['clientRoot'],IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1',IWE_PLAYER_DIAGNOSTICS='1')
   log=(self.root/('server-'+secrets.token_hex(8)+'.log')).open('w')
   try:self.process=subprocess.Popen(['bash',str(source/'tools/run-iwe-world.sh'),'server','live'],cwd=source,env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
   finally:log.close()
   self.bridge.cfg['BridgeDirectory']=str(root/'userdata/IWE/Admin');self.bridge.root=root/'userdata/IWE/Admin';self.bridge.refresh();self.audit.add('world_start','requested');return {'state':'Starting','name':selection['name']}
 def close(self):self.preview_pool.shutdown(wait=False,cancel_futures=True);self.create_pool.shutdown(wait=False,cancel_futures=True)
