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
def water():return bridge.data.get('water') or {}
def irrigation(v,**change):return {'action':'water_configure','target':'IWE_water','waterEnabled':v['enabled'],'waterDrought':v['drought'],'waterUse':v['use'],'waterRain':v['rain'],'waterRevision':water()['revision']}|change
start=water();assert len(start['biomes']) in (0,5) and len(start['species'])>=10,start
r=send(**irrigation(start,waterEnabled=True,waterUse=130,waterRain=4.5));assert r.get('success'),r
seen=wait(lambda:water() if water()['use']==130 else None,'new irrigation rules not shown');assert seen['enabled'] and seen['rain']==4.5 and farm()['speed']==before['speed'],seen
r=send(**rules(before));assert r.get('success'),r;seen=wait(lambda:water() if water()['revision']==start['revision']+2 else None,'farming rules not shown');assert seen['use']==130 and seen['enabled'],('farming settings changed the irrigation',seen)
r=send(**irrigation(start));assert r.get('success'),r
back=wait(lambda:water() if water()['revision']==start['revision']+3 else None,'irrigation rules not put back');assert all(back[k]==start[k] for k in ('enabled','drought','use','rain')),back
print('PASS irrigation rules over the bridge: changed, shown, kept beside the farming rules, put back; networks',back['networkCount'])
def moon():return bridge.data.get('moon') or {}
def plan(v,**change):return {'action':'moon_configure','target':'IWE_moon','moonMode':v['mode'],'moonInterval':v['interval'],'moonMinimum':v['minimum'],'moonMaximum':v['maximum'],'moonBreak':v['break'],'moonRevision':moon()['revision']}|change
start=moon();assert start,'no blood moon plan'
r=send(**plan(start,moonMode='Random',moonMinimum=4,moonMaximum=10,moonBreak=3));assert r.get('success'),r
seen=wait(lambda:moon() if moon()['revision']==start['revision']+1 else None,'new plan not shown');assert seen['managed'] and (seen['waiting'] or seen['day']<=seen['next']<=seen['day']+10) and all(4<=b-a<=10 for a,b in zip(seen['forecast'],seen['forecast'][1:])),seen
r=send(**plan(start));assert r.get('success'),r;wait(lambda:moon()['mode']==start['mode'],'plan not put back')
print('PASS blood moon plan over the bridge: random plan shown with its calendar',seen['forecast'][:5],'and put back')
def weather():return bridge.data.get('weather') or {}
def event(name):return next(e for e in weather()['events'] if e['id']==name)
def setting(name,**change):
 e=event(name)|change;return {'action':'weather_configure','target':'IWE_weather','weatherEvent':name,'weatherRevision':weather()['revision']}|{weather_name(k):e[k] for k in WEATHER_RULE}
assert weather() and len(weather()['events'])==9,weather();first=weather()['revision'];old=event('Heatwave')
r=send(**setting('Heatwave',enabled=True,shortest=30,longest=40,temperature=14));assert r.get('success'),r
seen=wait(lambda:event('Heatwave') if weather()['revision']==first+1 else None,'new weather settings not shown');assert seen['enabled'] and seen['temperature']==14 and (seen['next']>0 or not weather()['active']),seen
r=send(**setting('Heatwave',**{k:old[k] for k in WEATHER_RULE}));assert r.get('success'),r;wait(lambda:weather()['revision']==first+2 and event('Heatwave')['temperature']==old['temperature'],'weather settings not put back')
if weather()['active'] and not weather()['running']:
 r=send(action='weather_start',target='IWE_weather',weatherEvent='DenseFog',weatherHours=5)
 if r.get('success'):
  run=wait(lambda:weather()['running'],'started event not shown');assert run[0]['id']=='DenseFog' and run[0]['end']-run[0]['begin']==5000 and run[0]['admin'],run
  again=send(action='weather_start',target='IWE_weather',weatherEvent='DenseFog',weatherHours=5);assert not again.get('success'),again
  r=send(action='weather_end',target='IWE_weather',weatherEvent='DenseFog');assert r.get('success'),r;wait(lambda:not weather()['running'],'ended event still runs',60)
  print('PASS extreme weather over the bridge: settings changed and put back, fog started, refused twice, ended:',r['message'])
 else:print('PASS extreme weather over the bridge: settings changed and put back; start refused with the reason:',r.get('message'))
else:print('PASS extreme weather over the bridge: settings changed and put back; no start, because something else runs or the seasons are off')
