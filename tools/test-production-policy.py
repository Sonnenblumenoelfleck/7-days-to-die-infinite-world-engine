#!/usr/bin/env python3
"""Production packages must reject development code, including renamed DLLs."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from release_policy import check_assembly,check_directory
from production_sources import production,DEVELOPMENT_FILES

ROOT=Path(__file__).resolve().parents[1]

class PolicyTests(unittest.TestCase):
    def compile(self,code,path):
        source=path.with_suffix('.cs');source.write_text(code)
        subprocess.run(['mcs','-target:library','-out:'+str(path),str(source)],check=True,stdout=subprocess.DEVNULL)
    def test_ordinary_runtime_diagnostics_allowed(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'Runtime.dll';self.compile('public class RuntimeCounters { public long Frames; }',p)
            check_assembly(p)
    def test_renamed_benchmark_assembly_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'InfiniteWorld.Core.dll';self.compile('public class Preview12FrameProbe { public void Update() {} }',p)
            with self.assertRaises(ValueError):check_assembly(p)
    def test_renamed_auto_join_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'Runtime.dll';self.compile('public class AutoJoinDriver { public void Update() {} }',p)
            with self.assertRaises(ValueError):check_assembly(p)
    def test_synthetic_admission_method_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'Runtime.dll';self.compile('public class InnocentName { public void BusySlot() {} }',p)
            with self.assertRaises(ValueError):check_assembly(p)
    def test_disabled_control_still_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'Runtime.dll';self.compile('public class Runtime { public const string Disabled="IWE_PP12_BENCH"; }',p)
            with self.assertRaises(ValueError):check_assembly(p)
    def test_extra_test_mod_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);(root/'ZZZ_Preview12FrameProbe').mkdir()
            with self.assertRaises(ValueError):check_directory(root)
    def test_all_legacy_probe_sources_excluded(self):
        for name in ('Preview4ClientProbe.cs','Preview4NativeProbe.cs','LodUiProbe.cs','InfiniteNativeProbe.cs','TerrainMod.cs'):
            self.assertIn(name,DEVELOPMENT_FILES)
    def test_source_transform_does_not_edit_original(self):
        for relative in ('InfiniteWorld.Terrain.Experiment/CoherentTerrainMod.cs','InfiniteWorld.Terrain.Experiment/InfiniteNativeWorldAdapter.cs','InfiniteWorld.Terrain.Experiment/PlayerPositionDiagnostics.cs','InfiniteWorld.Bridge.Client/ClientMod.cs','InfiniteWorld.Bridge.Server/ServerMod.cs'):
            p=ROOT/relative;before=p.read_bytes();result=production(p.name,p.read_text())
            self.assertEqual(before,p.read_bytes());self.assertNotEqual(before.decode(),result)
            self.assertNotIn('IWE_TEST_SHUTDOWN_SECONDS',result)
    def test_drift_fails_closed(self):
        with self.assertRaises((ValueError,IndexError)):production('ClientMod.cs','public class ClientMod {}')
    def test_installer_refuses_unmarked_environment(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d);(p/'.iwe-test-environment').write_text('/not/a/game');(p/'.iwe-advanced-profile').write_text('fixture')
            result=subprocess.run(['bash',str(ROOT/'tools/install-preview12-probe.sh'),str(p)],capture_output=True)
            self.assertNotEqual(0,result.returncode);self.assertFalse((p/'runtime/Mods').exists())

if __name__=='__main__':unittest.main()
