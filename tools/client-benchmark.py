#!/usr/bin/env python3
"""Repeatable performance measurement in the real client, for a computer with a graphics card.

  tools/client-benchmark.py prepare            install the benchmark into the selected world's isolated client
  tools/client-benchmark.py cold               put the distant-view caches of this world aside (client closed), for a cold start
  tools/client-benchmark.py client [vulkan|opengl] [--size WxH]   start the client with the benchmark; a normal start leaves it out
  tools/client-benchmark.py run NAME [SCENARIOS]   measure; the client is in the world and the player has the God buff
      SCENARIOS: names with commas, or  all (default, about 20 minutes)  short (a minute of measuring plus loading)  costs (what each part of the picture costs)
                 stream (60 m/s through new land, the same way again, 180 degree turns, there and back; use "cold" before the client starts)
                 workers (the same ride with 1, 2, 4, 6 and the automatic number of workers)
  tools/client-benchmark.py report NAME [NAME] table of one run, or comparison of two
  tools/client-benchmark.py remove             take the benchmark out again

Works only with a world whose dashboard name contains "benchmark", because the player is moved. Saves and other worlds are never touched.
"""
import argparse,csv,json,math,os,pathlib,re,shutil,statistics,subprocess,sys,time
REPO=pathlib.Path(__file__).resolve().parents[1]
SCENARIOS=('forest-4km','city-4km','forest-8km','city-8km','ride','transitions','balanced-forest','near-native-forest','balanced-city','near-native-city')
SHORT=('short-city','short-forest','short-ride','short-turn-back')
COSTS=('cost-complete','cost-no-tree-models','cost-no-near-meshes','cost-no-iwe-shadows','cost-no-game-shadows','cost-no-distant-view')
STREAM=('stream-new','stream-again','stream-turns','stream-back')
WORKERS=('workers-1','workers-2','workers-4','workers-6','workers-auto')
GROUPS={'all':SCENARIOS,'short':SHORT,'costs':COSTS,'stream':STREAM,'workers':WORKERS}
KNOWN=SCENARIOS+SHORT+COSTS+STREAM+WORKERS
MOD='ZZZ_ClientBenchmark'
CACHES=('LodTiles-v10/{0}','StaticLodMeshes-v1/{0}','StaticLod-v1/{0}/snapshots')
class Problem(Exception):pass

def marker(path):return dict(l.split('=',1) for l in path.read_text().splitlines() if '=' in l)
def selected():
 cfg=REPO/'config/dashboard.json';state=json.loads(cfg.read_text()).get('Dashboard',{}).get('WorldStateDirectory') if cfg.is_file() else None
 state=pathlib.Path(state) if state else REPO/'artifacts/dashboard/worlds';state=state if state.is_absolute() else REPO/state
 if not (state/'selected.json').is_file():raise Problem('Select the benchmark world in the dashboard first')
 return json.loads((state/'selected.json').read_text())
def target(world):
 """The isolated client of the benchmark world, or a reason why nothing is touched."""
 name=str(world.get('name',''));root=pathlib.Path(world['clientRoot']).resolve()
 if 'benchmark' not in name.lower():raise Problem('The selected world is "%s". Create a new world with "benchmark" in its name and select it; the measurement moves the player.'%name)
 for f in ('.iwe-test-environment','.iwe-world'):
  if not (root/f).is_file():raise Problem('Not a prepared isolated client: '+str(root))
 for f in ('runtime','userdata'):
  if (root/f).is_symlink() or not (root/f).is_dir():raise Problem(f+' of the client is not a folder of its own')
 return root,marker(root/'.iwe-world')['id']
def running(root):
 found=[]
 for p in pathlib.Path('/proc').glob('[0-9]*'):
  try:
   if ('-UserDataFolder='+str(root/'userdata')).encode() in (p/'cmdline').read_bytes().split(b'\0'):found.append(p.name)
  except OSError:pass
 return found
def closed(root):
 if running(root):raise Problem('Close the client first')

def forget_parked(root):
 # A normal start puts test components into this folder; an old copy there would come back.
 index=root/'test-components/parked.json'
 if index.is_file():
  records=json.loads(index.read_text());old=records.pop(MOD,None)
  if old and pathlib.Path(old).name==old and (index.parent/old).is_dir():shutil.rmtree(index.parent/old)
  index.write_text(json.dumps(records,indent=2))
