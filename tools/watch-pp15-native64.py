#!/usr/bin/env python3
"""Bounded native64 test watchdog: no process signals or global changes."""
import pathlib,json,time,subprocess
repo=pathlib.Path(__file__).resolve().parents[1];base=repo/'artifacts/releases/client/20261118T213923Z-379a9d16/source/artifacts/integration';client=base/'pp15-native-square-03-client';server=base/'pp15-native-square-03-server';case=repo/'artifacts/analysis/pp15/native-distance-square-01';end=time.monotonic()+1500;records=[];stable=0
while time.monotonic()<end:
 mem={l.split(':')[0]:int(l.split()[1])*1024 for l in pathlib.Path('/proc/meminfo').read_text().splitlines() if l.startswith(('MemAvailable:','MemTotal:','SwapFree:'))};row={'utc':time.time(),**mem}
 for role,root in [('client',client),('server',server)]:
  try:
   data=json.loads((root/'logs/native-distance/latest.json').read_text());row[role]={k:data[k] for k in ('utc','requested','observer','loaded','meshes','meshRadius','completeMeshRadius','leaseCount','requests','god','ram','cpuPercent','fps','p95','p99')}
  except (OSError,ValueError,KeyError):pass
 records.append(row);(case/'native64-resources.json').write_text(json.dumps(records,indent=2))
 if mem['MemAvailable']<8*1024**3:
  (client/'logs/native-distance/finish').write_text('Controlled low-memory safety stop; test incomplete.\n');subprocess.run(['python3',str(repo/'tools/cleanup-iwe-session.py'),'--server-root',str(server),'--output',str(case/'native64-low-memory-cleanup.json')],cwd=repo,timeout=150,check=False);(case/'native64-watch-result.json').write_text(json.dumps({'passed':False,'reason':'MemAvailable below 8 GiB; no force-kill','last':row},indent=2));raise SystemExit(2)
 c=row.get('client',{});s=row.get('server',{});ready=c.get('observer')==64 and c.get('god') and c.get('loaded',0)>=16000 and c.get('meshes',0)>=15000 and c.get('meshRadius',0)>=61 and s.get('leaseCount',0)>=16000
 stable=stable+1 if ready else 0
 if stable>=10:(case/'native64-watch-result.json').write_text(json.dumps({'passed':True,'criterion':'received>=16000 mesh>=15000 radius>=61 for 20 seconds; native halo retained','last':row},indent=2));print('Native64 completion thresholds reached; inspect visible frame before acceptance',flush=True);raise SystemExit()
 time.sleep(2)
(case/'native64-watch-result.json').write_text(json.dumps({'passed':False,'reason':'25-minute controlled timeout; no completion claimed','last':records[-1]},indent=2));(client/'logs/native-distance/finish').write_text('Controlled test timeout\n');subprocess.run(['python3',str(repo/'tools/cleanup-iwe-session.py'),'--server-root',str(server),'--output',str(case/'native64-timeout-cleanup.json')],cwd=repo,timeout=150,check=False)
