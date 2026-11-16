#!/usr/bin/env python3
import hashlib,json,os,pathlib,struct,tempfile,unittest
from unittest.mock import patch
import vulkan_backend as backend
class BackendTests(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory(prefix='iwe backend ');self.root=pathlib.Path(self.temp.name);self.folder=self.root/'runtime/IWE.Vulkan'/backend.TAG;self.folder.mkdir(parents=True)
  data=bytearray(64);data[:6]=b'\x7fELF\x02\x01';struct.pack_into('<H',data,18,62);self.raw=bytes(data)
  (self.folder/'amdvlk64.so').write_bytes(self.raw);(self.folder/'LICENSE.txt').write_text('upstream license')
  (self.folder/'amd_icd.json').write_text(json.dumps({'ICD':{'library_path':'./amdvlk64.so','api_version':'1.3.301'}}))
  self.hash=patch.object(backend,'LIB_SHA256',hashlib.sha256(self.raw).hexdigest());self.hash.start()
 def tearDown(self):self.hash.stop();self.temp.cleanup()
 def test_default_overrides_both_icd_variables_only_in_child(self):
  env={'VK_DRIVER_FILES':'/old/radv','VK_ICD_FILENAMES':'/old/radv','VK_ADD_DRIVER_FILES':'/extra'};before=env.copy()
  child,report=backend.select(self.root,env,probe=False)
  self.assertEqual(env,before);self.assertEqual(report['backend'],'amdvlk');self.assertEqual(child['VK_DRIVER_FILES'],child['VK_ICD_FILENAMES']);self.assertNotIn('VK_ADD_DRIVER_FILES',child)
  self.assertNotIn('analysis',child['VK_DRIVER_FILES']);self.assertTrue(pathlib.Path(child['VK_DRIVER_FILES']).is_absolute())
 def test_missing_backend_never_falls_back_to_system_radv(self):
  with tempfile.TemporaryDirectory() as t,patch.object(backend,'BASE',pathlib.Path(t)):
   with self.assertRaisesRegex(ValueError,'no RADV fallback'):backend.select(pathlib.Path(t),{},probe=False)
 def test_tampered_runtime_rejected(self):
  (self.folder/'amdvlk64.so').write_bytes(b'bad')
  with self.assertRaisesRegex(ValueError,'checksum'):backend.select(self.root,{},probe=False)
 def test_absolute_manifest_library_rejected(self):
  (self.folder/'amd_icd.json').write_text(json.dumps({'ICD':{'library_path':'/developer/amdvlk64.so','api_version':'1.3.301'}}))
  with self.assertRaisesRegex(ValueError,'manifest'):backend.select(self.root,{},probe=False)
 def test_malformed_manifest_fails_clearly(self):
  for data in ('{broken','null','{"ICD":null}'):
   (self.folder/'amd_icd.json').write_text(data)
   with self.assertRaisesRegex(ValueError,'manifest'):backend.select(self.root,{},probe=False)
 def test_probe_timeout_does_not_retry(self):
  import subprocess
  with patch.object(backend.subprocess,'run',side_effect=subprocess.TimeoutExpired('probe',20)) as run:
   with self.assertRaisesRegex(ValueError,'no fallback'):backend.select(self.root,{})
   self.assertEqual(run.call_count,1)
 def test_unknown_backend_rejected(self):
  with self.assertRaises(ValueError):backend.select(self.root,{'IWE_VULKAN_BACKEND':'auto'},probe=False)
 def test_loader_success_without_expected_driver_is_rejected(self):
  result=type('Result',(),{'returncode':0,'stdout':json.dumps({'devices':[{'driverID':3}]}),'stderr':''})()
  with patch.object(backend.subprocess,'run',return_value=result):
   with self.assertRaisesRegex(ValueError,'does not match'):backend.select(self.root,{})
 def test_actual_driver_and_device_recorded(self):
  device={'driverID':2,'name':'test AMD','apiVersion':'1.3.301'};result=type('Result',(),{'returncode':0,'stdout':json.dumps({'devices':[device]}),'stderr':''})()
  with patch.object(backend.subprocess,'run',return_value=result):
   _,report=backend.select(self.root,{})
  self.assertEqual(report['devices'],[device]);self.assertEqual(report['deviceSelection'],'Unity automatic');self.assertIsNone(report['requestedDevice'])
 def test_failed_loader_does_not_retry_radv(self):
  result=type('Result',(),{'returncode':1,'stdout':json.dumps({'error':'missing libzstd'}),'stderr':''})()
  with patch.object(backend.subprocess,'run',return_value=result) as run:
   with self.assertRaisesRegex(ValueError,'missing libzstd'):backend.select(self.root,{})
   self.assertEqual(run.call_count,1)
 def test_unavailable_gpu_index_rejected(self):
  result=type('Result',(),{'returncode':0,'stdout':json.dumps({'devices':[{'driverID':2}]}),'stderr':''})()
  with patch.object(backend.subprocess,'run',return_value=result):
   with self.assertRaisesRegex(ValueError,'GPU index'):backend.select(self.root,{'IWE_VULKAN_DEVICE_INDEX':'1'})
 def test_license_required(self):
  (self.folder/'LICENSE.txt').unlink()
  with self.assertRaisesRegex(ValueError,'license'):backend.select(self.root,{},probe=False)
if __name__=='__main__':unittest.main()