def prepare(root,world):
 closed(root);forget_parked(root);mods=root/'runtime/Mods';out=mods/MOD;managed=root/'runtime/7DaysToDie_Data/Managed'
 if out.exists():shutil.rmtree(out)
 refs=[managed/n for n in ('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','MemoryPack.dll','UnityEngine.CoreModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.ScreenCaptureModule.dll','Assembly-CSharp.dll')]+[mods/'InfiniteWorldEngine/InfiniteWorld.Core.dll']+[mods/'ZZ_InfiniteWorldTerrain'/n for n in ('InfiniteWorld.Generation.dll','InfiniteWorld.Terrain.Experiment.dll')]
 missing=[str(r) for r in refs if not r.is_file()]
 if missing:raise Problem('Missing: '+', '.join(missing))
 out.mkdir()
 try:built=subprocess.run(['mcs','-langversion:7.2','-target:library','-nostdlib','-out:'+str(out/'ClientBenchmark.dll')]+['-r:'+str(r) for r in refs]+[str(REPO/'tools/client-benchmark/ClientBenchmark.cs')],capture_output=True,text=True)
 except FileNotFoundError:shutil.rmtree(out);raise Problem('mcs is missing (package mono)')
 if built.returncode:shutil.rmtree(out);raise Problem('The benchmark does not compile:\n'+built.stdout+built.stderr)
 (out/'ModInfo.xml').write_text('<xml><Name value="%s"/><DisplayName value="IWE client benchmark (development)"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>\n'%MOD)
 folder=root/'userdata/IWE/Benchmark';folder.mkdir(parents=True,exist_ok=True);(folder/'world').write_text(world+'\n');(root/'.iwe-benchmark-environment').write_text('Explicit client benchmark.\n')
 print('Installed. Start the server, then: tools/client-benchmark.py client vulkan')
def remove(root):
 closed(root);forget_parked(root);out=root/'runtime/Mods'/MOD
 if out.is_dir():shutil.rmtree(out)
 (root/'.iwe-benchmark-environment').unlink(missing_ok=True);print('Removed. The results stay in '+str(root/'userdata/IWE/Benchmark'))
def client(root,renderer,size):
 if not (root/'.iwe-benchmark-environment').is_file():raise Problem('Run "prepare" first')
 closed(root);env=dict(os.environ,IWE_ISOLATED_TEST_COMPONENTS='1',IWE_AUTOMATION_ROOT=str(root),IWE_TEST_COMPONENTS=MOD)
 if size:
  if not re.fullmatch('[0-9]{3,5}x[0-9]{3,5}',size):raise Problem('--size WIDTHxHEIGHT')
  env.update(IWE_EXPLICIT_BENCHMARK='1',IWE_BENCHMARK_RESOLUTION=size)
 os.chdir(REPO);os.execvpe(sys.executable,[sys.executable,'tools/run-managed-world.py','client','',renderer],env)
def cold(root,world):
 closed(root);aside=root/'userdata/IWE/Benchmark/set-aside'/time.strftime('%Y%m%d-%H%M%S');moved=0
 for c in CACHES:
  source=root/'userdata/IWE'/c.format(world)
  if source.is_dir():goal=aside/c.format(world);goal.parent.mkdir(parents=True,exist_ok=True);source.rename(goal);moved+=1
 print('%d caches put aside in %s. The next start is cold.'%(moved,aside) if moved else 'No caches there, the next start is cold anyway.')
def run(root,name,scenarios,limit):
 folder=root/'userdata/IWE/Benchmark'
 if not running(root):raise Problem('The client is not running')
 if not name.replace('-','').replace('_','').isalnum():raise Problem('NAME: letters, digits, - and _')
 if (folder/name).exists():raise Problem('Results named '+name+' exist already')
 unknown=[s for s in scenarios if s not in KNOWN]
 if unknown:raise Problem('Unknown scenario: '+', '.join(unknown)+'. Known: '+', '.join(KNOWN))
 temporary=folder/'command.new';temporary.write_text('run %s %s\n'%(name,','.join(scenarios)));temporary.replace(folder/'command');shown=None;end=time.time()+limit
 print('Close all windows in the game, click into it once and leave mouse and keyboard alone.',flush=True)
 while time.time()<end:
  status=(folder/'status').read_text().strip() if (folder/'status').is_file() else ''
  if status!=shown:shown=status;print(status,flush=True)
  if (folder/name/'complete').is_file():report([folder/name]);return
  if (folder/name/'failed').is_file() or ' failed: ' in status or ' stopped: ' in status:raise Problem('The measurement ended early')
  if not running(root):raise Problem('The client ended')
  time.sleep(1)
 raise Problem('No end within the time limit')

