import json,pathlib,sys,tempfile,unittest
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from managed_runtime import FILES,pin_runtime,runtime_source
class RuntimePin(unittest.TestCase):
 def test_pin_is_immutable_and_contains_no_test_tools(self):
  with tempfile.TemporaryDirectory() as temp:
   repo=pathlib.Path(temp)
   for name in FILES:
    path=repo/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_text('fixture '+name)
   root=repo/'artifacts/integration/fresh-server';client=root.with_name('fresh-client')
   for folder in (root,client):
    p=folder/'runtime/Mods/InfiniteWorldEngine';p.mkdir(parents=True);(p/'IWE.Package.json').write_text(json.dumps({'modBuild':'test-build'}))
   source=pin_runtime(repo,root,client);self.assertEqual(runtime_source(client),source)
   self.assertTrue(all(not any(token in n.lower() for token in ('preview','benchmark','probe','test-')) for n in FILES if n!='tools/vulkan_probe.py'))
   self.assertEqual(json.loads((source/'RUNTIME-PIN.json').read_text())['kind'],'local-pinned-runtime-not-release')
   original=(source/'tools/client_graphics.py').read_bytes();(repo/'tools/client_graphics.py').write_text('new host code')
   self.assertEqual(pin_runtime(repo,root,client),source);self.assertEqual((source/'tools/client_graphics.py').read_bytes(),original)
   (source/'tools/client_graphics.py').write_text('tampered snapshot')
   with self.assertRaises(ValueError):runtime_source(root)
 def test_pin_from_before_the_compatibility_check_still_starts(self):
  from managed_runtime import EARLIER_FILES
  with tempfile.TemporaryDirectory() as temp:
   repo=pathlib.Path(temp)
   for name in FILES:
    path=repo/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_text('fixture '+name)
   root=repo/'artifacts/integration/old-server';client=root.with_name('old-client')
   for folder in (root,client):
    p=folder/'runtime/Mods/InfiniteWorldEngine';p.mkdir(parents=True);(p/'IWE.Package.json').write_text('{"modBuild":"old"}')
   source=pin_runtime(repo,root,client);manifest=json.loads((source/'RUNTIME-PIN.json').read_text());manifest['files']={n:manifest['files'][n] for n in EARLIER_FILES};(source/'RUNTIME-PIN.json').write_text(json.dumps(manifest));self.assertEqual(runtime_source(root),source)
   del manifest['files']['artifacts/InfiniteWorld.Core.dll'];(source/'RUNTIME-PIN.json').write_text(json.dumps(manifest))
   with self.assertRaises(ValueError):runtime_source(root)
 def test_pair_cannot_use_a_different_build_pin(self):
  with tempfile.TemporaryDirectory() as temp:
   repo=pathlib.Path(temp)
   for name in FILES:
    p=repo/name;p.parent.mkdir(parents=True,exist_ok=True);p.touch()
   s=repo/'artifacts/integration/a-server';c=s.with_name('a-client')
   for folder in (s,c):
    p=folder/'runtime/Mods/InfiniteWorldEngine';p.mkdir(parents=True);(p/'IWE.Package.json').write_text('{"modBuild":"a"}')
   pin_runtime(repo,s,c);(s/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').write_text('{"modBuild":"b"}')
   with self.assertRaises(ValueError):runtime_source(s)
if __name__=='__main__':unittest.main()
