#!/usr/bin/env python3
"""Data validation fixtures only. No original game world is used to produce the fixture."""
import hashlib,pathlib,shutil,subprocess,sys,tempfile,unittest
from importlib.util import spec_from_file_location,module_from_spec
spec=spec_from_file_location('world_validation',pathlib.Path(__file__).with_name('validate-iwe-world.py'));module=module_from_spec(spec);spec.loader.exec_module(module)
class BootstrapData(unittest.TestCase):
 @classmethod
 def setUpClass(cls):
  cls.tmp=tempfile.TemporaryDirectory();cls.source=pathlib.Path(cls.tmp.name)/'generated'
  subprocess.run(['mono','artifacts/InfiniteWorld.Bootstrap.exe',str(cls.source),'414141','1024'],check=True,stdout=subprocess.DEVNULL)
 def setUp(self):
  self.case=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.case.name);self.world=self.root/'runtime/Data/Worlds/IWE_World_001';shutil.copytree(self.source,self.world)
  for file in ('.iwe-world','.iwe-coherent-profile'):(self.root/file).write_bytes((self.world/file).read_bytes())
  (self.root/'.iwe-test-environment').write_text('synthetic data-validation fixture; no native process\n')
 def tearDown(self):self.case.cleanup()
 @classmethod
 def tearDownClass(cls):cls.tmp.cleanup()
 def replace_hash(self,name):
  p=self.world/'IWE-SOURCE-SHA256';rows=p.read_text().splitlines();digest=hashlib.sha256((self.world/name).read_bytes()).hexdigest();p.write_text('\n'.join((digest+'  '+name if r.endswith('  '+name) else r) for r in rows)+'\n')
 def test_generated_sources_and_oracle(self):self.assertEqual(module.validate(self.root,True)['authoritativeDtmBiomeSamples'],34*28)
 def test_foreign_marker_even_with_valid_manifest(self):
  (self.world/'prefabs.xml').write_text('<prefabs note="Navezgane"/>');self.replace_hash('prefabs.xml')
  with self.assertRaisesRegex(ValueError,'Foreign world'):module.validate(self.root,True)
 def test_absolute_path_even_with_valid_manifest(self):
  (self.world/'prefabs.xml').write_text('<prefabs note="/home/private/world"/>');self.replace_hash('prefabs.xml')
  with self.assertRaisesRegex(ValueError,'absolute path'):module.validate(self.root,True)
 def test_wrong_terrain_even_with_updated_checksum(self):
  with (self.world/'dtm.raw').open('r+b') as f:f.write(b'\0\0')
  self.replace_hash('dtm.raw')
  with self.assertRaisesRegex(ValueError,'oracle failed'):module.validate(self.root,True)
 def test_saved_profile_lock(self):
  p=self.root/'userdata/IWE';p.mkdir(parents=True);(p/'coherent-profile.lock').write_text('different')
  with self.assertRaisesRegex(ValueError,'Saved generator profile'):module.validate(self.root,True)
 def test_png_crc_and_duplicate_metadata(self):
  p=self.world/'radiation.png';raw=bytearray(p.read_bytes());raw[20]^=1;p.write_bytes(raw)
  with self.assertRaisesRegex(ValueError,'CRC'):module.png_rows(p)
  with self.assertRaisesRegex(ValueError,'Duplicate'):module.fields('HEAD\nx=1\nx=2\n','HEAD')
if __name__=='__main__':unittest.main()