def part(ordered,p):return ordered[max(0,math.ceil(p*len(ordered))-1)]
def phase_numbers(rows):
 t=sorted(float(r['intervalMs']) for r in rows)
 if not t or t[0]<=0 or not all(math.isfinite(x) for x in t):raise ValueError('unusable frame times')
 worst=t[-max(1,math.ceil(.01*len(t))):];out=dict(frames=len(t),seconds=sum(t)/1000,fps=1000/statistics.mean(t),median=part(t,.5),p95=part(t,.95),p99=part(t,.99),low=1000/statistics.mean(worst),longest=t[-1],over16=sum(x>1000/60 for x in t),collections=int(rows[-1]['collections'])-int(rows[0]['collections']))
 for key,column in (('gpu','gpuMs'),('main','cpuMainMs'),('render','cpuRenderMs'),('wait','presentWaitMs')):
  v=[float(r[column]) for r in rows if float(r[column])>=0];out[key]=statistics.median(v) if len(v)>len(rows)/2 else None
 for column in rows[0]:
  if '[' in column:
   v=[float(r[column]) for r in rows if float(r[column])>=0]
   if len(v)>len(rows)/2:out[column.split(' [')[0]]=statistics.median(v)*(1e-6 if column.endswith('[TimeNanoseconds]') else 1)
   if column.startswith('iwe-') and v:out[column.split(' [')[0]+' p99']=part(sorted(v),.99)
 out['spikes']=spikes(rows,out['median']);out['stream']=streaming(rows);shifts=[max(float(r['intervalMs']) for r in rows[i:i+2]) for i,r in enumerate(rows) if r.get('originShift')=='1'];out['shifts']=(len(shifts),max(shifts)) if shifts else (0,None)
 return out
PARTS={'iwe-native':'chunk hand-over','iwe-tileUpload':'upload of distant tiles','iwe-tileDraw':'drawing distant tiles','iwe-meshUpload':'upload of near meshes','iwe-meshDraw':'drawing near meshes','iwe-objects':'trees and objects','iwe-report':'status report'}
def streaming(rows):
 """Waiting work, and how long near chunks were missing. None for results of an older benchmark."""
 if 'lod-edgeMissing [Count]' not in rows[0]:return None
 get=lambda n:[float(r['lod-'+n+' [Count]']) for r in rows];missing=get('edgeMissing');longest=now=0
 for r,m in zip(rows,missing):now=now+float(r['intervalMs'])/1000 if m else 0;longest=max(longest,now)
 busy=get('busyWorkers');allowed=sum(float(r['iwe-workers [Ms]']) for r in rows);backlog=sorted(a+b for a,b in zip(get('openChunks'),get('coarse')))
 return dict(missing=100*sum(float(r['intervalMs']) for r,m in zip(rows,missing) if m)/sum(float(r['intervalMs']) for r in rows),missingMost=max(missing),longest=longest,busy=statistics.mean(busy),use=100*sum(busy)/allowed if allowed else None,queued=max(get('queuedJobs')),backlog=statistics.median(backlog),backlogMost=backlog[-1],allocated=sum(float(r.get('GC Allocated In Frame [Bytes]') or 0) for r in rows)/sum(float(r['intervalMs']) for r in rows)*1000/1048576)
def value(status,name):
 m=re.search(r'(?:^|[ ,;])'+re.escape(name)+r'=(-?[0-9.]+)',status or '');return float(m.group(1)) if m else None
def caches(meta):
 """Hits and misses while measuring: the difference of two status lines, each up to two seconds old."""
 first=meta.get('statusMeasure') or meta.get('statusBefore');last=meta.get('statusAfter');delta=lambda n:None if value(first,n) is None or value(last,n) is None else max(0,value(last,n)-value(first,n))
 return {n:delta(n) for n in ('memoryHits','diskHits','diskMisses','meshCacheHits','meshCacheMisses','meshArraysReused','meshArraysMade','abandoned','builds')}
def spikes(rows,median):
 """Long pictures, by what the numbers of that picture (or the one before, which it may be counted to) show."""
 found={}
 for i,r in enumerate(rows):
  t=float(r['intervalMs']);extra=t-median
  if i==0 or t<1.5*median or extra<4:continue
  near=[r,rows[i-1]];own=max(near,key=lambda x:float(x.get('iwe-all [Ms]') or 0));all_=float(own.get('iwe-all [Ms]') or 0)
  if all_>=.5*extra:key='distant view: '+PARTS[max(PARTS,key=lambda k:float(own.get(k+' [Ms]') or 0))]
  elif int(r['collections'])>int(rows[i-1]['collections']) or i>1 and int(rows[i-1]['collections'])>int(rows[i-2]['collections']):key='garbage collection'
  elif float(r['gpuMs'])>=.8*t:key='graphics card'
  else:key='game or system'
  found[key]=found.get(key,0)+1
 return found
