import json,pathlib,tempfile,unittest
from client_graphics import isolate_test_components
class Isolation(unittest.TestCase):
 def root(self,path):
  root=pathlib.Path(path);(root/'runtime/Mods/InfiniteWorldEngine').mkdir(parents=True)
  (root/'runtime/Mods/ZZZ_Preview5AutoJoin').mkdir();(root/'runtime/Mods/ZZZ_Preview5AutoJoin/test.dll').write_bytes(b'historical helper')
  (root/'runtime/Mods/ZZZ_FullscreenDiagnostics').mkdir()
  (root/'runtime/Mods/ZZZ_IsolatedRuntimeTestControl').mkdir()
  for name in ('.iwe-test-environment','.iwe-benchmark-environment'): (root/name).touch()
  (root/'userdata/IWE/Diagnostics').mkdir(parents=True);(root/'userdata/IWE/Diagnostics/enable-isolated-autojoin').touch()
  return root
 def test_normal_start_parks_legacy_automation_despite_markers_and_old_env(self):
  with tempfile.TemporaryDirectory() as path:
   root=self.root(path);env=isolate_test_components(root,{'IWE_PP5_AUTOJOIN':'1','IWE_PP5_INTERACTIVE':'1','IWE_FEATURE_PROBE':'1','IWE_ADVANCED_WORLD':'1','IWE_PROCEDURAL_LOD':'1'})
   self.assertNotIn('IWE_PP5_AUTOJOIN',env);self.assertNotIn('IWE_FEATURE_PROBE',env);self.assertEqual(env['IWE_PROCEDURAL_LOD'],'1');self.assertEqual(env['IWE_ADVANCED_WORLD'],'1')
   self.assertFalse((root/'runtime/Mods/ZZZ_Preview5AutoJoin').exists());self.assertFalse((root/'runtime/Mods/ZZZ_IsolatedRuntimeTestControl').exists());self.assertTrue((root/'runtime/Mods/InfiniteWorldEngine').is_dir());self.assertTrue((root/'userdata/IWE/Diagnostics/enable-isolated-autojoin').exists())
   records=json.loads((root/'test-components/parked.json').read_text());self.assertEqual((root/'test-components'/records['ZZZ_Preview5AutoJoin']/'test.dll').read_bytes(),b'historical helper')
 def test_restore_requires_explicit_exact_root_and_requested_mod(self):
  with tempfile.TemporaryDirectory() as path:
   root=self.root(path);isolate_test_components(root,{})
   for identity in ('','/somewhere/else'):
    with self.assertRaises(ValueError):isolate_test_components(root,{'IWE_ISOLATED_TEST_COMPONENTS':'1','IWE_AUTOMATION_ROOT':identity})
   env={'IWE_ISOLATED_TEST_COMPONENTS':'1','IWE_AUTOMATION_ROOT':str(root),'IWE_TEST_COMPONENTS':'ZZZ_FullscreenDiagnostics'};isolate_test_components(root,env)
   self.assertTrue((root/'runtime/Mods/ZZZ_FullscreenDiagnostics').is_dir());self.assertFalse((root/'runtime/Mods/ZZZ_Preview5AutoJoin').exists())
   env['IWE_TEST_COMPONENTS']='ZZZ_Preview5AutoJoin';isolate_test_components(root,env);self.assertTrue((root/'runtime/Mods/ZZZ_Preview5AutoJoin').is_dir())
   isolate_test_components(root,{});self.assertFalse((root/'runtime/Mods/ZZZ_Preview5AutoJoin').exists())
 def test_native_userdata_mod_path_is_also_isolated(self):
  with tempfile.TemporaryDirectory() as path:
   root=self.root(path);helper=root/'userdata/Mods/ZZZ_Preview15SteamClientProbe';helper.mkdir(parents=True);(helper/'keep.dll').write_bytes(b'test helper');(root/'userdata/Mods/InfiniteWorldEngine').mkdir()
   isolate_test_components(root,{})
   self.assertFalse(helper.exists());self.assertTrue((root/'userdata/Mods/InfiniteWorldEngine').is_dir())
   index=json.loads((root/'test-components/userdata/parked.json').read_text());self.assertEqual((root/'test-components/userdata'/index[helper.name]/'keep.dll').read_bytes(),b'test helper')
   isolate_test_components(root,{'IWE_ISOLATED_TEST_COMPONENTS':'1','IWE_AUTOMATION_ROOT':str(root),'IWE_TEST_COMPONENTS':helper.name});self.assertTrue(helper.is_dir());self.assertFalse((root/'runtime/Mods'/helper.name).exists())
 def test_unknown_requests_rejected(self):
  with tempfile.TemporaryDirectory() as path:
   root=self.root(path)
   with self.assertRaises(ValueError):isolate_test_components(root,{'IWE_ISOLATED_TEST_COMPONENTS':'1','IWE_AUTOMATION_ROOT':str(root),'IWE_TEST_COMPONENTS':'../other'})
 def test_symlinked_helper_is_never_moved_or_followed(self):
  with tempfile.TemporaryDirectory() as path:
   root=self.root(path);target=root/'outside-mods';target.mkdir();(target/'keep').write_text('untouched');(root/'runtime/Mods/ZZZ_Symlink').symlink_to(target,target_is_directory=True)
   with self.assertRaises(ValueError):isolate_test_components(root,{})
   self.assertEqual((target/'keep').read_text(),'untouched')
if __name__=='__main__':unittest.main()
