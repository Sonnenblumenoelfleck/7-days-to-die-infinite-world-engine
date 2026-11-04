#!/usr/bin/env python3
"""Parser regression tests. Fixtures are explicitly simulated; never live acceptance."""
import importlib.util,json,pathlib,tempfile,unittest,hashlib
spec=importlib.util.spec_from_file_location('validator','tools/validate-boundary-diagnostics.py');v=importlib.util.module_from_spec(spec);spec.loader.exec_module(v)
class Diagnostics(unittest.TestCase):
 def fixture(self,root):
  root=pathlib.Path(root);(root/'logs').mkdir();(root/'runtime/Mods/InfiniteWorldEngine').mkdir(parents=True);(root/'.iwe-test-environment').touch();(root/'.iwe-infinite').touch()
  (root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').write_text(json.dumps({'modBuild':'abc'}))
  lines=['PROFILE_ACCEPTED role=client modBuild=abc','BOUNDARY_DIAGNOSTICS_ENABLED role=client','M6_WORLD_BOUND role=client','M6_CLIENT_CONFIRMED','BOUNDARY_DIAG role=client event=bounds-update calls=42 originalRuns=False']
  for name in ['a','b','c']:
   p=root/'runtime/Mods/InfiniteWorldEngine'/(name+'.dll');p.write_bytes(name.encode());lines.append('BOUNDARY_BINARY role=client build=abc path='+str(p)+' sha256='+hashlib.sha256(p.read_bytes()).hexdigest()+' mvid=fixture')
  for target in ['World.InBoundsForPlayersPercent','World.IsPositionInBounds','WorldBiomeProviderFromImage.GetRadiationAt','World.CanPlaceBlockAt','NetPackageSetBlock.ProcessPackage','EntityPlayerLocal.WorldBoundsUpdate','EntityPlayerLocal.canEntityMove']:lines.append('BOUNDARY_PATCH role=client target='+target)
  for event in ['percent','radiation','world-placement','block-placement']:lines.append('BOUNDARY_DIAG role=client event='+event+' calls=1 fixture=true')
  log=root/'logs/manual-client-fixture.log';log.write_text('\n'.join(lines));return log
 def test_complete_simulated_instrumentation(self):
  with tempfile.TemporaryDirectory() as d:
   self.fixture(d);r=v.inspect(d,'client');self.assertEqual([],r['errors']);self.assertEqual(42,r['events']['bounds-update']['callsAtLastSample'])
 def test_missing_deferred_bind_is_failure(self):
  with tempfile.TemporaryDirectory() as d:
   p=self.fixture(d);p.write_text(p.read_text().replace('M6_WORLD_BOUND role=client','old startup'))
   self.assertIn('Deferred native world never bound',v.inspect(d,'client')['errors'])
 def test_loaded_binary_tampering_is_failure(self):
  with tempfile.TemporaryDirectory() as d:
   self.fixture(d);(pathlib.Path(d)/'runtime/Mods/InfiniteWorldEngine/a.dll').write_bytes(b'changed')
   self.assertTrue(any('changed or mismatched' in s for s in v.inspect(d,'client')['errors']))
 def test_only_arm_message_is_insufficient(self):
  with tempfile.TemporaryDirectory() as d:
   p=self.fixture(d);p.write_text('M6_ARMED')
   self.assertGreater(len(v.inspect(d,'client')['errors']),10)
 def test_unmarked_root_is_rejected(self):
  with tempfile.TemporaryDirectory() as d:self.assertRaises(ValueError,v.inspect,d,'client')
 def test_real_failure_timing_fixture(self):
  text=pathlib.Path('Compatibility/Fixtures/m6-client-lifecycle.log').read_text()
  self.assertLess(text.index('CLIENT_WORLD_START'),text.index('INF createWorld:'))
  self.assertIn('terrainProviders=0 biomeProviders=0',text)
if __name__=='__main__':unittest.main()