def limit_of(n,meta):
 """What holds the frame rate back, only where the numbers show it."""
 if meta.get('vsync',0)>0 or meta.get('targetFrameRate',-1)>0:
  target=meta.get('targetFrameRate',-1)
  if meta.get('vsync',0)>0 and n.get('WaitForTargetFPS',0)>.1*n['median'] or target>0 and abs(1000/target-n['median'])<.05*n['median']:return 'frame limit'
 if n['gpu'] is not None and n['gpu']>=.9*n['median']:return 'GPU'
 wait=n['wait'] if n['wait'] is not None else n.get('Gfx.WaitForPresentOnGfxThread')
 if n['gpu'] is not None and n['gpu']<.75*n['median']:return processor(n)
 if wait is not None and wait>.25*n['median']:return 'GPU or display'
 return 'not measurable'
def processor(n):
 main=n['main'];render=n['render']
 if main is not None and n['wait'] is not None:main-=n['wait']
 if render is not None and render>=.85*n['median'] and render>=(main or 0):return 'CPU: render thread (draw calls)'
 if main is not None and main>=.85*n['median']:return 'CPU: main thread'
 return 'CPU'
def load(folder):
 result={}
 for f in sorted(folder.glob('*.json')):
  meta=json.loads(f.read_text());rows=list(csv.DictReader(f.with_suffix('.csv').read_text().splitlines()));measure=[r for r in rows if r['phase']=='3'];arrive=[r for r in rows if r['phase']=='1']
  if not measure:raise Problem(f.stem+' has no measurement')
  doubts=[text for text,bad in (('streaming was not finished',not meta.get('settled')),('a window was open',meta.get('windowOpen')),('no God buff',not meta.get('godBuff')),('game not in the foreground',not meta.get('focused')),('frames were lost',meta.get('framesNotKept',0)>0)) if bad]
  result[f.stem]=dict(meta=meta,view=phase_numbers(measure),arrive=phase_numbers(arrive) if arrive else None,doubts=doubts)
 if not result:raise Problem('No results in '+str(folder))
 return result
def number(v,digits=1):return '-' if v is None else ('%.'+str(digits)+'f')%v
def report(folders):
 data=[load(f) for f in folders];first=next(iter(data[0].values()))['meta']
 for f,d in zip(folders,data):m=next(iter(d.values()))['meta'];print('%s: %s, %s, %s, %dx%d, build %s'%(f.name,m['processor'],m['graphicsDevice'],m['graphicsApi'],m['width'],m['height'],m['build']))
 if len(data)==1:
  print('%-20s %7s %7s %7s %7s %7s %8s %7s %7s %8s %9s  %s'%('scenario','FPS','median','p95','p99','1% low','longest','GPU','draws','loading','p99 load','limited by'))
  for k,d in data[0].items():
   v=d['view'];print('%-20s %7.1f %7.2f %7.2f %7.2f %7.1f %8.1f %7s %7s %7.1fs %9s  %s%s'%(k,v['fps'],v['median'],v['p95'],v['p99'],v['low'],v['longest'],number(v['gpu'],2),number(v.get('Draw Calls Count'),0),d['meta']['arriveSeconds'],number(d['arrive'] and d['arrive']['p99'],2),limit_of(v,d['meta']),'  NOT VALID: '+', '.join(d['doubts']) if d['doubts'] else ''))
  details(data[0])
 else:
  for key in ('processor','graphicsDevice','graphicsApi','width','height','nativeViewDistance'):
   if first[key]!=next(iter(data[1].values()))['meta'][key]:print('Not comparable: '+key+' differs')
  print('%-20s %18s %18s %18s %20s'%('scenario','FPS','median ms','p99 ms','loading s'))
  for k in data[0]:
   if k not in data[1]:continue
   a,b=data[0][k],data[1][k];pair=lambda x,y:'%7.2f > %7.2f'%(x,y);print('%-20s %18s %18s %18s %20s%s'%(k,pair(a['view']['fps'],b['view']['fps']),pair(a['view']['median'],b['view']['median']),pair(a['view']['p99'],b['view']['p99']),pair(a['meta']['arriveSeconds'],b['meta']['arriveSeconds']),'  NOT VALID' if a['doubts'] or b['doubts'] else '')+('  settings differ' if a['meta']['lodSettings']!=b['meta']['lodSettings'] else ''))
