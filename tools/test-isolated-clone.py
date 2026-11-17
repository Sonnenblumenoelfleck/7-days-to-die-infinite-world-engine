import json,pathlib,shutil,subprocess,sys,unittest,uuid
ROOT=pathlib.Path(__file__).resolve().parents[1];BASE=ROOT/'artifacts/integration'
class CloneSafety(unittest.TestCase):
 def setUp(self):
  self.source='clone-unit-'+uuid.uuid4().hex;self.target='pp14-native-clone-unit-'+uuid.uuid4().hex;self.created=[]
  for role in ('server','client'):
   path=BASE/(self.source+'-'+role);path.mkdir();self.created.append(path)
   for marker in ('.iwe-test-environment','.iwe-benchmark-environment'): (path/marker).touch()
   (path/'.iwe-world').write_text('IWE-WORLD-1\nimplementation=intentionally-incompatible\n');(path/'.iwe-advanced-profile').write_text('implementation=intentionally-incompatible\n');(path/'preserved-save.fixture').write_bytes(b'must remain byte identical')
 def tearDown(self):
  for path in self.created:shutil.rmtree(path)
 def invoke(self):return subprocess.run([sys.executable,str(ROOT/'tools/clone-isolated-runtime.py'),self.source,self.target],cwd=ROOT,text=True,capture_output=True,timeout=15)
 def test_incompatible_generator_refused_before_creating_targets(self):
  result=self.invoke();self.assertNotEqual(result.returncode,0);self.assertIn('Generator incompatibility',result.stderr)
  for role in ('server','client'):
   self.assertFalse((BASE/(self.target+'-'+role)).exists());self.assertEqual((BASE/(self.source+'-'+role)/'preserved-save.fixture').read_bytes(),b'must remain byte identical')
 def test_existing_target_never_overwritten(self):
  target=BASE/(self.target+'-server');target.mkdir();self.created.append(target);(target/'existing.fixture').write_bytes(b'keep')
  result=self.invoke();self.assertNotEqual(result.returncode,0);self.assertEqual((target/'existing.fixture').read_bytes(),b'keep')
if __name__=='__main__':unittest.main()
