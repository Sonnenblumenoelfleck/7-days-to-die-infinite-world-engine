#!/usr/bin/env python3
"""Explicit, bounded console operations for verified isolated PP14 native fixtures."""
import argparse,pathlib,re,socket,time,xml.etree.ElementTree as ET
p=argparse.ArgumentParser();p.add_argument('root',type=pathlib.Path);p.add_argument('action',choices=('players','god','teleport','stop'));p.add_argument('coordinates',nargs='*',type=int);a=p.parse_args();root=a.root.resolve();repo=pathlib.Path(__file__).resolve().parents[1]
if root.parent!=repo/'artifacts/integration' or not re.fullmatch(r'(?:managed-[a-f0-9]{32}|pp14-native-[A-Za-z0-9_-]+|pp15-[A-Za-z0-9_-]+)-server',root.name):p.error('Explicit isolated fixture root required')
ident=root.name[8:-7] if root.name.startswith('managed-') else root.name[:-7]
if not all((root/n).is_file() for n in ('.iwe-test-environment','.iwe-benchmark-environment','.iwe-dashboard-native-test')) or (root/'.iwe-dashboard-native-test').read_text().strip()!=ident:p.error('Exact marked PP14 native fixture required')
cfg={n.get('name'):n.get('value') for n in ET.parse(root/'runtime/serverconfig.xml').getroot()};port=int(cfg['TelnetPort']);client=root.with_name(root.name[:-7]+'-client')
def read(s):
 data=b'';deadline=time.monotonic()+1
 while time.monotonic()<deadline:
  try:
   part=s.recv(65536)
   if not part:break
   data+=part
  except socket.timeout:break
 return data.decode(errors='replace')
with socket.create_connection(('127.0.0.1',port),timeout=3) as s:
 s.settimeout(.3);read(s);s.sendall((cfg['TelnetPassword']+'\n').encode());read(s)
 def command(text):s.sendall((text+'\n').encode());return read(s)
 players=command('lp')
 # Never log auth material or unrelated account identifiers.
 print('\n'.join(line for line in players.splitlines() if 'Total of ' in line or 'INF Executing command' in line))
 for line in players.splitlines():
  if 'Lord_Thomas' in line:
   position=re.search(r'pos=(\([^)]*\))',line)
   if position:print('TEST_PLAYER_POSITION '+position.group(1))
 if a.action=='players':raise SystemExit(0)
 if a.action=='stop':
  if 'Total of 0 in the game' not in players:raise SystemExit('Refusing stop while players are present or count is unknown')
  print(command('saveworld'));print(command('shutdown'));raise SystemExit(0)
 if 'Lord_Thomas' not in players:raise SystemExit('Target test player is not connected')
 if a.action=='god':print(command('buffplayer Lord_Thomas god'));raise SystemExit(0)
 if len(a.coordinates)!=3 or any(abs(n)>2000000000 for n in a.coordinates):p.error('Native Int32 test coordinates required')
 heartbeat=client/'logs/fullscreen-heartbeat.txt'
 if not heartbeat.is_file() or time.time()-heartbeat.stat().st_mtime>6 or any(v not in heartbeat.read_text() for v in ('playerReady=True','godBuff=True','menuBackground=False','loadingScreen=False')):raise SystemExit('Fresh visible-world/God heartbeat required before teleport')
 print(command('teleportplayer Lord_Thomas '+' '.join(map(str,a.coordinates))+' n'))
