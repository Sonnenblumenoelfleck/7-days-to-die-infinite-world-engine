#!/usr/bin/env python3
"""Farming rules from the signed dashboard bridge to a running test server and back. Start it beside tools/test-native-server.sh.
Usage: test-dashboard-farming-native.py TEST_ROOT. Only marked test environments. The rules found at the start are put back."""
import pathlib,sys,tempfile,time
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/'InfiniteWorld.Admin.Server'))
from core import *
root=pathlib.Path(sys.argv[1]).resolve()
if not any((p/'.iwe-test-environment').is_file() for p in (root,root/'runtime',root/'userdata')):raise SystemExit('Marked test environment required.')
state=private_dir(pathlib.Path(tempfile.mkdtemp(prefix='iwe-farming-')));bridge=Bridge(DEFAULTS|{'BridgeDirectory':str(root/'userdata/IWE/Admin')},Audit(state))
def wait(check,text,seconds=10):
 end=time.monotonic()+seconds
 while time.monotonic()<end:
  bridge.refresh();r=check() if bridge.online() else None
  if r:return r
  time.sleep(.2)
 raise SystemExit('FAIL '+text)
def send(**fields):
 ident=bridge.submit(fields|{'confirmed':True})['id'];return wait(lambda:(lambda r:r if r.get('status')!='pending' else None)(bridge.result(ident)),'no answer to '+fields['action'])
def farm():return bridge.data.get('farming') or {}
def rules(v,**change):return {'action':'farm_configure','target':'IWE_farming','farmEnabled':v['enabled'],'farmForestOnly':v['forestOnly'],'farmWinterRest':v['winterRest'],'farmFrostDamage':v['frostDamage'],'farmSpeed':v['speed'],'farmRevision':farm()['revision']}|change
wait(lambda:bridge.data.get('phase')=='world_ready' and farm().get('connected'),'no server with farming',90);before=farm()
assert len(before['biomes'])==5,before
r=send(**rules(before,farmEnabled=True,farmSpeed=175,farmWinterRest=False));assert r.get('success'),r
seen=wait(lambda:farm() if farm()['speed']==175 else None,'new rules not shown');assert seen['enabled'] and not seen['winterRest'] and seen['revision']==before['revision']+1,seen
try:bridge.submit(rules(before,farmRevision=before['revision'],confirmed=True));raise SystemExit('FAIL old revision accepted')
except Problem as e:assert e.args
r=send(**rules(before));assert r.get('success'),r
back=wait(lambda:farm() if farm()['revision']==before['revision']+2 else None,'rules not put back');assert all(back[k]==before[k] for k in ('enabled','forestOnly','winterRest','frostDamage','speed')),back
print('PASS farming rules over the bridge: changed, shown, old revision refused, put back; plants',back['plants'],'rooms',back['roomCount'],'biomes',', '.join('%s %.0f°C %.0f%% %s'%(b['name'],b['temperature'],b['growth']*100,b['reason']) for b in back['biomes']))
def climate():return bridge.data.get('climate') or {}
def switches(v,**change):return {'action':'climate_configure','target':'IWE_climate','climateLight':v['light'],'climateNetworks':v['networks'],'climateSurvival':v['survival'],'climateRevision':climate()['revision']}|change
start=climate();assert start.get('connected'),start
r=send(**switches(start,climateLight=not start['light'],climateSurvival=not start['survival']));assert r.get('success'),r
seen=wait(lambda:climate() if climate()['revision']==start['revision']+1 else None,'new climate rules not shown');assert (seen['light'],seen['networks'],seen['survival'])==(not start['light'],start['networks'],not start['survival']),seen
try:bridge.submit(switches(start,climateRevision=start['revision'],confirmed=True));raise SystemExit('FAIL old climate revision accepted')
except Problem as e:assert e.args
r=send(**switches(start));assert r.get('success'),r
back=wait(lambda:climate() if climate()['revision']==start['revision']+2 else None,'climate rules not put back');assert all(back[k]==start[k] for k in ('light','networks','survival')),back
print('PASS climate switches over the bridge: changed, shown, old revision refused, put back; networks',back['networkCount'],'lamps',back['lamps'])
