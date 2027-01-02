import concurrent.futures,copy,io,json,os,pathlib,secrets,sys,tempfile,time,unittest
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from core import *
from server import Handler
class Socket:
 def __init__(self,raw):self.input=io.BytesIO(raw);self.output=io.BytesIO()
 def makefile(self,*a,**kw):return self.input
 def sendall(self,data):self.output.write(data)
class TestDashboard(unittest.TestCase):
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.root=private_dir(pathlib.Path(self.tmp.name)/'bridge');self.state=private_dir(pathlib.Path(self.tmp.name)/'state');self.key=secrets.token_bytes(32);atomic_write(self.root/'shared.key',self.key.hex().encode());self.cfg=DEFAULTS|{'Port':8080,'BridgeDirectory':str(self.root),'StateDirectory':str(self.state)};self.audit=Audit(self.state);self.bridge=Bridge(self.cfg,self.audit);self.s=demo_snapshot();self.s.pop('simulation');self.write();self.auth=Auth(self.state)
 def tearDown(self):self.bridge.close();self.tmp.cleanup()
 def write(self):atomic_write(self.root/'snapshot.json',sign(self.s,self.key));self.bridge.refresh()
 def request(self,path,body=None,token=None,csrf=None,origin=True,host='127.0.0.1:8080'):
  headers=['Host: '+host]
  if token:headers.append('Cookie: iwe_session='+token)
  if csrf:headers.append('X-CSRF-Token: '+csrf)
  raw=b'' if body is None else json.dumps(body).encode()
  if body is not None:
   headers+=['Content-Type: application/json','Content-Length: '+str(len(raw))]
   if origin:headers.append('Origin: http://127.0.0.1:8080')
  sock=Socket((('GET' if body is None else 'POST')+' '+path+' HTTP/1.0\r\n'+'\r\n'.join(headers)+'\r\n\r\n').encode()+raw)
  class FakeServer:pass
  server=FakeServer();server.app={'cfg':self.cfg,'auth':self.auth,'audit':self.audit,'bridge':self.bridge};server.app.update(getattr(self,'extra_app',{}));Handler(sock,('127.0.0.1',1),server);head,data=sock.output.getvalue().split(b'\r\n\r\n',1);return int(head.split()[1]),head,data
 def test_discovery_reverifies_and_explicit_path_is_authoritative(self):
  from unittest.mock import patch
  auto=Bridge(self.cfg|{'BridgeDirectory':'','AutoDiscover':True},self.audit)
  with patch.object(auto,'discover',return_value=self.root):
   auto.refresh();self.assertTrue(auto.online());self.assertEqual(auto.root,self.root)
   atomic_write(self.root/'snapshot.json',sign(self.s,secrets.token_bytes(32)));auto.refresh();self.assertFalse(auto.online())
  with patch.object(self.bridge,'discover',side_effect=AssertionError('Explicit paths must not switch')):
   self.write();self.assertTrue(self.bridge.online())
 def test_found_server_keeps_its_last_state_after_the_end(self):
  # As with a real server: its process is gone, so the search finds nothing, but its last signed snapshot tells how it ended.
  from unittest.mock import patch
  auto=Bridge(self.cfg|{'BridgeDirectory':'','AutoDiscover':True},self.audit)
  with patch.object(auto,'discover',return_value=None):
   auto.refresh();self.assertFalse(auto.online());self.assertIn('Keine aktive',auto.status()['reason']);self.assertNotIn('Error',auto.status()['reason'])
  with patch.object(auto,'discover',return_value=self.root):auto.refresh();self.assertTrue(auto.online())
  with patch.object(auto,'discover',return_value=None):
   self.s['online']=False;atomic_write(self.root/'snapshot.json',sign(self.s,self.key));auto.refresh();self.assertFalse(auto.online());self.assertIn('regulär',auto.status()['reason'])
   self.s['online']=True;self.s['utcMs']=now_ms()-20000;atomic_write(self.root/'snapshot.json',sign(self.s,self.key));auto.refresh();self.assertFalse(auto.online());self.assertIn('Heartbeat',auto.status()['reason'])
 def test_stale_vs_stopped_vs_missing(self):
  self.s['utcMs']=now_ms()-20000;self.write();self.assertIn('Heartbeat',self.bridge.status()['reason'])
  self.s['online']=False;self.write();self.assertIn('regulär',self.bridge.status()['reason'])
  (self.root/'snapshot.json').unlink();self.bridge.refresh();self.assertIn('fehlt',self.bridge.status()['reason'])
 def test_data_and_int64(self):
  self.assertTrue(self.bridge.status()['online']);p=self.bridge.players()['players'][2];self.assertEqual(p['globalX'],'9007199254741999');self.assertEqual(self.bridge.world()['regions'][2]['x'],str(9007199254741999//512));self.assertEqual(self.bridge.status()['data']['nativeChunks'],289)
  for v in (9007199254741999,'9223372036854775808','-9223372036854775809','01'):self.assertRaises(ValueError,exact_coordinate,v)
 def test_position_disconnect_shutdown_restart(self):
  self.s['players'][0]['globalX']='1025';self.s['players'][0]['regionX']='2';self.write();self.assertEqual(self.bridge.players()['players'][0]['regionX'],'2');self.s['players']=[];self.write();self.assertEqual(self.bridge.players()['players'],[]);self.s['online']=False;self.write();self.assertFalse(self.bridge.online());self.s['instance']='e'*32;self.s['online']=True;self.write();self.assertTrue(self.bridge.online())
 def test_bad_signature_and_reconnect(self):
  atomic_write(self.root/'snapshot.json',sign(self.s,b'x'*32));self.bridge.refresh();self.assertFalse(self.bridge.online());self.write();self.assertTrue(self.bridge.online());self.s['utcMs']=now_ms()-6000;self.write();self.assertFalse(self.bridge.online())
 def test_health_is_validated_and_never_assumed(self):
  self.assertEqual(self.bridge.status()['health']['state'],'NotReported')
  self.s['health']={'state':'Critical','reason':'persistence-failing','gauges':[{'name':'nativeQueue','value':3}]};self.write();self.assertEqual(self.bridge.status()['health']['reason'],'persistence-failing')
  self.s['utcMs']=now_ms()-20000;self.write();self.assertEqual(self.bridge.status()['health']['state'],'Unknown')
  self.s['utcMs']=now_ms();self.s['health']={'state':'Fine','reason':'x','gauges':[]};self.write();self.assertFalse(self.bridge.online())
 def test_compatibility_is_shown_as_reported_and_never_upgraded(self):
  self.assertIsNone(self.bridge.status()['data'].get('compatibility'))
  good={'status':'CompatibleCandidate','tested':False,'worldAllowed':True,'gameVersion':'3.4.0 b11','components':[{'name':'WorldMap','critical':False,'enabled':False,'state':'Incompatible','reason':'method missing'}]}
  self.s['compatibility']=good;self.write();self.assertEqual(self.bridge.status()['data']['compatibility'],good);self.assertTrue(self.bridge.online())
  for bad in (good|{'tested':True},good|{'status':'Fine'},good|{'components':None},good|{'worldAllowed':'yes'},[]):
   with self.subTest(str(bad)):self.s['compatibility']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_quarantine_release_has_one_fixed_target(self):
  r=self.bridge.submit({'action':'recover_quarantine','target':'IWE_quarantine','confirmed':True});self.assertEqual(verify(private_read(self.root/('request-'+r['id']+'.json')),self.key)['action'],'recover_quarantine')
  for bad in ({'target':'Steam_1'},{'entityId':4},{'confirmed':False}):
   with self.assertRaises(Problem):self.bridge.submit({'action':'recover_quarantine','target':'IWE_quarantine','confirmed':True}|bad)
 def test_farming(self):
  base={'action':'farm_configure','target':'IWE_farming','farmEnabled':True,'farmForestOnly':True,'farmWinterRest':False,'farmFrostDamage':True,'farmSpeed':150,'farmRevision':2,'confirmed':True}
  with self.assertRaises(Problem):self.bridge.submit(base)
  room={'x':-4,'y':61,'z':9,'usable':True,'text':'Gewächshaus dicht','devices':None,'cells':196,'inside':18.5,'outside':-4}
  good={'connected':True,'enabled':False,'active':False,'forestOnly':True,'winterRest':True,'frostDamage':True,'speed':100,'revision':2,'problem':None,'plants':12,'roomCount':1,'causes':[{'text':'Frost','count':3}],'biomes':[{'name':'Schnee','temperature':-8.5,'growth':0,'reason':'Frost'}],'rooms':[room]};self.s['farming']=good;self.write();self.assertEqual(self.bridge.status()['data']['farming'],good)
  r=self.bridge.submit(base);sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual((sent['farmEnabled'],sent['farmWinterRest'],sent['farmSpeed'],sent['farmRevision']),(True,False,150,2));self.assertNotIn('seasonDays',sent)
  for bad in ({'farmSpeed':24},{'farmSpeed':401},{'farmSpeed':True},{'farmSpeed':'100'},{'farmEnabled':1},{'farmRevision':1},{'farmRevision':-1},{'target':'IWE_seasons'},{'confirmed':False},{'entityId':4},{'action':'kick'},{'action':'season_reset'},{'seasonDays':28}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  missing=dict(base);del missing['farmSpeed']
  with self.assertRaises(Problem):self.bridge.submit(missing)
  for bad in (good|{'speed':0},good|{'active':1},good|{'rooms':[room|{'inside':'warm'}]},good|{'rooms':[4]},good|{'rooms':[room]*65},good|{'causes':[{'text':1,'count':1}]},good|{'biomes':None},[]):
   with self.subTest(str(bad)[:60]):self.s['farming']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_climate(self):
  base={'action':'climate_configure','target':'IWE_climate','climateLight':True,'climateNetworks':True,'climateSurvival':False,'climateRevision':4,'confirmed':True}
  with self.assertRaises(Problem):self.bridge.submit(base)
  circuit={'x':4,'y':61,'z':-9,'working':True,'text':'Heizkreis in Betrieb'};body={'name':'Player','state':'kalt','felt':-4.5,'wet':0,'cold':0.25,'heat':0}
  good={'connected':True,'active':True,'light':False,'networks':True,'survival':True,'revision':4,'problem':None,'lamps':2,'networkCount':1,'circuits':[circuit],'bodies':[body]};self.s['climate']=good;self.write();self.assertEqual(self.bridge.status()['data']['climate'],good)
  r=self.bridge.submit(base);sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual(tuple(sent[k] for k in ('climateLight','climateNetworks','climateSurvival','climateRevision')),(True,True,False,4));self.assertNotIn('farmSpeed',sent)
  for bad in ({'climateLight':1},{'climateRevision':3},{'climateRevision':-1},{'climateRevision':True},{'target':'IWE_farming'},{'confirmed':False},{'entityId':4},{'action':'farm_configure'},{'farmSpeed':100},{'seasonDays':28}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  missing=dict(base);del missing['climateSurvival']
  with self.assertRaises(Problem):self.bridge.submit(missing)
  for bad in (good|{'lamps':-1},good|{'light':0},good|{'circuits':[circuit|{'x':1.5}]},good|{'circuits':[circuit]*65},good|{'bodies':[body|{'cold':2}]},good|{'bodies':[body|{'name':None}]},good|{'bodies':None},[]):
   with self.subTest(str(bad)[:60]):self.s['climate']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_weather(self):
  names=('ColdSnap','Heatwave','Drought','HeavyRain','Blizzard','Thunderstorm','DenseFog','DustStorm','ToxicStorm');rule={'enabled':True,'every':14,'shortest':12,'longest':48,'pause':72,'intensity':100,'seasons':13,'biomes':29,'temperature':-12,'rain':-1,'fog':-1,'wind':-1,'storm':False}
  full={'weather'+k[0].upper()+k[1:]:v for k,v in rule.items()};base={'action':'weather_configure','target':'IWE_weather','weatherEvent':'ColdSnap','weatherRevision':4,'confirmed':True}|full
  with self.assertRaises(Problem):self.bridge.submit(base)
  span={'id':'DenseFog','name':'Dichter Nebel','biomes':1,'begin':5,'end':9000,'strength':.5,'admin':True,'cut':False};good={'active':True,'now':100,'revision':4,'problem':None,'events':[{'id':n,'name':n,'effect':'x','stormPossible':False,'wide':True,'next':0,'waiting':None}|rule for n in names],'running':[span],'past':[span]};self.s['weather']=good;self.write();self.assertEqual(self.bridge.status()['data']['weather'],good)
  sent=lambda r:verify(private_read(self.root/('request-'+r['id']+'.json')),self.key)
  got=sent(self.bridge.submit(base));self.assertEqual({k:got[k] for k in full},full)
  start={'action':'weather_start','target':'IWE_weather','weatherEvent':'Blizzard','weatherHours':0,'confirmed':True};end={'action':'weather_end','target':'IWE_weather','weatherEvent':'Blizzard','confirmed':True}
  for bad in ({'weatherEvent':'Storm'},{'weatherEvent':None},{'weatherEvent':['ColdSnap']},{'weatherEvery':0},{'weatherEvery':1001},{'weatherEvery':True},{'weatherShortest':49},{'weatherLongest':721},{'weatherPause':0},{'weatherIntensity':24},{'weatherIntensity':151},{'weatherSeasons':0},{'weatherSeasons':16},{'weatherBiomes':0},{'weatherBiomes':32},{'weatherTemperature':-26},{'weatherTemperature':1.5},{'weatherRain':101},{'weatherFog':61},{'weatherWind':-2},{'weatherEnabled':1},{'weatherStorm':'ja'},{'weatherRevision':3},{'weatherRevision':-1},{'target':'IWE_moon'},{'confirmed':False},{'entityId':1},{'weatherHours':3},{'action':'weather_start'},{'action':'moon_configure'},{'command':'weather rain 1'}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  for body in (start|{'weatherHours':-1},start|{'weatherHours':721},start|{'weatherHours':'2'},start|{'weatherRevision':4},start|{'confirmed':False},end|{'weatherHours':1},end|{'weatherEvent':'x; shutdown'}):
   with self.subTest(str(body)),self.assertRaises(Problem):self.bridge.submit(body)
  for bad in (good|{'events':good['events'][:8]},good|{'running':[span]*10},good|{'past':[span|{'biomes':0}]},good|{'running':[span|{'strength':2}]},good|{'revision':None},good|{'events':[good['events'][0]|{'fog':70}]+good['events'][1:]},good|{'events':['x']*9},[]):
   with self.subTest(str(bad)[:60]):self.s['weather']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_weather_start(self):
  rule={'enabled':False,'every':14,'shortest':12,'longest':48,'pause':72,'intensity':100,'seasons':13,'biomes':29,'temperature':0,'rain':0,'fog':0,'wind':0,'storm':False};from core import WEATHER_EVENTS
  self.s['weather']={'active':True,'now':1,'revision':0,'problem':None,'events':[{'id':n,'name':n,'effect':'x','stormPossible':False,'wide':True,'next':0,'waiting':None}|rule for n in WEATHER_EVENTS],'running':[],'past':[]};self.write()
  r=self.bridge.submit({'action':'weather_start','target':'IWE_weather','weatherEvent':'Blizzard','weatherHours':6,'confirmed':True});sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual((sent['action'],sent['weatherEvent'],sent['weatherHours'],sent['actor']),('weather_start','Blizzard',6,'admin'))
 def test_water(self):
  base={'action':'water_configure','target':'IWE_water','waterEnabled':True,'waterDrought':False,'waterUse':150,'waterRain':2.5,'waterRevision':4,'confirmed':True}
  with self.assertRaises(Problem):self.bridge.submit(base)
  good={'enabled':False,'active':False,'drought':True,'use':100,'rain':3,'revision':4,'problem':None,'networkCount':1,'sprinklers':2,'soils':50,'litres':12.5,'capacity':200,'biomes':[{'name':'Wüste','raining':False,'days':3.2,'factor':.75,'amount':4,'hours':1}],'circuits':[{'x':1,'y':2,'z':3,'working':True,'text':'Wassernetz'}],'species':[{'name':'Mais','biomes':'Kiefernwald','range':'a','best':'b','frost':-2,'water':1.3}]};self.s['water']=good;self.write();self.assertEqual(self.bridge.status()['data']['water'],good)
  r=self.bridge.submit(base);sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual(tuple(sent[k] for k in ('waterEnabled','waterDrought','waterUse','waterRain','waterRevision')),(True,False,150,2.5,4))
  for bad in ({'waterEnabled':1},{'waterDrought':'ja'},{'waterUse':9},{'waterUse':501},{'waterUse':100.5},{'waterUse':True},{'waterRain':0},{'waterRain':51},{'waterRain':'3'},{'waterRain':True},{'waterRevision':3},{'waterRevision':-1},{'target':'IWE_farming'},{'confirmed':False},{'entityId':1},{'action':'farm_configure'},{'moonBreak':3}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  missing=dict(base);del missing['waterRain']
  with self.assertRaises(Problem):self.bridge.submit(missing)
  for bad in (good|{'use':5},good|{'rain':None},good|{'enabled':1},good|{'biomes':[{'name':'x'}]},good|{'circuits':'x'},good|{'litres':-1},good|{'species':[{}]},[]):
   with self.subTest(str(bad)[:60]):self.s['water']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_blood_moon(self):
  base={'action':'moon_configure','target':'IWE_moon','moonMode':'Random','moonInterval':7,'moonMinimum':4,'moonMaximum':10,'moonBreak':3,'moonRevision':2,'confirmed':True}
  with self.assertRaises(Problem):self.bridge.submit(base)
  good={'mode':'Game','interval':7,'minimum':4,'maximum':10,'break':3,'revision':2,'managed':False,'waiting':False,'active':False,'day':12,'hour':9,'next':14,'held':7,'warning':8,'dusk':22,'dawn':4,'enemies':8,'explanation':'Text','forecast':[],'problem':None};self.s['moon']=good;self.write();self.assertEqual(self.bridge.status()['data']['moon'],good)
  r=self.bridge.submit(base);sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual(tuple(sent[k] for k in ('moonMode','moonInterval','moonMinimum','moonMaximum','moonBreak','moonRevision')),('Random',7,4,10,3,2))
  self.bridge.submit(base|{'moonBreak':9});self.bridge.submit(base|{'moonMinimum':10,'moonBreak':0})
  for bad in ({'moonMode':'Sometimes'},{'moonInterval':0},{'moonInterval':7.5},{'moonInterval':True},{'moonMinimum':0},{'moonMinimum':11},{'moonMaximum':10001},{'moonBreak':10},{'moonBreak':-1},{'moonRevision':1},{'moonRevision':-1},{'target':'IWE_seasons'},{'confirmed':False},{'entityId':4},{'action':'kick'},{'action':'season_reset'},{'farmSpeed':100},{'moonCommand':'bloodmoon'}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  with self.assertRaises(Problem) as wrong:self.bridge.submit(base|{'moonMinimum':1,'moonMaximum':3})
  self.assertIn('mindestens 4 Tage Abstand',str(wrong.exception))
  missing=dict(base);del missing['moonBreak']
  with self.assertRaises(Problem):self.bridge.submit(missing)
  for bad in (good|{'next':-1},good|{'mode':'x'},good|{'break':10},good|{'forecast':[0]},good|{'forecast':list(range(1,15))},good|{'managed':1},good|{'warning':30},[]):
   with self.subTest(str(bad)[:60]):self.s['moon']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_seasons(self):
  base={'action':'season_configure','target':'IWE_seasons','seasonsEnabled':True,'seasonDays':28,'seasonRevision':3,'confirmed':True}
  with self.assertRaises(Problem):self.bridge.submit(base)
  good={'state':'Off','enabled':False,'cycleDays':28,'season':'Spring','progress':0,'seasonProgress':0,'dayOfCycle':1,'revision':3,'problem':None};self.s['seasons']=good;self.write();self.assertEqual(self.bridge.status()['data']['seasons'],good)
  r=self.bridge.submit(base);sent=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual((sent['seasonsEnabled'],sent['seasonDays'],sent['seasonRevision']),(True,28,3))
  for action in ('season_reset','season_resync'):self.bridge.submit({'action':action,'target':'IWE_seasons','seasonRevision':3,'confirmed':True})
  for bad in ({'seasonDays':3},{'seasonDays':1001},{'seasonDays':True},{'seasonDays':'28'},{'seasonsEnabled':1},{'seasonRevision':2},{'seasonRevision':-1},{'target':'Steam_1'},{'confirmed':False},{'entityId':4},{'action':'season_reset'},{'action':'kick'}):
   with self.subTest(str(bad)),self.assertRaises(Problem):self.bridge.submit(base|bad)
  for bad in (good|{'enabled':True},good|{'season':'Monsoon'},good|{'progress':2},good|{'cycleDays':0},[]):
   with self.subTest(str(bad)):self.s['seasons']=bad;self.write();self.assertFalse(self.bridge.online())
 def test_permissions_are_queued_not_claimed(self):
  p=self.s['players'][0];r=self.bridge.submit({'action':'set_permission','target':p['platformId'],'entityId':p['entityId'],'permissionLevel':0,'confirmed':True});command=verify(private_read(self.root/('request-'+r['id']+'.json')),self.key);self.assertEqual(command['permissionLevel'],0);self.assertEqual(self.bridge.result(r['id'])['status'],'pending')
  atomic_write(self.root/('result-'+r['id']+'.json'),sign({'id':r['id'],'instance':self.s['instance'],'status':'simulated_verified','success':True},self.key));self.assertTrue(self.bridge.result(r['id'])['success'])
  for level in (0,1000):
   result=self.bridge.submit({'action':'set_permission','target':p['platformId'],'permissionLevel':level,'confirmed':True});self.assertEqual(result['status'],'queued')
 def test_invalid_actions(self):
  base={'action':'set_permission','target':'Steam_123','permissionLevel':0,'confirmed':True}
  for change in ({'target':'Steam_1;quit'},{'permissionLevel':-1},{'permissionLevel':True},{'permissionLevel':1001},{'confirmed':False},{'action':'shell'},{'entityId':-1},{'entityId':888}):
   with self.assertRaises(Problem):self.bridge.submit(base|change)
  self.s['online']=False;self.write()
  with self.assertRaises(Problem):self.bridge.submit(base)
 def test_concurrent_snapshots(self):
  with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
   rows=list(pool.map(lambda _: (self.bridge.refresh(),self.bridge.status(),self.bridge.players()),range(100)))
  self.assertEqual(len(rows),100);self.assertLessEqual(len(self.bridge.logs),1000)
 def test_world_operations_require_session_and_csrf(self):
  from worlds import Worlds
  self.auth.set_password('correct horse battery staple')
  service=Worlds({'WorldStateDirectory':str(self.state/'worlds')},self.bridge,self.audit);self.extra_app={'worlds':service}
  try:
   self.assertEqual(self.request('/api/worlds')[0],401)
   self.assertEqual(self.request('/api/worlds/create',{'name':'NewWorld','seed':'1'})[0],401)
   token,csrf=self.auth.login('correct horse battery staple')
   self.assertEqual(self.request('/api/worlds/schema',token=token)[0],200)
   self.assertEqual(self.request('/api/world-preview',{'seed':'1'},token=token)[0],403)
   self.assertEqual(self.request('/api/worlds/create',{'name':'../save','seed':'1'},token=token,csrf=csrf)[0],400)
   self.assertEqual(self.request('/api/worlds/select',{'id':'not-found'},token=token,csrf=csrf)[0],404)
  finally:service.close()
 def test_server_controls_require_auth_and_csrf(self):
  from worlds import Worlds
  self.auth.set_password('correct horse battery staple')
  service=Worlds({'WorldStateDirectory':str(self.state/'worlds')},self.bridge,self.audit);self.extra_app={'worlds':service}
  try:
   self.assertEqual(self.request('/api/server/settings')[0],401)
   self.assertEqual(self.request('/api/server/restart',{'confirmed':True})[0],401)
   token,csrf=self.auth.login('correct horse battery staple')
   self.assertEqual(self.request('/api/server/restart',{'confirmed':True},token=token)[0],403)
   self.assertEqual(self.request('/api/server/slots',{'maxPlayers':16},token=token)[0],403)
   self.assertEqual(self.request('/api/server/restart',{'confirmed':True,'pid':1},token=token,csrf=csrf)[0],400)
   self.assertEqual(self.request('/api/server/slots',{'maxPlayers':True},token=token,csrf=csrf)[0],400)
   # Ending the server asks for the same session, token and exact fields; without a running server nothing happens.
   for path,body in (('/api/server/stop',{'confirmed':True}),('/api/server/force-stop',{'confirmed':True,'world':'A'})):
    self.assertEqual(self.request(path,body)[0],401);self.assertEqual(self.request(path,body,token=token)[0],403);self.assertEqual(self.request(path,body,token=token,csrf=csrf,origin=False)[0],403);self.assertEqual(self.request(path,{**body,'confirmed':1},token=token,csrf=csrf)[0],400);self.assertEqual(self.request(path,{**body,'pid':1},token=token,csrf=csrf)[0],400);self.assertEqual(self.request(path,body,token=token,csrf=csrf)[0],409)
  finally:service.close()
 def test_maintenance_requires_session_csrf_and_exact_fields(self):
  calls=[]
  class Equipment:
   job=None
   def overview(self):return {'worlds':[]}
   def __getattr__(self,name):return lambda *a:calls.append((name,a)) or {'ok':True}
  class Service:equipment=Equipment()
  self.extra_app={'worlds':Service()};body={'world':'a'*32,'target':'classic','token':'t','name':'Welt'}
  self.assertEqual(self.request('/api/equipment')[0],401);self.assertEqual(self.request('/api/equipment/migrate',body)[0],401);self.auth.set_password('correct horse battery staple');token,csrf=self.auth.login('correct horse battery staple')
  self.assertEqual(self.request('/api/equipment',token=token)[0],200);self.assertEqual(self.request('/api/equipment/migrate',body,token)[0],403);self.assertEqual(self.request('/api/equipment/migrate',body,token,csrf,origin=False)[0],403)
  for path,wrong in (('migrate',{'world':'a'*32}),('migrate',body|{'force':'1'}),('migrate',body|{'name':True}),('fix',{'world':'x'}),('run',{}),('snapshots',{}),('back',body)):self.assertEqual(self.request('/api/equipment/'+path,wrong,token,csrf)[0],400,path)
  self.assertEqual(calls,[]);self.assertEqual(self.request('/api/equipment/migrate',body,token,csrf)[0],202);self.assertEqual(calls,[('migrate',('a'*32,'classic','t','Welt'))])
 def test_status_without_history_and_fixed_files(self):
  self.auth.set_password('correct horse battery staple');token,_=self.auth.login('correct horse battery staple');self.extra_app={'worlds':None};full,small=(json.loads(self.request(p,token=token)[2]) for p in ('/api/status','/api/status?history=0'))
  self.assertEqual({k:{n:x for n,x in v.items() if n!='history'} for k,v in full['metrics'].items()},small['metrics']);self.assertEqual(self.request('/api/status?history=0')[0],401)
  for path in ('/../core.py','/core.py','/scroll.js','/web/app.js'):self.assertIn(self.request(path)[0],(401,404),path)
 def test_rebind_discards_old_terminal_and_snapshot(self):
  self.bridge.refresh();self.assertTrue(self.bridge.data)
  self.bridge.rebind(self.state/'new-instance')
  self.assertIsNone(self.bridge.data);self.assertIsNone(self.bridge.key);self.assertIsNone(self.bridge.signature);self.assertEqual(list(self.bridge.logs),[]);self.assertFalse(self.bridge.online())
 def test_delayed_autodiscovery_cannot_overwrite_rebind(self):
  from unittest.mock import patch
  old=self.bridge.root;new=self.state/'new-instance';self.bridge.cfg['BridgeDirectory']='';self.bridge.cfg['AutoDiscover']=True
  def delayed():self.bridge.rebind(new);return old
  with patch.object(self.bridge,'discover',side_effect=delayed):self.bridge.refresh()
  self.assertEqual(self.bridge.root,new);self.assertIsNone(self.bridge.data);self.assertEqual(list(self.bridge.logs),[])
 def test_delayed_old_snapshot_is_discarded_after_rebind(self):
  from unittest.mock import patch
  import core
  old=self.bridge.root;new=self.state/'new-instance';read=core.private_read
  def delayed(path,*args):
   if path==old/'snapshot.json':self.bridge.rebind(new)
   return read(path,*args)
  with patch('core.private_read',side_effect=delayed):self.bridge.refresh()
  self.assertEqual(self.bridge.root,new);self.assertIsNone(self.bridge.data);self.assertIsNone(self.bridge.key);self.assertEqual(list(self.bridge.logs),[])
 def test_auth_http_csrf_and_host(self):
  self.auth.set_password('correct horse battery staple')
  self.assertEqual(self.request('/api/status')[0],401)
  self.assertEqual(self.request('/api/login',{'password':'wrong'})[0],401)
  code,head,raw=self.request('/api/login',{'password':'correct horse battery staple'});self.assertEqual(code,200);self.assertIn(b'HttpOnly; SameSite=Strict',head);token=head.split(b'iwe_session=')[1].split(b';')[0].decode();csrf=json.loads(raw)['csrf']
  self.assertEqual(self.request('/api/status',token=token)[0],200)
  self.assertEqual(self.request('/api/logout',{},token=token)[0],403)
  self.assertEqual(self.request('/api/logout',{},token=token,csrf=csrf,origin=False)[0],403)
  self.assertEqual(self.request('/api/status',token=token,host='evil.example')[0],403)
  self.assertEqual(self.request('/api/logout',{},token=token,csrf=csrf)[0],200)
  self.assertEqual(self.request('/api/status',token=token)[0],401)
  self.assertNotIn('correct horse', (self.state/'audit.jsonl').read_text())
 def test_rate_limit(self):
  self.auth.set_password('correct horse battery staple')
  for _ in range(5):
   with self.assertRaises(Problem):self.auth.login('incorrect')
  with self.assertRaises(Problem) as c:self.auth.login('correct horse battery staple')
  self.assertEqual(c.exception.status,429)
 def test_private_files(self):
  os.chmod(self.root/'snapshot.json',0o644);self.bridge.refresh();self.assertFalse(self.bridge.online());os.chmod(self.root/'snapshot.json',0o600)
  path=self.root/'link';path.symlink_to(self.root/'snapshot.json');self.assertRaises(OSError,private_read,path)
 def test_export_redaction(self):
  self.s['logs'][0]['message']='password=hidden token="secret" Authorization: Bearer abc Steam_123';self.write();raw=json.dumps(diagnostic_export(self.bridge));self.assertNotIn('hidden',raw);self.assertNotIn('Bearer abc',raw);self.assertNotIn('Steam_123',raw)
  for text in ('password="words with spaces"', '"Authorization": "Bearer xyz"'):
   clean=redact_text(text);self.assertNotIn('words',clean);self.assertNotIn('xyz',clean)
 def test_demo_explicit_readonly(self):
  b=Bridge(self.cfg|{'DemoMode':True},self.audit);b.refresh();self.assertTrue(b.status()['simulation']);self.assertTrue(b.online())
  with self.assertRaises(Problem):b.submit({'action':'set_permission','target':'Steam_123','permissionLevel':0,'confirmed':True})
 def test_history_bounds_and_log_dedup(self):
  self.bridge.refresh();self.bridge.refresh();self.assertEqual(len(self.bridge.logs),1)
  for i in range(2200):
   self.s['logs']=[{'id':str(i),'utcMs':now_ms(),'message':'captureMs=2','level':'INFO','component':'TEST'}];self.bridge._accept(self.s)
  self.assertLessEqual(len(self.bridge.metrics['captureMs']),2048);self.assertLessEqual(len(self.bridge.logs),1000)
 def test_generation_metrics_use_measured_logs(self):
  self.s['logs']=[{'id':'generation','utcMs':now_ms(),'message':'nativeTerrainMs=12.5 nativeChunksProduced=1 generationQueueMs=4 logicalTerrainMs=8 generationPersistMs=2 nativeSaveRequestMs=3','level':'INFO','component':'TERRAIN_NATIVE_METRIC'}];self.write();m=self.bridge.status()['metrics'];self.assertEqual(m['nativeTerrainMs']['current'],12.5);self.assertEqual(m['generationQueueMs']['current'],4);self.assertEqual(m['nativeChunksProduced']['samples'],1)
  self.assertIsNone(m['nativeChunksProduced']['observedRatePerSecond']);stamp=now_ms();self.bridge.metrics['nativeChunksProduced'].clear();self.bridge.metrics['nativeChunksProduced'].extend([(stamp-2000,1),(stamp,1)]);self.assertEqual(self.bridge.status()['metrics']['nativeChunksProduced']['observedRatePerSecond'],.5)
 def test_coherent_biome_and_generation_telemetry(self):
  self.s['logs']=[{'id':'coherent','utcMs':now_ms(),'message':'COHERENT_PLAYER_BIOME entity=171 biome=Snow surface=terrSnow landscape=Mountains','level':'INFO','component':'COHERENT_PLAYER_BIOME'},{'id':'metrics','utcMs':now_ms(),'message':'terrainActiveJobs=1 terrainGeneratedChunks=8 terrainTouchedRegions=2 terrainCacheHits=100 terrainCacheMisses=10 terrainErrors=0','level':'INFO','component':'COHERENT_METRIC'}];self.write();p=self.bridge.players()['players'][0];self.assertEqual(p['terrain']['biome'],'Snow');self.assertEqual(self.bridge.status()['generation']['terrainGeneratedChunks'],8);self.assertIsNone(self.bridge.status()['generation']['lodCacheTiles'])
  self.s['logs']=[{'id':'outside','utcMs':now_ms(),'message':'COHERENT_PLAYER_OUTSIDE entity=171','level':'INFO','component':'COHERENT_PLAYER_OUTSIDE'}];self.write();self.assertIsNone(self.bridge.players()['players'][0]['terrain'])
 def test_outside_bootstrap_counts_use_native_snapshot(self):
  self.s['bootstrapSize']=4096;self.s['chunks']=[{'x':str(x),'z':str(z)} for x,z in [(127,0),(128,0),(-128,0),(-129,0),(0,128),(0,-129)]];self.s['chunkMapTruncated']=True;self.write();d=self.bridge.status()['data']
  self.assertEqual(d['observedOutsideBootstrapChunks'],4);self.assertTrue(d['outsideChunkCountIsLowerBound']);self.assertFalse(d['playableExpansionVerified'])
  self.s['bootstrapSize']=None;self.write();self.assertIsNone(self.bridge.status()['data']['observedOutsideBootstrapChunks'])
 def test_playable_metrics_are_not_survival_acceptance(self):
  self.s['logs']=[{'id':'ready','utcMs':now_ms(),'message':'PLAYABLE_METRIC playableNativeReady=160 playableRequired=160 playableGrantedChunks=0 playableActive=0 playableDenied=4 playableBoundaryOverrides=0 playableRadiationOverrides=0 region4ReadyChunks=25 regionRequiredChunks=1024 state=Ready','level':'INFO','component':'PLAYABLE_METRIC'}];self.write();d=self.bridge.status();self.assertEqual(d['data']['playableCorridorState'],'Ready');self.assertEqual(d['metrics']['playableNativeReady']['current'],160);self.assertEqual(d['metrics']['playableGrantedChunks']['current'],0);self.assertEqual(d['metrics']['region4ReadyChunks']['current'],25);self.assertEqual(d['metrics']['regionRequiredChunks']['current'],1024);self.assertFalse(d['data']['playableExpansionVerified'])
  self.s['instance']='new-playable-instance';self.s['logs']=[];self.write();self.assertIsNone(self.bridge.status()['data']['playableCorridorState'])
 def test_player_bootstrap_half_open_boundary(self):
  self.s['bootstrapSize']=4096;p=self.s['players'][0];self.s['players']=[p];p['globalX']='-2048';p['globalZ']='0';self.write();self.assertEqual(self.bridge.status()['data']['playersOutsideBootstrap'],0);p['globalX']='2048';self.write();self.assertEqual(self.bridge.status()['data']['playersOutsideBootstrap'],1)
 def test_m6_metrics_are_measured_and_not_graphics_proof(self):
  self.s['logs']=[{'id':'m6','utcMs':now_ms(),'message':'M6_METRIC m6Desired=49 m6Ready=25 m6Pending=24 m6Requests=30 m6BoundaryQueries=3 m6WaitingQueries=0 m6RadiationQueries=2 bootstrapUsedForValidity=false','level':'INFO','component':'M6_METRIC'}];self.write();d=self.bridge.status();self.assertEqual(d['metrics']['m6Desired']['current'],49);self.assertEqual(d['metrics']['m6Ready']['current'],25);self.assertEqual(d['metrics']['m6Pending']['current'],24);self.assertFalse(d['data']['playableExpansionVerified'])
 def test_static_and_no_arbitrary_path(self):
  self.assertEqual(self.request('/')[0],200);self.assertEqual(self.request('/../core.py')[0],401)
if __name__=='__main__':unittest.main()
