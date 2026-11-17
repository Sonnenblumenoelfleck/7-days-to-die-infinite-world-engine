#!/usr/bin/env python3
"""Save/stop explicit verified IWE session roots; stop only exact Dashboard PIDs."""
import argparse,json,os,pathlib,re,signal,socket,sys,time
REPO=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(REPO/'InfiniteWorld.Admin.Server'))
from lifecycle import Lifecycle
from core import Bridge
p=argparse.ArgumentParser();p.add_argument('--server-root',action='append',type=pathlib.Path,default=[]);p.add_argument('--dashboard-pid',action='append',type=int,default=[]);p.add_argument('--output',type=pathlib.Path,required=True);a=p.parse_args();results=[]
for root in a.server_root:
 root=root.resolve();result={'root':str(root),'stopped':False}
 try:
  if REPO/'artifacts' not in root.parents or not (root/'.iwe-test-environment').is_file():raise ValueError('Explicit marked IWE session root required')
  bridge=Bridge({'BridgeDirectory':str(root/'userdata/IWE/Admin'),'DemoMode':False,'AutoDiscover':False,'MetricsHistorySeconds':600},None);bridge.refresh()
  if not bridge.online():raise ValueError('Fresh signed native Bridge is unavailable; no process stopped')
  pid=bridge.data['pid'];identity=Lifecycle.identity(root,pid)
  if not identity:raise ValueError('Server is already absent')
  _,_,cfg=Lifecycle.config(root)
  if cfg.get('TelnetEnabled','').lower()!='true' or not Lifecycle.owns_port(pid,int(cfg['TelnetPort'])):raise ValueError('Native console listener is not owned by this server')
  # The same reviewed synchronous native SaveWorld/Shutdown path as Dashboard.
  Lifecycle.console(cfg,'saveworld');Lifecycle.console(cfg,'shutdown');deadline=time.monotonic()+120
  while Lifecycle.identity(root,pid)==identity:
   if time.monotonic()>deadline:raise TimeoutError('Graceful shutdown did not finish; no signal fallback')
   time.sleep(.5)
  result.update(stopped=True,pid=pid,saved=True,forced=False)
 except Exception as e:result['error']=str(e)
 results.append(result);print(json.dumps(result),flush=True)
for pid in a.dashboard_pid:
 result={'dashboardPid':pid,'stopped':False}
 try:
  proc=pathlib.Path('/proc')/str(pid)
  if proc.stat().st_uid!=os.getuid():raise ValueError('Dashboard process has another owner')
  args=(proc/'cmdline').read_bytes().decode().split('\0');expected=REPO/'InfiniteWorld.Admin.Server/server.py'
  if not any(pathlib.Path(v).resolve()==expected for v in args if v.endswith('server.py')):raise ValueError('PID is not this repository Dashboard')
  start=(proc/'stat').read_text().rsplit(')',1)[1].split()[19];os.kill(pid,signal.SIGINT);deadline=time.monotonic()+30
  while proc.exists():
   fields=(proc/'stat').read_text().rsplit(')',1)[1].split()
   if fields[0]=='Z' or fields[19]!=start:break
   if time.monotonic()>deadline:raise TimeoutError('Dashboard did not finish; no force kill')
   time.sleep(.25)
  result.update(stopped=True,forced=False)
 except FileNotFoundError:result.update(stopped=True,alreadyAbsent=True)
 except Exception as e:result['error']=str(e)
 results.append(result);print(json.dumps(result),flush=True)
a.output.parent.mkdir(parents=True,exist_ok=True)
with a.output.open('x') as stream:json.dump({'results':results,'passed':all(r['stopped'] for r in results)},stream,indent=2)
if not all(r['stopped'] for r in results):raise SystemExit(1)
