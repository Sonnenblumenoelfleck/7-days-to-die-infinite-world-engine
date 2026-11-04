#!/usr/bin/env python3
"""Regression guard against restoring bootstrap/corridor filters in the generic M6 layer."""
import pathlib,unittest
class Architecture(unittest.TestCase):
 def test_core_has_no_bootstrap_boundary(self):
  code=pathlib.Path('InfiniteWorld.Core/IweInfiniteWorld.cs').read_text()
  for forbidden in ('4096','2048','1888','2112','PlayableAreaAuthority','WorldBounds','BootstrapSize','Source.Profile.Contains'):
   self.assertNotIn(forbidden,code)
 def test_native_adapter_has_no_geographical_corridor(self):
  code=pathlib.Path('InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs').read_text()
  for forbidden in ('2048','1888','2112','3072','definition.Size','Source.Profile.Contains','WorldExpansionWindow','PlayableAreaAuthority.Contains'):
   self.assertNotIn(forbidden,code)
  self.assertIn('NativeCoordinateWindow.MinimumNativeBlock',code)
 def test_m6_uses_source_before_legacy_bounds(self):
  code=pathlib.Path('InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs').read_text()
  self.assertIn('InfiniteNativeWorldAdapter.Enabled?InfiniteNativeWorldAdapter.CanSample',code)
 def test_movement_has_replacement_readiness_check(self):
  code=pathlib.Path('InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs').read_text()
  self.assertIn('"WorldBoundsUpdate"',code);self.assertIn('"canEntityMove"',code)
  self.assertIn('c.Available(__instance.position+__instance.moveDirection*2)',code)
 def test_no_global_extent_patch(self):
  code=pathlib.Path('InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs').read_text()
  self.assertNotIn('"GetWorldExtent"',code);self.assertIn('RuntimeGuard.RequirePatchTarget',code)
if __name__=='__main__':unittest.main()