def details(data):
 loading(data)
 rows=[(k,d['view'],d['meta']) for k,d in data.items() if d['view'].get('iwe-all') is not None]
 if rows:
  print('\nMain thread times of the distant view itself, ms (median / p99)\n%-20s %15s %15s %15s %15s %15s %8s %9s %9s'%('scenario','all','uploads','drawing','trees, objects','report','workers','draws','SetPass'))
  for k,v,m in rows:
   pair=lambda *names:'%5.2f / %5.2f'%(sum(v[n] for n in names),max(v[n+' p99'] for n in names));print('%-20s %15s %15s %15s %15s %15s %8s %9s %9s'%(k,pair('iwe-all'),pair('iwe-tileUpload','iwe-meshUpload'),pair('iwe-tileDraw','iwe-meshDraw'),pair('iwe-objects'),pair('iwe-report'),number(v['iwe-workers'],0),number(v.get('Draw Calls Count'),0),number(v.get('SetPass Calls Count'),0)))
  print('\nLong pictures (over 1.5 times the median and at least 4 ms more) by cause')
  for k,v,m in rows:print('%-20s %s'%(k,', '.join('%s %d'%(c,n) for c,n in sorted(v['spikes'].items(),key=lambda x:-x[1])) or 'none'))
 base=data.get('cost-complete');parts=[(k,d) for k,d in data.items() if k in COSTS[1:]]
 if base and parts:
  print('\nWhat a part costs: median of the picture with everything (%.2f ms) minus without it. A diagnosis, no result for playing.'%base['view']['median'])
  for k,d in parts:
   why=['the game put its shadows back'] if k=='cost-no-game-shadows' and d['meta'].get('shadowDistance',0)>0 else [];why+=d['doubts']+base['doubts'];gpu=(base['view']['gpu'],d['view']['gpu']);print('%-22s %6.2f ms%s%s'%(k[8:],base['view']['median']-d['view']['median'],'' if None in gpu else ', graphics card %.2f ms'%(gpu[0]-gpu[1]),'  NOT VALID: '+', '.join(why) if why else ''))
def share(hits,misses):return '-' if hits is None or misses is None or hits+misses==0 else '%d%%'%round(100*hits/(hits+misses))
def loading(data):
 rows=[(k,d['view'],d['meta']) for k,d in data.items() if d['view'].get('stream')]
 if not rows:return
 print('\nLoading while measuring. missing: part of the time in which a chunk at the edge of the loaded area had only the coarser distant ground\n%-20s %8s %9s %6s %13s %7s %8s %7s %10s %10s %11s %9s %12s'%('scenario','missing','longest','most','backlog/most','busy','of limit','queued','near cache','tile cache','arrays kept','alloc/s','origin moves'))
 for k,v,m in rows:
  s=v['stream'];c=caches(m);tiles=None if c['memoryHits'] is None or c['diskHits'] is None else c['memoryHits']+c['diskHits'];n,longest=v['shifts'];print('%-20s %7.1f%% %8.2fs %6d %6d/%6d %7.1f %7s%% %7d %10s %10s %11s %6.1f MB %12s'%(k,s['missing'],s['longest'],s['missingMost'],s['backlog'],s['backlogMost'],s['busy'],number(s['use'],0),s['queued'],share(c['meshCacheHits'],c['meshCacheMisses']),share(tiles,c['diskMisses']),share(c['meshArraysReused'],c['meshArraysMade']),s['allocated'],'%d'%n+('' if longest is None else ' (%.1f ms)'%longest)))
 print('alloc/s: managed memory of all threads only as far as the game reports it per picture. Near chunks that were missing never left a hole: the distant ground stays until they are ready.')
def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);s=p.add_subparsers(dest='action',required=True)
 for n in ('prepare','cold','remove'):s.add_parser(n)
 c=s.add_parser('client');c.add_argument('renderer',nargs='?',choices=('vulkan','opengl'),default='vulkan');c.add_argument('--size')
 r=s.add_parser('run');r.add_argument('name');r.add_argument('scenarios',nargs='?',default='all');r.add_argument('--limit',type=int,default=3600);q=s.add_parser('report');q.add_argument('names',nargs='+');a=p.parse_args()
 try:
  root,world=target(selected())
  if a.action=='prepare':prepare(root,world)
  elif a.action=='remove':remove(root)
  elif a.action=='client':client(root,a.renderer,a.size)
  elif a.action=='cold':cold(root,world)
  elif a.action=='run':run(root,a.name,list(GROUPS.get(a.scenarios) or a.scenarios.split(',')),a.limit)
  else:
   if len(a.names)>2:raise Problem('One or two runs')
   report([root/'userdata/IWE/Benchmark'/n for n in a.names])
 except Problem as e:sys.exit(str(e))
if __name__=='__main__':main()
