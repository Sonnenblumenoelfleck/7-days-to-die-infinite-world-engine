#!/usr/bin/env python3
"""Ends the real dedicated server with the shutdown of the dashboard, twice, with a start of the same world in between.

  python3 tools/test-dashboard-stop-native.py --world NAME     world of an earlier tools/test-native-server.sh run

The dashboard code finds, saves and ends the process by itself. No client takes part; the browser page is not tested here.
"""
import argparse,json,pathlib,sys,tempfile,time
from unittest.mock import Mock
REPO=pathlib.Path(__file__).resolve().parent.parent;sys.path[:0]=[str(REPO/'tools'),str(REPO/'InfiniteWorld.Admin.Server')]
import native_server as native
from lifecycle import Lifecycle
from core import Problem
import xml.etree.ElementTree as ET
class NativeLifecycle(Lifecycle):
 # The test server gets free ports in a configuration of its own.
 @staticmethod
 def config(root):
  path=root/'runtime/native-serverconfig.xml';tree=ET.parse(path);return path,tree,{e.get('name'):e.get('value') for e in tree.getroot()}
def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);p.add_argument('--world',required=True);p.add_argument('--work',default='~/7dtd-development/iwe-native');p.add_argument('--server',default='~/7dtd-development/server-b10');a=p.parse_args()
 work=native.Work(a.work,a.server);work.build();root=work.worlds/(a.world+'-server')
 if not root.is_dir():raise SystemExit('unknown world '+a.world)
 work.update(root);regions=lambda:sorted((f.relative_to(root).as_posix(),f.stat().st_size) for f in (root/'userdata/Saves').rglob('*') if f.is_file() and 'layer' not in f.name);began=time.strftime('%Y%m%d-%H%M%S');failed=[]
 for cycle in (1,2):
  with tempfile.TemporaryDirectory() as state,native.Server(work,root,'stop-%s-%d'%(began,cycle)) as server:
   server.ready();worlds=Mock();worlds.root=pathlib.Path(state);worlds.process=None;worlds.bridge.online.return_value=False;worlds.bridge.cfg={};worlds.list.return_value={'worlds':[{'name':a.world,'root':str(root),'worldId':a.world,'compatible':True}]}
   control=NativeLifecycle(worlds);at=time.monotonic();control.stop();refused=False
   try:control.stop()
   except Problem:refused=True
   states=[]
   while control.lock.locked():
    if control.job['state'] not in states:states.append(control.job['state'])
    time.sleep(.05)
   job=control.job;ok=job['state']=='Stopped' and job['clean'] and not job['forced'] and server.process.wait(5)==0 and refused and not control.can_stop();files=regions()
   print(json.dumps({'cycle':cycle,'ok':ok,'startSeconds':server.start_seconds,'stopSeconds':round(time.monotonic()-at,1),'states':states+[job['state']],'secondRequestRefused':refused,'saveFiles':len(files),'error':job['error']}),flush=True)
   if not ok or not files:failed.append(cycle)
 print('PASS dashboard shutdown with the real server, without client' if not failed else 'FAIL');return 1 if failed else 0
if __name__=='__main__':sys.exit(main())
