#!/usr/bin/env python3
"""Fixed God/save/shutdown controls for this marked isolated distance test only."""
import pathlib,sys,json,xml.etree.ElementTree as ET
repo=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(repo/'InfiniteWorld.Admin.Server'));from lifecycle import Lifecycle
root=pathlib.Path(sys.argv[1]).resolve();action=sys.argv[2]
if root.name not in ('pp15-native-square-01-server','pp15-native-square-02-server','pp15-native-square-03-server','pp15-native-square-hydro-01-server') or not root.is_relative_to(repo/'artifacts/releases/client') or not all((root/x).is_file() for x in ('.iwe-test-environment','.iwe-benchmark-environment','logs/native-distance/explicit-test')):raise SystemExit('Exact isolated test root required')
from core import Bridge
bridge=Bridge({'BridgeDirectory':str(root/'userdata/IWE/Admin'),'DemoMode':False,'AutoDiscover':False,'MetricsHistorySeconds':600},None);bridge.refresh()
if not bridge.online():raise SystemExit('Fresh signed native bridge required')
pid=bridge.data['pid']
if Lifecycle.identity(root,pid) is None:raise SystemExit('Native process absent')
cfg={n.get('name'):n.get('value') for n in ET.parse(root/'runtime/serverconfig.xml').getroot()}
if not Lifecycle.owns_port(pid,int(cfg['TelnetPort'])):raise SystemExit('Native console owner mismatch')
if action=='god':
 import socket,time
 def read(s):
  data=b'';until=time.monotonic()+2
  while time.monotonic()<until:
   try:
    part=s.recv(65536)
    if not part:break
    data+=part
   except socket.timeout:break
  return data.decode(errors='replace')
 with socket.create_connection(('127.0.0.1',int(cfg['TelnetPort'])),timeout=3) as s:
  s.settimeout(.5);read(s);s.sendall((cfg['TelnetPassword']+'\n').encode());reply=read(s)
  if 'incorrect' in reply.lower() or 'failed' in reply.lower():raise SystemExit('Authentication failed')
  s.sendall(b'buffplayer Lord_Thomas god\n');read(s)
 print('God command sent; verify fresh client heartbeat')
elif action=='stop':Lifecycle.console(cfg,'saveworld');Lifecycle.console(cfg,'shutdown');print('Save confirmed and graceful shutdown requested')
else:raise SystemExit('Only god/stop accepted')
