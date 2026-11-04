#!/usr/bin/env python3
import unittest
from native_log_validation import iwe_errors
class NativeLogs(unittest.TestCase):
 def test_iwe_loader_failure_detected(self):
  for mod in ['ZZ_InfiniteWorldTerrain','InfiniteWorldEngine']:
   self.assertEqual(1,len(iwe_errors("ERR [MODS] Failed initializing ModAPI instance on mod '"+mod+"'")))
 def test_shader_warnings_not_mod_failures(self):self.assertEqual([],iwe_errors('ERROR: Shader Standard unsupported\nWARNING: Shader unsupported'))
 def test_other_mod_not_misidentified(self):self.assertEqual([],iwe_errors("ERR [MODS] Failed initializing ModAPI instance on mod 'OtherMod'"))
 def test_iwe_failures_remain_fatal(self):self.assertEqual(2,len(iwe_errors('[IWE] COHERENT_INIT_FAILED\n00 ERR [IWE] actual exception')))
if __name__=='__main__':unittest.main()
