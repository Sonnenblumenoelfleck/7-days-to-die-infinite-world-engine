#!/usr/bin/env python3
"""Installer safety tests; no driver extraction, system writes or package manager."""
import importlib.util,pathlib,tempfile,unittest
spec=importlib.util.spec_from_file_location('private_install',pathlib.Path(__file__).with_name('install-private-amdvlk.py'))
module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
class Safety(unittest.TestCase):
 def test_wrong_archive_leaves_no_output(self):
  with tempfile.TemporaryDirectory() as t:
   root=pathlib.Path(t);archive=root/'package';archive.write_bytes(b'untrusted');dest=root/'private'/module.TAG
   with self.assertRaisesRegex(ValueError,'checksum'):module.install(dest,archive)
   self.assertFalse(dest.parent.exists())
 def test_global_destination_refused_before_reading_archive(self):
  for base in ('/usr/lib','/usr/share/vulkan','/etc/vulkan'):
   with self.assertRaisesRegex(ValueError,'Global'):module.install(pathlib.Path(base)/module.TAG,'/not/a/package')
 def test_original_game_refused_even_in_user_owned_directory(self):
  with tempfile.TemporaryDirectory() as t:
   root=pathlib.Path(t);(root/'7DaysToDie.x86_64').touch()
   with self.assertRaisesRegex(ValueError,'original game'):module.install(root/'IWE.Vulkan'/module.TAG,root/'absent')
   self.assertFalse((root/'IWE.Vulkan').exists())
 def test_corrupt_existing_runtime_is_not_silently_replaced(self):
  with tempfile.TemporaryDirectory() as t:
   dest=pathlib.Path(t)/module.TAG;dest.mkdir();(dest/'evidence').write_text('keep')
   with self.assertRaisesRegex(ValueError,'incomplete'):module.install(dest,pathlib.Path(t)/'absent')
   self.assertEqual((dest/'evidence').read_text(),'keep')
if __name__=='__main__':unittest.main()
