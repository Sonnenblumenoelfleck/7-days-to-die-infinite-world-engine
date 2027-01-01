#!/usr/bin/env python3
"""Native tests of IWE with the real dedicated server, without any client.

  tools/test-native-server.sh                       build if needed, new world, start, probe, native shutdown, restart, compare
  tools/test-native-server.sh --probe streaming     only the named probes; "none" starts and stops only
  tools/test-native-server.sh --world NAME          use a world of an earlier run again
  tools/test-native-server.sh --cycles 5            number of starts with the same world

Everything lives in WORK (default ~/7dtd-development/iwe-native), never in the repository or in the installation: a copy of the sources, their build,
worlds, saves and logs. The server gets free ports, no Steam or EOS connection and its own home folder. Only the process started here is stopped.
PASS needs every marker, every probe, no IWE error, exit code 0 and a native shutdown. No player and no client takes part, and the report says so.
"""
import argparse,contextlib,fcntl,hashlib,json,os,pathlib,re,secrets,shutil,signal,socket,subprocess,sys,time,xml.etree.ElementTree as ET
REPO=pathlib.Path(__file__).resolve().parent.parent;sys.path.insert(0,str(REPO/'tools'))
from native_log_validation import iwe_errors
BUILD=('build','build-mods','build-terrain-experiment','build-world-bootstrap','build-world-manager','build-dashboard')
MARKERS=('[IWE] PROFILE_ACCEPTED role=server','[IWE] MOD_INITIALIZED server','[IWE] COHERENT_ARMED','[IWE] M6_ARMED','[IWE] M8_ARMED','[IWE] COHERENT_WORLD_READY','[IWE] M6_WORLD_START','[IWE] WORLD_START','[IWE] WORLD_MANAGER_INITIALIZED','StartGame done','[IWE] SESSION_READY')
STOPPED=('[IWE] WORLD_END','[IWE] SESSION_SAVED','residentRegions=0','[IWE] SHUTDOWN_COMPLETE sessionClosed=True')
class Failure(Exception):pass
def free_ports(count):
 """Consecutive free ports for TCP and UDP; the game also uses the ones after its own."""
 for _ in range(200):
  first=30000+secrets.randbelow(20000);opened=[]
  try:
   for port in range(first,first+count):
    for kind in (socket.SOCK_STREAM,socket.SOCK_DGRAM):
     s=socket.socket(socket.AF_INET,kind);opened.append(s);s.bind(('127.0.0.1',port))
   return first
  except OSError:continue
  finally:
   for s in opened:s.close()
 raise Failure('no free ports')
def space(path,gigabytes):
 left=shutil.disk_usage(path).free/2**30
 if left<gigabytes:raise Failure('only %.1f GB free in %s, %d GB needed'%(left,path,gigabytes))
