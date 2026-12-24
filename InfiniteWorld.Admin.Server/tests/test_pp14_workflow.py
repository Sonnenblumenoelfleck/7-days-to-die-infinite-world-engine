import hashlib,json,pathlib,sys,tempfile,unittest
from unittest.mock import patch,MagicMock
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from worlds import Worlds,creation_progress,native_creation_error
from core import Audit,Problem,private_dir
class Bridge:
 root=None
 def online(self):return False
class Workflow(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.repo=pathlib.Path(self.temp.name);self.patch=patch('worlds.REPO',self.repo);self.patch.start();self.state=self.repo/'state';self.service=Worlds({'WorldStateDirectory':str(self.state)},Bridge(),Audit(private_dir(self.repo/'audit')));self.service.schema=lambda:{'terrain':'terrain','generation':'latest','build':'new'}
 def tearDown(self):self.service.close();self.patch.stop();self.temp.cleanup()
 def pair(self,prefix='isolated'):
  s=self.repo/'artifacts/integration'/(prefix+'-server');c=s.with_name(prefix+'-client')
  identity=self.repo/'InfiniteWorld.Core/BuildIdentity.Generated.cs';identity.parent.mkdir(exist_ok=True);identity.write_text('Id="old";AdvancedGenerationId="oldgen";')
  for root,role in ((s,'server'),(c,'client')):
   root.mkdir(parents=True);(root/'.iwe-world').write_text('IWE-WORLD-1\nid=real-world-id\nseed=123\nprofile=profile\nimplementation=terrain\ncreatedUtc=2026\nsize=1024\n');(root/'.iwe-coherent-profile').write_text('IWE-COHERENT-2\nshape=balanced-v2\n');(root/'.iwe-advanced-profile').write_text('version=PP14-test\nimplementation=oldgen\n')
   for mod in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
    folder=root/'runtime/Mods'/mod;folder.mkdir(parents=True);(folder/'IWE.Package.json').write_text(json.dumps({'modBuild':'old','role':role}))
  (s/'logs').mkdir();(s/'logs/bootstrap-first-result.json').write_text(json.dumps({'exit_code':0,'interrupted':False,'missing_markers':[],'iwe_errors':[]}));return s,c
 def test_progress_reports_real_phases(self):
  self.assertEqual(creation_progress('')[0],1)
  self.assertEqual(creation_progress('IWE_BOOTSTRAP_PROGRESS percent=50')[0],37)
  self.assertEqual(creation_progress('IWE_BOOTSTRAP_PROGRESS percent=100\nIWE_BOOTSTRAP_RASTERS_READY')[0],70)
  self.assertEqual(creation_progress('', 'initializing')[0],85)
  self.assertEqual(creation_progress('', 'SESSION_READY')[0],92)
 def test_native_hook_error_is_visible(self):
  message=native_creation_error(' EXC Patch token/signature not reviewed for b10\n ERR Failed initializing ModAPI instance')
  self.assertIn('Patch token/signature',message);self.assertIn('Failed initializing',message)
 def test_discovery_import_selection_preserve_world(self):
  s,c=self.pair();before={str(p):p.read_bytes() for root in (s,c) for p in root.rglob('*') if p.is_file()};world=self.service.list()['worlds'][0]
  self.assertTrue(world['compatible']);self.assertFalse(world['latestCompatible']);self.assertEqual(world['serverBuild'],'old');self.assertFalse(world['registered'])
  imported=self.service.import_world(world['id']);self.assertFalse(imported['filesMoved']);self.assertTrue(self.service.list()['worlds'][0]['registered']);selection=self.service.select(world['id']);self.assertEqual(selection['root'],str(s));self.assertEqual(selection['clientRoot'],str(c));self.assertEqual(before,{str(p):p.read_bytes() for root in (s,c) for p in root.rglob('*') if p.is_file()})
 def test_incomplete_and_mismatched_worlds_are_visible_not_selectable(self):
  s,c=self.pair();(c/'.iwe-world').unlink();world=self.service.list()['worlds'][0];self.assertFalse(world['compatible']);self.assertIn('Client fehlt',' '.join(world['compatibilityReasons']))
  with self.assertRaises(Problem):self.service.import_world(world['id'])
  with self.assertRaises(Problem):self.service.select(world['id'])
 def test_natural_world_uses_its_own_generator_identity(self):
  s,c=self.pair();identity=self.repo/'InfiniteWorld.Core/BuildIdentity.Generated.cs';identity.write_text('Id="old";AdvancedGenerationId="oldgen";NaturalGenerationId="natgen";')
  for root in (s,c):
   (root/'.iwe-coherent-profile').write_text('IWE-COHERENT-2\nshape=natural-v1\n');(root/'.iwe-advanced-profile').write_text('version=natural-terrain-v1\nimplementation=natgen\n')
   for mod in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):(root/'runtime/Mods'/mod/'IWE.Package.json').write_text(json.dumps({'modBuild':'new','role':'server' if root==s else 'client'}))
  self.service.schema=lambda:{'terrain':'terrain','generation':'oldgen','naturalGeneration':'natgen','build':'new'};identity.write_text('Id="new";AdvancedGenerationId="oldgen";NaturalGenerationId="natgen";')
  world=self.service.list()['worlds'][0];self.assertTrue(world['compatible'],world['compatibilityReasons']);self.assertTrue(world['latestCompatible'])
  # A changed natural generator must not open the world, whatever the release id says.
  self.service.schema=lambda:{'terrain':'terrain','generation':'natgen','naturalGeneration':'changed','build':'new'};identity.write_text('Id="new";AdvancedGenerationId="natgen";NaturalGenerationId="changed";')
  self.service.list_at=0;world=self.service.list()['worlds'][0];self.assertFalse(world['compatible']);self.assertFalse(world['latestCompatible'])
 def test_native_failed_pair_cannot_be_selected(self):
  s,c=self.pair();(s/'logs/bootstrap-first-result.json').write_text(json.dumps({'exit_code':0,'interrupted':True,'missing_markers':['SESSION_READY']}));world=self.service.list()['worlds'][0];self.assertFalse(world['compatible'])
 def test_successful_exit_without_native_readiness_is_failed(self):
  job=self.service.new_job('world');job.update(name='Fixture',configuration={});fake=MagicMock();fake.pid=4242;fake.poll.return_value=0;fake.returncode=0
  with patch('worlds.subprocess.Popen',return_value=fake):self.service.create_worker(job)
  self.assertEqual(job['state'],'Failed');self.assertFalse((self.state/('world-'+job['id']+'.json')).exists());self.assertEqual(json.loads((self.state/('job-'+job['id']+'.json')).read_text())['state'],'Failed')
 def test_restart_persists_interrupted_failure(self):
  self.service.close();ident='a'*32;(self.state/('job-'+ident+'.json')).write_text(json.dumps({'id':ident,'kind':'world','state':'Generating','created':0}));(self.state/('creation-'+ident+'.log')).write_text(' EXC required adapter missing')
  self.service=Worlds({'WorldStateDirectory':str(self.state)},Bridge(),Audit(private_dir(self.repo/'audit2')));job=self.service.result(ident);self.assertEqual(job['state'],'Failed');self.assertIn('required adapter missing',job['error']);self.assertEqual(json.loads((self.state/('job-'+ident+'.json')).read_text())['state'],'Failed')
if __name__=='__main__':unittest.main()
