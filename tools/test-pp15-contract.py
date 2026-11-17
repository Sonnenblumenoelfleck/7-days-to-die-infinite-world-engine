#!/usr/bin/env python3
"""Fail-closed generation and package separation regression."""
import hashlib,pathlib,runpy,subprocess,tempfile,unittest,sys
ROOT=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'tools'))
from release_policy import check_directory
normal=runpy.run_path(str(ROOT/'tools/pp15-generator-contract.py'))['generation_source']
class Contract(unittest.TestCase):
 def test_generator_bytes_preserved(self):
  path=ROOT/'InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs';previous=subprocess.check_output(['git','show','bc41cf9:InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs'],cwd=ROOT);self.assertEqual(normal(path),previous)
 def test_unreviewed_bootstrap_change_refused(self):
  with tempfile.TemporaryDirectory() as temp:
   p=pathlib.Path(temp)/'CoherentTerrainMod.cs';p.write_bytes((ROOT/'InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs').read_bytes().replace(b'MultiplayerClientContext.Prepare();',b'MultiplayerClientContext.PrepareOther();'))
   with self.assertRaises(ValueError):normal(p)
 def test_generation_change_changes_hash(self):
  original=ROOT/'InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs'
  with tempfile.TemporaryDirectory() as temp:
   p=pathlib.Path(temp)/original.name;p.write_bytes(original.read_bytes().replace(b'CoherentTerrainProvider.Density(s.Height,__1',b'CoherentTerrainProvider.Density(s.Height+1,__1'))
   self.assertNotEqual(hashlib.sha256(normal(original)).digest(),hashlib.sha256(normal(p)).digest())
 def test_production_four_packages(self):
  for role in ('server/InfiniteWorldEngine','client/InfiniteWorldEngine','experiment/ZZ_InfiniteWorldTerrain','experiment-client/ZZ_InfiniteWorldTerrain'):self.assertGreater(check_directory(ROOT/'artifacts/mods'/role),0)
if __name__=='__main__':unittest.main()