class Work:
 def __init__(self,folder,server):
  self.folder=pathlib.Path(folder).expanduser().resolve();self.server=pathlib.Path(server).expanduser().resolve()
  if REPO==self.folder or REPO in self.folder.parents or self.server==self.folder or self.server in self.folder.parents:raise Failure('the test folder must be outside the repository and the installation')
  self.folder.mkdir(parents=True,exist_ok=True);self.source=self.folder/'source';self.worlds=self.source/'artifacts/integration'
  self.lock=open(self.folder/'.lock','w')
  try:fcntl.flock(self.lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
  except OSError:raise Failure('another native test uses '+str(self.folder))
  space(self.folder,8)
 def files(self):
  names=subprocess.run(['git','ls-files','-co','--exclude-standard','-z'],cwd=REPO,capture_output=True,check=True).stdout.split(b'\0');return [n.decode() for n in names if n and (REPO/n.decode()).is_file()]
 def build(self,force=False):
  """Copies the present sources and builds the server packages as for a release. Unchanged sources are not built again."""
  files=self.files();h=hashlib.sha256()
  for name in files:
   if name.startswith(('InfiniteWorld.','Compatibility/','Packaging/')) or name.startswith('tools/') and not name.startswith('tools/native-probe/') and name.endswith(('.sh','.cs')) or name in ('tools/release_policy.py','tools/production_sources.py'):h.update(name.encode()+b'\0'+(REPO/name).read_bytes())
  stamp=self.source/'artifacts/native-build';key=h.hexdigest()
  self.source.mkdir(exist_ok=True);wanted=set(files)
  for old in [p for p in self.source.rglob('*') if p.is_file() and not p.is_symlink() and p.relative_to(self.source).parts[0]!='artifacts']:
   if old.relative_to(self.source).as_posix() not in wanted:old.unlink()
  for name in files:
   target=self.source/name;data=(REPO/name).read_bytes()
   if not target.is_file() or target.read_bytes()!=data:target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(data)
   shutil.copymode(REPO/name,target)
  if not force and stamp.is_file() and stamp.read_text()==key:
   subprocess.run([sys.executable,'tools/generate-build-identity.py'],cwd=self.source,env=self.env(IWE_RELEASE_BUILD='1'),check=True,capture_output=True);return False
  stamp.unlink(missing_ok=True)
  for step in BUILD:
   log=self.folder/('build-'+step+'.log')
   with log.open('w') as out:code=subprocess.run(['bash','tools/'+step+'.sh'],cwd=self.source,env=self.env(IWE_RELEASE_BUILD='1',IWE_BUILD_ROLE='server'),stdout=out,stderr=subprocess.STDOUT).returncode
   if code:raise Failure('build step '+step+' failed:\n'+'\n'.join(log.read_text(errors='replace').splitlines()[-15:]))
  stamp.write_text(key);return True
 def env(self,**extra):
  env={k:v for k,v in os.environ.items() if not k.startswith('IWE_')};env.update(SERVER_DIR=str(self.server),**extra);env.pop('CLIENT_DIR',None);return env
 def update(self,root):
  """An older test world gets the present build, as a server does with an update. The libraries are replaced; its own files beside them stay."""
  # Files of the earlier build that the present one no longer has are taken away, but only if nobody changed them.
  changed=False
  for made in (self.source/'artifacts/mods/server/InfiniteWorldEngine',self.source/'artifacts/mods/experiment/ZZ_InfiniteWorldTerrain'):
   there=root/'runtime/Mods'/made.name;listed=there/'SHA256SUMS'
   for line in listed.read_text().splitlines() if listed.is_file() else []:
    digest,name=line.split('  ',1);old=there/name
    if '..' not in pathlib.Path(name).parts and not pathlib.Path(name).is_absolute() and old.is_file() and not (made/name).exists() and hashlib.sha256(old.read_bytes()).hexdigest()==digest:old.unlink();changed=True
   for f in sorted(made.rglob('*')):
    at=there/f.relative_to(made)
    if f.is_file() and (not at.exists() or at.read_bytes()!=f.read_bytes()):at.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(f,at);changed=True
  return changed
 def create(self,name,seed,size,shape,options,traders,classic=False):
  """The same way as a world of the dashboard: validated settings, world files, first native start. Without a client."""
  if not re.fullmatch(r'[A-Za-z0-9_-]{1,40}',name):raise Failure('world name')
  root=self.worlds/(name+'-server')
  if root.exists():raise Failure('world exists: '+name)
  tool=['mono','artifacts/IWE.WorldManager.exe'];ask=lambda body:json.loads(subprocess.run(tool,input=json.dumps(body),text=True,capture_output=True,cwd=self.source,env=self.env(),check=True).stdout)
  complete={s['key']:s['value'] for s in ask({'op':'schema'})['schema']};complete.update(options);body=dict(seed=str(seed),bootstrapSize=size,shape=shape,sizes='20,30,25,20,5',options=','.join(k+':'+str(v) for k,v in sorted(complete.items())))
  extra={}
  if traders:
   catalogue=self.folder/'trader-catalogue.txt';subprocess.run([sys.executable,'tools/trader_catalogue.py',str(self.server),str(catalogue)],cwd=self.source,env=self.env(),check=True,capture_output=True)
   body.update(traders=traders,traderCatalogue=catalogue.read_text())
  valid=ask(dict(body,op='validate'))
  if valid.get('traders'):extra.update(IWE_TRADER_OPTIONS=valid['traders'],IWE_TRADER_EXPECTED=str(catalogue))
  env=self.env(IWE_SERVER_ONLY='1',IWE_WORLDGEN_OPTIONS=valid['options'],IWE_REGIONAL_SETTINGS=valid['regional'],IWE_CITY_DENSITY=str(complete.get('cityDensity',65)),IWE_TERRAIN_SHAPE=shape,IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1',**extra)
  log=self.folder/('create-'+name+'.log')
  with log.open('w') as out:code=subprocess.run(['bash','tools/prepare-iwe-world.sh',name,str(size),str(seed)],cwd=self.source,env=env,stdout=out,stderr=subprocess.STDOUT).returncode
  if code:raise Failure('world creation failed, see '+str(log)+':\n'+'\n'.join(log.read_text(errors='replace').splitlines()[-25:]))
  if classic:
   # The same steps as in the dashboard.
   sys.path.insert(0,str(self.source/'InfiniteWorld.Admin.Server'));from equipment import install_module,mode_text,MODE_FILE
   install_module(self.source/'artifacts/IWE.ClassicEquipment.exe',root);ident=dict(l.split('=',1) for l in (root/'.iwe-world').read_text().splitlines() if '=' in l)['id'];(root/MODE_FILE).write_text(mode_text(ident,'classic'))
  return root
class Telnet:
 """Console of the server on this computer. The game itself carries out the commands."""
 def __init__(self,port,password):
  self.s=socket.create_connection(('127.0.0.1',port),10);self.s.settimeout(1);self.wait('password',10);self.send(password);self.wait('Logon successful',10)
 def send(self,line):self.s.sendall(line.encode()+b'\r\n')
 def read(self,seconds):
  end=time.monotonic()+seconds;text=b''
  while time.monotonic()<end:
   try:part=self.s.recv(65536)
   except socket.timeout:continue
   except OSError:break
   if not part:break
   text+=part
  return text.decode('utf-8','replace')
 def wait(self,what,seconds):
  end=time.monotonic()+seconds;text=''
  while what.lower() not in text.lower():
   if time.monotonic()>end:raise Failure('telnet: no "'+what+'"')
   text+=self.read(.3)
  return text
 def command(self,line,seconds=1.5):self.read(.05);self.send(line);return self.read(seconds)
 def close(self):
  with contextlib.suppress(OSError):self.s.close()
class Server:
 """One start of one world. Used with "with": whatever happens, this process and only this process is ended."""
 def __init__(self,work,root,label,probes=(),env=None,start_limit=240):
  self.work,self.root,self.label,self.probes,self.extra,self.start_limit=work,pathlib.Path(root),label,list(probes),dict(env or {}),start_limit
  if not (self.root/'.iwe-test-environment').is_file() or work.worlds not in self.root.parents:raise Failure('not a world of this test folder')
  self.logs=self.root/'logs';self.log=self.logs/(label+'.log');self.samples=[];self.process=None;self.killed=False
  if self.log.exists():raise Failure('log exists: '+str(self.log))
 def __enter__(self):
  runtime=self.root/'runtime';self.port=free_ports(8);self.telnet=self.port+6;self.password=secrets.token_hex(12)
  (runtime/'platform.cfg').write_text('platform=Local\ncrossplatform=None\nserverplatforms=\n')
  tree=ET.parse(runtime/'serverconfig.xml')
  for key,value in {'ServerPort':self.port,'ServerVisibility':0,'ServerDisabledNetworkProtocols':'SteamNetworking','TelnetEnabled':'true','TelnetPort':self.telnet,'TelnetPassword':self.password,'WebDashboardEnabled':'false','TerminalWindowEnabled':'false','EACEnabled':'false'}.items():
   node=next((n for n in tree.getroot() if n.get('name')==key),None)
   if node is None:node=ET.SubElement(tree.getroot(),'property',name=key)
   node.set('value',str(value))
  config=runtime/'native-serverconfig.xml';tree.write(config,encoding='utf-8',xml_declaration=True);config.chmod(0o600)
  subprocess.run([sys.executable,'tools/check-coherent-installation.py',str(self.root),'server'],cwd=self.work.source,env=self.work.env(),check=True,capture_output=True)
  features='1' if 'features=' in (self.root/'.iwe-advanced-profile').read_text() else '0'
  env=self.work.env(HOME=str(self.root/'home'),XDG_CONFIG_HOME=str(self.root/'home/.config'),XDG_DATA_HOME=str(self.root/'home/.local/share'),LD_LIBRARY_PATH=str(runtime),IWE_TEST_ROOT=str(self.root),IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1')
  self.report=self.logs/(self.label+'-probe.jsonl');self.mod=runtime/'Mods/ZZZ_NativeServerProbe'
  if self.mod.exists():shutil.rmtree(self.mod)
  if self.probes:self.install_probe();env.update(IWE_ISOLATED_TEST_COMPONENTS='1',IWE_AUTOMATION_ROOT=str(self.root),IWE_NATIVE_PROBES=','.join(self.probes),IWE_NATIVE_PROBE_REPORT=str(self.report))
  env.update(self.extra);self.output=(self.logs/(self.label+'-stdout.log')).open('w');self.started=time.monotonic()
  self.process=subprocess.Popen([str(runtime/'7DaysToDieServer.x86_64'),'-logfile',str(self.log),'-quit','-batchmode','-nographics','-dedicated','-configfile='+str(config),'-UserDataFolder='+str(self.root/'userdata')],cwd=runtime,env=env,stdin=subprocess.DEVNULL,stdout=self.output,stderr=subprocess.STDOUT,start_new_session=True)
  self.cpu=self.usage();return self
 def install_probe(self):
  managed=self.work.server/'7DaysToDieServer_Data/Managed';mods=self.root/'runtime/Mods';self.mod.mkdir()
  refs=[managed/n for n in ('mscorlib.dll','System.dll','System.Core.dll','System.Xml.dll','netstandard.dll','UnityEngine.CoreModule.dll','Assembly-CSharp.dll','MemoryPack.dll')]+[self.work.server/'Mods/0_TFP_Harmony/0Harmony.dll']+[mods/'InfiniteWorldEngine'/n for n in ('InfiniteWorld.Core.dll','InfiniteWorld.Bridge.dll')]+[mods/'ZZ_InfiniteWorldTerrain'/n for n in ('InfiniteWorld.Generation.dll','InfiniteWorld.Terrain.Experiment.dll')]
  built=subprocess.run(['mcs','-langversion:7.2','-target:library','-nostdlib','-d:IWE_TERRAIN_CLIENT','-out:'+str(self.mod/'NativeServerProbe.dll')]+['-r:'+str(r) for r in refs]+[str(p) for p in sorted((REPO/'tools/native-probe').glob('*.cs'))+[REPO/'InfiniteWorld.Terrain.Experiment'/n for n in ('NativeChunkMesher.cs','NearMesh.cs','StaticMeshCache.cs')]],capture_output=True,text=True)
  if built.returncode:raise Failure('probe does not compile:\n'+built.stdout+built.stderr)
  if any(str(n).startswith('performance-client') for n in self.probes):self.client_library(managed,mods)
  (self.mod/'ModInfo.xml').write_text('<xml><Name value="ZZZ_NativeServerProbe"/><DisplayName value="IWE native server probe (development)"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>\n');(self.root/'.iwe-benchmark-environment').touch()
 def client_library(self,managed,mods):
  """The client renderer as a library for the harness. It lies outside of the mod folders, so the game never loads it by itself."""
  target=self.root/'client-under-test';shutil.rmtree(target,ignore_errors=True);target.mkdir();text=(REPO/'tools/build-terrain-experiment.sh').read_text();sources=[str(REPO/f) for f in re.findall(r'sources=\(([^)]*)\)',text)[1].split()]
  unity=('CoreModule','JSONSerializeModule','TerrainModule','AssetBundleModule','IMGUIModule','TextRenderingModule','InputLegacyModule');refs=['-r:'+str(managed/n) for n in ('mscorlib.dll','System.dll','System.Core.dll','System.Xml.dll','netstandard.dll','MemoryPack.dll','Noemax.GZip.dll','Unity.Postprocessing.Runtime.dll','Assembly-CSharp.dll','LogLibrary.dll')+tuple('UnityEngine.'+n+'.dll' for n in unity)]
  refs+=['-r:'+str(self.work.server/'Mods/0_TFP_Harmony/0Harmony.dll')]+['-r:'+str(f) for f in sorted((mods/'InfiniteWorldEngine').glob('InfiniteWorld.*.dll')) if f.name!='InfiniteWorld.Bridge.dll']+['-r:'+str(mods/'ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll')]
  if shutil.which('gcc') and subprocess.run(['gcc','-O2','-shared','-fPIC','-o',str(target/'gcwatch.so'),str(REPO/'tools/native-probe/client/gcwatch.c'),'-ldl'],capture_output=True).returncode:raise Failure('gcwatch.c does not compile')
  friend=target/'Friend.cs';friend.write_text('[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("ClientHarness")]\n')
  for name,files,extra in (('ClientUnderTest',[*sources,*map(str,sorted((REPO/'InfiniteWorld.Bridge').glob('*.cs'))),str(friend)],[]),('ClientHarness',[str(REPO/'tools/native-probe/client/ClientHarness.cs')],['-r:'+str(target/'ClientUnderTest.dll')])):
   built=subprocess.run(['mcs','-langversion:7.2','-target:library','-nostdlib','-d:IWE_TERRAIN_CLIENT','-out:'+str(target/(name+'.dll')),*refs,*extra,*files],capture_output=True,text=True)
   if built.returncode:raise Failure(name+' does not compile:\n'+built.stdout+built.stderr)
 def text(self):return self.log.read_text(errors='replace') if self.log.exists() else ''
 def usage(self):
  try:
   stat=(pathlib.Path('/proc')/str(self.process.pid)/'stat').read_text().rsplit(')',1)[1].split();memory=int(stat[21])*os.sysconf('SC_PAGE_SIZE')/2**20;return (int(stat[11])+int(stat[12]))/os.sysconf('SC_CLK_TCK'),memory
  except (OSError,IndexError):return None
 def sample(self):
  now=self.usage()
  if now:self.samples.append((time.monotonic()-self.started,)+now)
  if len(self.samples)%30==0:space(self.root,3)
 def alive(self):
  code=self.process.poll()
  if code is not None:raise Failure('server ended by itself with code '+str(code))
 def until(self,condition,limit,what):
  end=time.monotonic()+limit
  while True:
   text=self.text()
   if condition(text):return text
   if 'Failed initializing ModAPI instance' in text or 'WORLD_START_FAILED' in text or 'IWE_WORLD_START_REFUSED' in text:raise Failure('IWE did not start:\n'+'\n'.join(iwe_errors(text)[:8]))
   self.alive()
   if time.monotonic()>end:raise Failure('not reached within %d s: %s'%(limit,what))
   self.sample();time.sleep(1)
 def ready(self):
  self.until(lambda t:all(m in t for m in MARKERS),self.start_limit,'initialisation, missing: '+', '.join(MARKERS));self.start_seconds=round(time.monotonic()-self.started,1);return self
 def probe(self,limit):
  if self.probes:self.until(lambda t:self.report.is_file() and '"probe":"all"' in self.report.read_text(),limit,'probes '+','.join(self.probes))
  return self.results()
 def results(self):return [json.loads(l) for l in self.report.read_text().splitlines()] if self.report.is_file() else []
 def console(self):return Telnet(self.telnet,self.password)
 def shutdown(self,limit=120):
  """The shutdown command of the game, as an administrator would give it."""
  t=self.console()
  try:t.send('shutdown');t.read(1)
  finally:t.close()
  try:code=self.process.wait(limit)
  except subprocess.TimeoutExpired:raise Failure('no end %d s after the shutdown command'%limit)
  text=self.text();missing=[m for m in STOPPED if m not in text]
  if code or missing:raise Failure('shutdown: code %s, missing %s'%(code,missing))
 def __exit__(self,kind,error,trace):
  if self.process and self.process.poll() is None:
   self.killed=True;self.process.send_signal(signal.SIGINT)
   try:self.process.wait(20)
   except subprocess.TimeoutExpired:self.process.kill();self.process.wait()
  self.output.close();shutil.rmtree(self.mod,ignore_errors=True)
 def summary(self):
  text=self.text();native=[l for l in text.splitlines() if re.search(r' (ERR|EXC) ',l)];span=self.samples[-1] if self.samples else (0,0,0)
  # Exceptions of the game count as well: a building read wrongly is reported nowhere else.
  # The connection of this tool ends together with the server; the game then fails to write to it. Only that one is left out.
  rows=text.splitlines();broken=[l for n,l in enumerate(rows) if 'Skipping loading of active block data' in l or ' EXC ' in l and not any('TelnetConnection.HandlerThread' in r for r in rows[n+1:n+12])]
  return {'label':self.label,'exceptions':len(broken),'exceptionSamples':sorted({re.sub(r'^\S+ \S+ ','',l)[:220] for l in broken})[:25],'startSeconds':getattr(self,'start_seconds',None),'seconds':round(time.monotonic()-self.started,1),'exitCode':self.process.returncode,'stoppedByForce':self.killed,'cpuSeconds':round(span[1],1),'memoryPeakMB':round(max([s[2] for s in self.samples] or [0])),'memoryEndMB':round(span[2]),'iweErrors':iwe_errors(text),'faults':[l for l in text.splitlines() if 'IWE_FAULT' in l][:40],'nativeErrors':len(native),'nativeErrorSamples':sorted({re.sub(r'^\S+ \S+ ','',l)[:220] for l in native})[:25],'warnings':sum(' WRN ' in l for l in text.splitlines()),'log':str(self.log)}
def judge(summary,results):
 """Everything that keeps this start from being a success. A probe names the faults it provokes itself; only exactly these components are left out."""
 expected=['component='+n+' ' for r in results for n in str((r.get('data')or{}).get('expectedFaults','')).split(',') if n]+['|'+n+'|' for r in results for n in str((r.get('data')or{}).get('expectedFaults','')).split(',') if n]
 summary=dict(summary,**{k:[l for l in summary[k] if not any(e in l for e in expected)] for k in ('iweErrors','faults')})
 bad=['IWE error: '+l for l in summary['iweErrors']]+['IWE fault: '+l for l in summary['faults']]
 bad+=['exception in the game: '+l for l in summary['exceptionSamples']]
 if summary['stoppedByForce'] or summary['exitCode']!=0:bad.append('no clean end')
 return bad+['probe '+r['probe']+': '+str(r.get('error')) for r in results if not r.get('ok')]
def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);p.add_argument('--work',default=os.environ.get('IWE_NATIVE_WORK','~/7dtd-development/iwe-native'));p.add_argument('--server',default=os.environ.get('SERVER_DIR','~/7dtd-development/server-b10'))
 p.add_argument('--seed',type=int,default=414141);p.add_argument('--size',type=int,default=1024,choices=(1024,2048,4096));p.add_argument('--shape',default='natural-v1');p.add_argument('--traders',choices=('none','few','normal','many'),default='normal')
 p.add_argument('--classic',action='store_true',help='world with classic equipment');p.add_argument('--strict',action='store_true',help='compare the reviewed game like an unknown version');p.add_argument('--world');p.add_argument('--cycles',type=int,default=2);p.add_argument('--probe',default='all');p.add_argument('--probe-limit',type=int,default=600);p.add_argument('--load-seconds',type=int,default=30,help='length of the load probe in each start; soak: --probe streaming,storage,load --cycles 6 --load-seconds 180');p.add_argument('--timing',action='store_true',help='name the functions behind long frames of the main thread; costs time itself');p.add_argument('--keep',action='store_true',help='keep the world after a success');p.add_argument('--rebuild',action='store_true');a=p.parse_args()
 signal.signal(signal.SIGTERM,lambda *_:sys.exit(143));began=time.strftime('%Y%m%d-%H%M%S');report={'kind':'native dedicated server','client':False,'players':0,'started':began,'seed':a.seed,'size':a.size,'shape':a.shape,'classic':a.classic,'starts':[]};problems=[];root=None;work=None
 try:
  work=Work(a.work,a.server);subprocess.run([sys.executable,'tools/inspect_integration.py','server',str(work.server)],cwd=REPO,check=True)
  report['built']=work.build(a.rebuild);name=a.world or 'n'+began.replace('-','')+'s'+str(abs(a.seed));root=work.worlds/(name+'-server')
  if not a.world:
   at=time.monotonic();print('Creating world '+name+' ...',flush=True);work.create(name,a.seed,a.size,a.shape,{},None if a.traders=='none' else a.traders+';starter=1;quests=1',a.classic);report['createSeconds']=round(time.monotonic()-at,1)
  elif not root.is_dir():raise Failure('unknown world '+name)
  else:report['modsReplaced']=work.update(root);print('World %s, mods %s'%(name,'replaced by the present build' if report['modsReplaced'] else 'are up to date'),flush=True)
  report['world']=str(root);probes=[] if a.probe=='none' else a.probe.split(',')
  for cycle in range(1,a.cycles+1):
   label='native-%s-%d'%(began,cycle);print('Start %d of %d ...'%(cycle,a.cycles),flush=True);error=None
   with Server(work,root,label,probes,{'IWE_NATIVE_LOAD_SECONDS':str(a.load_seconds),'IWE_NATIVE_TIMING':'1' if a.timing else '0','IWE_COMPATIBILITY_STRICT':'1' if a.strict else '0'}) as server:
    try:server.ready();server.probe(a.probe_limit+a.load_seconds);server.shutdown()
    except Failure as e:error=str(e)
   summary=server.summary();results=server.results();found=judge(summary,results)+([error] if error else []);problems+=found;report['starts'].append(dict(summary,probes=results,problems=found))
   print('  %s after %s s, start %s s, %s MB, %d probe lines'%('PASS' if not found else 'FAIL',summary['seconds'],summary['startSeconds'],summary['memoryPeakMB'],len(results)),flush=True)
   for line in found[:12]:print('   '+line[:400],flush=True)
   if error:break
 except (Failure,subprocess.CalledProcessError,OSError) as e:problems.append(str(e));print('FAIL '+str(e))
 report.update(passed=not problems,problems=problems);folder=pathlib.Path(a.work).expanduser()/'reports'
 if work:
  folder.mkdir(exist_ok=True);target=folder/(began+'.json');target.write_text(json.dumps(report,indent=1));print('Report: '+str(target))
  if not problems and not a.keep and not a.world and root and root.is_dir():
   shutil.copytree(root/'logs',folder/began,dirs_exist_ok=True);shutil.rmtree(root)
 print('PASS native server, without client' if not problems else 'FAIL native server: %d problems'%len(problems));return 1 if problems else 0
if __name__=='__main__':sys.exit(main())
