#!/usr/bin/env python3
"""Bounded real-input camera check in the exact isolated PP15 test client."""
import pathlib,subprocess,json,time,re
repo=pathlib.Path(__file__).resolve().parents[1];folder=repo/'artifacts/releases/client/20261118T205225Z-40bdb09c/source/artifacts/integration/pp15-native-square-01-client/logs/native-distance';case=repo/'artifacts/analysis/pp15/native-distance-square-01'
windows=[]
for proc in pathlib.Path('/proc').glob('[0-9]*'):
 try:
  args=(proc/'cmdline').read_bytes().split(b'\0')
  if not args or pathlib.Path(args[0].decode()).name!='7DaysToDie.x86_64' or str(folder.parents[1]/'userdata').encode() not in b' '.join(args):continue
  windows=[w for w in subprocess.check_output(['xdotool','search','--onlyvisible','--pid',proc.name],text=True).split() if '7 Days' in subprocess.check_output(['xdotool','getwindowname',w],text=True)]
 except (OSError,subprocess.CalledProcessError):pass
if len(windows)!=1:raise SystemExit('Exact isolated client window required')
subprocess.run(['xdotool','windowactivate','--sync',windows[0]],check=True);records=[]
def sample():
 d=json.loads((folder/'latest.json').read_text());assert d['god'] and not d['menuBackground'] and not d['loadingScreen'];return d
for yaw,pitch in [(n,0) for n in (0,45,90,135,180,225,270,315)]+[(0,n) for n in (-60,-30,30,60)]:
 for attempt in range(3):
  d=sample();x,y,z=map(float,re.findall(r'-?\d+\.\d+',d['rotation']));x=(x+180)%360-180;dyaw=(yaw-y+180)%360-180
  if abs(dyaw)<2 and abs(x-pitch)<2:break
  subprocess.run(['xdotool','mousemove_relative','--',str(round(dyaw/.34)),str(round((pitch-x)/.34))],check=True);time.sleep(3)
 d=sample();entry={'targetYaw':yaw,'targetPitch':pitch,'actual':d['rotation'],'utc':d['utc'],'loaded':d['loaded'],'meshes':d['meshes'],'square':'coverageShape=square' in d['lod'],'noHoles':'uncoveredPlanTiles=0' in d['lod'],'position':d['position'],'renderer':d['renderer'],'width':d['width'],'height':d['height']};records.append(entry);(case/'camera-coverage.json').write_text(json.dumps(records,indent=2));print(entry,flush=True);(folder/'capture').write_text('camera-'+str(yaw)+'-'+str(pitch).replace('-','minus'));time.sleep(3)
assert all(r['square'] and r['noHoles'] for r in records)
