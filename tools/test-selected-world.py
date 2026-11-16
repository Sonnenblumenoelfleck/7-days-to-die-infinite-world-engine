#!/usr/bin/env python3
import json,pathlib,runpy,sys,tempfile,unittest
from unittest.mock import patch
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/'InfiniteWorld.Admin.Server'))
class Executed(Exception):pass
class SelectedWorldTests(unittest.TestCase):
 def test_selection_resolved_each_time_and_saved_roots_preserved(self):
  with tempfile.TemporaryDirectory() as temp:
   state=pathlib.Path(temp);selected=state/'selected.json'
   for name in ('first','second'):
    root=state/'source/artifacts/integration'/f'{name}-server';client=root.with_name(f'{name}-client')
    for path in (root,client):
     path.mkdir(parents=True);(path/'.iwe-test-environment').write_text('test');(path/'.iwe-world').write_text('identity')
    (root/'.iwe-advanced-profile').write_text('features=cities-native-pois-preview-v6\n')
    save=root/'userdata/Saves/existing.save';save.parent.mkdir(parents=True);save.write_bytes(b'player changes')
    selected.write_text(json.dumps(dict(name=name,root=str(root),clientRoot=str(client))))
    captured=[]
    def execute(*args):captured.append(args);raise Executed()
    with patch('core.config_load',return_value={'WorldStateDirectory':str(state)}),patch('sys.argv',['run-managed-world.py','check']),patch('os.chdir'),patch('os.execvpe',side_effect=execute):
     with self.assertRaises(Executed):runpy.run_path('tools/run-managed-world.py',run_name='__main__')
    env=captured[0][2];self.assertEqual(env['IWE_WORLD_SERVER'],str(root));self.assertEqual(env['IWE_WORLD_CLIENT'],str(client));self.assertEqual(env['IWE_WORLD_FEATURES'],'1');self.assertEqual(save.read_bytes(),b'player changes')
 def test_client_uses_central_policy_after_matching_runtime_preflight(self):
  with tempfile.TemporaryDirectory() as temp:
   state=pathlib.Path(temp);root=state/'source/artifacts/integration/world-server';client=root.with_name('world-client')
   for path in (root,client):
    path.mkdir(parents=True);(path/'.iwe-test-environment').touch();(path/'.iwe-world').write_text('unchanged')
   (root/'.iwe-advanced-profile').write_text('roads=disabled\n')
   (state/'selected.json').write_text(json.dumps(dict(name='saved',root=str(root),clientRoot=str(client))))
   captured=[]
   def execute(*a):captured.append(a);raise Executed()
   with patch('core.config_load',return_value={'WorldStateDirectory':str(state)}),patch('sys.argv',['run-managed-world.py','client','','vulkan']),patch('subprocess.run') as preflight,patch('os.execvpe',side_effect=execute):
    with self.assertRaises(Executed):runpy.run_path('tools/run-managed-world.py',run_name='__main__')
   self.assertEqual(preflight.call_count,2);self.assertIn('check',preflight.call_args_list[0].args[0]);self.assertIn('prepare-live',preflight.call_args_list[1].args[0])
   command=captured[0][1];env=captured[0][2];self.assertTrue(command[1].endswith('/tools/client_graphics.py'));self.assertEqual(command[-2:],[str(client),'vulkan']);self.assertEqual(env['IWE_NATIVE_TERRAIN'],'coherent-v2')
   self.assertEqual((client/'.iwe-world').read_text(),'unchanged')
 def test_missing_selection_fails_without_launching(self):
  with tempfile.TemporaryDirectory() as temp,patch('core.config_load',return_value={'WorldStateDirectory':temp}),patch('sys.argv',['run-managed-world.py','check']),patch('os.execvpe') as execute:
   with self.assertRaises(SystemExit):runpy.run_path('tools/run-managed-world.py',run_name='__main__')
   execute.assert_not_called()
if __name__=='__main__':unittest.main()
