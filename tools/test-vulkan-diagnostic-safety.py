#!/usr/bin/env python3
import contextlib,importlib.util,io,pathlib,sys,tempfile,unittest
from unittest.mock import patch
spec=importlib.util.spec_from_file_location('diagnostic',pathlib.Path(__file__).with_name('diagnose-vulkan-fullscreen.py'));d=importlib.util.module_from_spec(spec);spec.loader.exec_module(d)
class SafetyTests(unittest.TestCase):
 def test_selected_launcher_requires_exact_pair(self):
  import json
  with tempfile.TemporaryDirectory() as temp:
   path=pathlib.Path(temp)/'selected.json';root=pathlib.Path(temp)/'client';path.write_text(json.dumps({'id':'a'*32,'clientRoot':str(root)}))
   args=d.selected_world_arguments(root,'a'*32,'vulkan',path);self.assertEqual(args[-2:],['client','vulkan']);self.assertEqual(pathlib.Path(args[1]).name,'run-selected-world.sh')
   with self.assertRaises(ValueError):d.selected_world_arguments(root,'b'*32,'vulkan',path)
   with self.assertRaises(ValueError):d.selected_world_arguments(pathlib.Path(temp)/'other','a'*32,'vulkan',path)
 def test_regular_client_restores_native_platform_with_strict_preflight(self):
  root=pathlib.Path('/isolated/client');env={'IWE_TEST_ROOT':str(root)}
  with patch.object(d.subprocess,'run') as run:d.prepare_live_client(root,env)
  args=run.call_args.args[0]
  self.assertEqual(args[0],'bash');self.assertEqual(pathlib.Path(args[1]).name,'run-coherent-test.sh');self.assertEqual(args[2:],['client',str(root),'prepare-live']);self.assertEqual(run.call_args.kwargs,{'env':env,'check':True})

 def test_component_isolation_is_explicit_and_reversible(self):
  self.assertEqual(d.component_environment('iwe-no-lod'),{'IWE_LOD_DEBUG_OVERRIDES':'1','IWE_PROCEDURAL_LOD':'0'})
  self.assertEqual(d.component_environment('iwe')['IWE_LOD_DEBUG_OVERRIDES'],'0')
  self.assertEqual(d.component_environment('iwe')['IWE_PROCEDURAL_LOD'],'1')
  with self.assertRaises(ValueError):d.component_environment('unknown')
 def test_native_stack_capture_cannot_silently_run_without_debugger(self):
  self.reject(['/tmp','case','--native-fault-stack','--no-gdb'])
 def test_sync_validation_requires_explicit_private_layer(self):
  self.assertIn('requires an explicit private layer',self.reject(['/tmp','case','--validation-sync']))
 def test_x11_options_rejected_for_wayland(self):
  self.assertIn('does not apply to native Wayland',self.reject(['/tmp','case','--sdl-backend','wayland','--x11-min-images','2']))
 def test_unavailable_server_rejected_before_client_root_mutation(self):
  import socket
  with tempfile.TemporaryDirectory(prefix='pp13-vulkan-diagnosis-') as t:
   root=pathlib.Path(t);server=root/'server';(server/'runtime').mkdir(parents=True)
   for n in ('.iwe-test-environment','.iwe-benchmark-environment','.iwe-advanced-profile'):(root/n).touch()
   (server/'.iwe-test-environment').touch()
   (server/'runtime/serverconfig.xml').write_text('<ServerSettings><property name="ServerPort" value="26910"/></ServerSettings>')
   with patch.object(socket,'create_connection',side_effect=ConnectionRefusedError('test offline')):
    self.assertIn('Isolated server unavailable',self.reject([str(root),'case','--autojoin','--server-root',str(server)]))
   self.assertFalse((root/'logs').exists())
 def test_invalid_server_port_rejected(self):
  with tempfile.TemporaryDirectory() as t:
   root=pathlib.Path(t);(root/'runtime').mkdir();(root/'runtime/serverconfig.xml').write_text('<ServerSettings><property name="ServerPort" value="1"/></ServerSettings>')
   with self.assertRaises(ValueError):d.server_port(root)
 def test_feature_mode_matches_saved_profile(self):
  self.assertEqual(d.feature_mode('IWE-ADVANCED-1\nroads=disabled\npois=disabled\n'),'0')
  for v in (4,5,6):self.assertEqual(d.feature_mode('IWE-ADVANCED-1\nfeatures=cities-native-pois-preview-v'+str(v)+'\n'),'1')
  with self.assertRaises(ValueError):d.feature_mode('IWE-ADVANCED-1\nfeatures=unknown-next-version\n')
 def reject(self,args):
  stream=io.StringIO()
  with patch.object(sys,'argv',['diagnose']+args),contextlib.redirect_stderr(stream),self.assertRaises(SystemExit):d.main()
  return stream.getvalue()
 def test_rejects_unmarked_or_gameplay_root(self):
  with tempfile.TemporaryDirectory() as t:
   self.reject([t,'case'])
   for n in ('.iwe-test-environment','.iwe-benchmark-environment','.iwe-advanced-profile'):pathlib.Path(t,n).touch()
   self.reject([t,'case'])
   self.assertFalse(pathlib.Path(t,'logs').exists())
 def test_refuses_parallel_client_before_mutating_root(self):
  with tempfile.TemporaryDirectory(prefix='pp13-vulkan-diagnosis-') as t:
   for n in ('.iwe-test-environment','.iwe-benchmark-environment','.iwe-advanced-profile'):pathlib.Path(t,n).touch()
   with patch.object(d,'client_processes',return_value=[(42,['/game/7DaysToDie.x86_64'])]):self.reject([t,'case'])
   self.assertFalse(pathlib.Path(t,'logs').exists())
 def test_time_and_filename_bounds(self):
  for args in (['/tmp','../escape'],['/tmp','x','--seconds','0'],['/tmp','x','--seconds','99999']):self.reject(args)
if __name__=='__main__':unittest.main()
