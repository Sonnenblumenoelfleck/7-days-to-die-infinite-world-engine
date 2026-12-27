import json,pathlib,sys,tempfile,time,unittest
from unittest.mock import patch
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from core import Audit,Problem,private_dir
from worlds import Worlds,native_creation_error
class Bridge:
 root=None
 cfg={}
 def online(self):return False
class TestWorlds(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.temp.name);self.service=Worlds({'WorldStateDirectory':str(self.root/'state')},Bridge(),Audit(private_dir(self.root/'audit')))
 def tearDown(self):self.service.close();self.temp.cleanup()
 def test_native_creation_error_preserves_root_cause(self):
  text='2026-11-15T18:48:56 1.445 EXC M8 generator implementation/profile mismatch; new world required.\nWORLD_START_FAILED: required adapters unavailable'
  error=native_creation_error(text)
  self.assertIn('M8 generator implementation/profile mismatch',error)
  self.assertIn('WORLD_START_FAILED',error)
  self.assertLessEqual(len(native_creation_error(text*1000)),3024)
 def test_actual_schema_canonical_validation_and_preview(self):
  schema=self.service.schema();self.assertGreaterEqual(len(schema['schema']),20)
  draft=self.service.draft({'seed':'414141','options':{'treeDensity':75}});actual=self.service.tool(dict(draft,op='validate'));self.assertIn('treeDensity:75',actual['options'])
  first=self.service.preview({'seed':'414141','x':'-1','z':'-1','level':0})
  for _ in range(150):
   result=self.service.result(first['id'])
   if result['state'] in ('Ready','Failed'):break
   time.sleep(.05)
  self.assertEqual(result['state'],'Ready',result.get('error'));self.assertEqual(result['data']['source'],'shared-native-world-planner');self.assertEqual(len(result['data']['pixels']),1024)
  again=self.service.preview({'seed':'414141','x':'-1','z':'-1','level':0});self.assertTrue(again['cacheHit']);self.assertEqual(again['data'],result['data'])
 def test_reject_untrusted_configuration(self):
  for patching in ({'seed':'9;shutdown'},{'seed':'9223372036854775807'},{'seed':True},{'options':{'madeUpSlider':1}},{'options':{'treeDensity':True}},{'options':{'treeDensity':201}},{'sizes':'100,0,0,0,1'},{'shape':'../../etc'},{'bootstrapSize':8192}):
   with self.assertRaises(Problem):self.service.draft({'seed':'1'}|patching)
  for name in ('../world','a/b','ab',' world','a'*49):
   with self.assertRaises(Problem):self.service.create({'name':name,'seed':'1'})
 def test_traders_are_optional_validated_and_part_of_the_world(self):
  fixture=(pathlib.Path(__file__).resolve().parents[2]/'tools/trader-fixtures/catalogue.txt').read_text();base={'seed':'7','shape':'natural-v1'};wanted={'density':'normal','starter':True,'quests':True}
  plain=self.service.draft(base);self.assertNotIn('traders',plain);self.assertEqual(plain,self.service.draft(dict(base,traders=None)))
  self.service.trader_catalogue=lambda:{'error':'no trader place'}
  with self.assertRaises(Problem):self.service.draft(dict(base,traders=wanted))
  self.service.trader_catalogue=lambda:{'text':fixture,'count':6};draft=self.service.draft(dict(base,traders=wanted));self.assertEqual(draft['traders'],'normal;starter=1;quests=1')
  for bad in ({},dict(wanted,density='all'),dict(wanted,starter=1),dict(wanted,more=1),'normal'):
   with self.assertRaises(Problem):self.service.draft(dict(base,traders=bad))
  a=self.service.tool(dict(plain,op='validate'));b=self.service.tool(dict(draft,op='validate'));c=self.service.tool(dict(self.service.draft(dict(base,traders=dict(wanted,density='many'))),op='validate'))
  self.assertEqual(len({a['fingerprint'],b['fingerprint'],c['fingerprint']}),3);self.assertEqual((a['traders'],b['traders']),('','normal;starter=1;quests=1'))
  view=self.service.tool(dict(draft,op='preview',level=5,x='0',z='-1',quests=True),timeout=120);self.assertEqual(sum(t['starter'] for t in view['traders']),1);self.assertTrue(view['questPlaces']);self.assertTrue(all(1<=q['tier']<=5 and q['kinds'] for q in view['questPlaces']))
  none=self.service.tool(dict(plain,op='preview',level=3,x='0',z='0'),timeout=120);self.assertEqual((none['traders'],none['questPlaces']),([],[]))
 def test_preview_int64_and_queue_bound(self):
  for value in ('9223372036854775808','-9223372036854775809','01','1.2',1):
   with self.assertRaises(Problem):self.service.preview({'seed':'1','x':value})
  with patch.object(self.service.preview_pool,'submit'):
   for i in range(8):self.service.preview({'seed':'1','x':str(i)})
   with self.assertRaises(Problem) as error:self.service.preview({'seed':'1','x':'8'})
   self.assertEqual(error.exception.status,429)
 def test_start_never_stops_active_server(self):
  self.service.bridge.online=lambda:True
  with patch.object(self.service,'selected',return_value={'id':'a'*32}),patch('worlds.subprocess.Popen') as launch:
   with self.assertRaises(Problem):self.service.start()
   launch.assert_not_called()
 def test_damaged_state_files_do_not_prevent_the_start(self):
  state=self.root/'state';bad=('[]','null','7','"x"','{"id":5}','{"state":"Ready"}','','{')
  for i,text in enumerate(bad):(state/('job-%032x.json'%i)).write_text(text);(state/('world-%032x.json'%i)).write_text(text)
  for text in bad:
   (state/'server-lifecycle.json').write_text(text);other=Worlds({'WorldStateDirectory':str(state)},Bridge(),Audit(private_dir(self.root/'audit')))
   try:self.assertIn(other.lifecycle.job.get('state'),(None,'Failed','Ready'));self.assertIsInstance(other.list()['worlds'],list)
   finally:other.close()
  self.assertEqual((state/('job-%032x.json'%0)).read_text(),'[]')
 def test_damaged_selection_and_failing_preview(self):
  path=self.service.root/'selected.json'
  for text in ('{"id":','[]','{}'):
   path.write_text(text)
   with self.assertRaises(Problem):self.service.selected()
   self.service.list_at=0;self.service.list_cache=None;self.assertIsNone(self.service.list()['selected'])
  path.unlink()
  with patch.object(self.service.preview_pool,'submit'):job=self.service.preview({'seed':'1'})
  live=self.service.jobs[job['id']]
  with patch.object(self.service,'tool',side_effect=RuntimeError('injected')),self.assertRaises(RuntimeError):self.service.preview_worker(live,{})
  self.assertEqual(live['state'],'Failed')
 def test_select_unknown_and_cancel(self):
  with self.assertRaises(Problem):self.service.select('not-a-world')
  with patch.object(self.service.preview_pool,'submit'):
   job=self.service.preview({'seed':'1'});result=self.service.cancel(job['id']);self.assertEqual(result['state'],'Cancelled')
 def test_configuration_changes_have_distinct_preview_identity(self):
  with patch.object(self.service.preview_pool,'submit'):
   one=self.service.preview({'seed':'1','options':{'treeDensity':20}});two=self.service.preview({'seed':'1','options':{'treeDensity':30}})
   self.assertNotEqual(one['id'],two['id'])
if __name__=='__main__':unittest.main()
