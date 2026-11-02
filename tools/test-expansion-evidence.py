#!/usr/bin/env python3
"""Synthetic fixtures test evidence rejection only, never native terrain behavior."""
import json,pathlib,subprocess,tempfile,unittest,sqlite3
class Evidence(unittest.TestCase):
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.s=pathlib.Path(self.tmp.name)/'server';self.c=pathlib.Path(self.tmp.name)/'client'
  for r in (self.s,self.c):
   (r/'logs').mkdir(parents=True);(r/'.iwe-test-environment').write_text('fixture');(r/'.iwe-expansion').write_text('fixture')
  for label,marker in [('expansion-first','created'),('expansion-restart','restored')]:
   (self.s/'logs'/(label+'.log')).write_text('EXPANSION_NATIVE_PROBE chunkA=128,0 chunkB=129,0 blockX=2049 bootstrapMaxExclusive=2048 heights=true biomes=true identity=true rebuild=true marker='+marker+' playerAdmission=closed renderingTested=false\nSHUTDOWN_COMPLETE')
   (self.s/'logs'/(label+'-result.json')).write_text(json.dumps({'exit_code':0,'missing_markers':[],'iwe_errors':[]}))
  (self.c/'logs/client-result.json').write_text(json.dumps({'exit_code':0,'missing_markers':[]}))
  (self.c/'logs/client-headless.log').write_text('EXPANSION_LOD_PROBE');(self.s/'userdata').mkdir();(self.s/'userdata/r.4.0.7rg').write_text('synthetic evidence fixture')
  (self.s/'.iwe-world').write_text('synthetic world identity');dbpath=self.s/'userdata/IWE/world';dbpath.mkdir(parents=True)
  with sqlite3.connect(dbpath/'world.sqlite') as db:
   db.execute('CREATE TABLE iwe_bootstrap (definition TEXT,committed_run INTEGER)');db.execute('INSERT INTO iwe_bootstrap VALUES (?,3)',('synthetic world identity',));db.execute('CREATE TABLE iwe_region (x INTEGER,z INTEGER)');db.execute('INSERT INTO iwe_region VALUES (4,0)')
 def test_world_identity_mismatch_rejected(self):
  (self.s/'.iwe-world').write_text('changed identity');self.assertNotEqual(self.run_check(),0)
 def test_missing_logical_outer_region_rejected(self):
  with sqlite3.connect(self.s/'userdata/IWE/world/world.sqlite') as db:db.execute('DELETE FROM iwe_region')
  self.assertNotEqual(self.run_check(),0)
 def run_check(self):return subprocess.run(['python3','tools/validate-expansion.py',str(self.s),str(self.c)],capture_output=True).returncode
 def test_fixture_exercises_validator(self):self.assertEqual(self.run_check(),0)
 def test_inner_marker_cannot_prove_outside_restore(self):
  p=self.s/'logs/expansion-restart.log';p.write_text(p.read_text().replace('marker=restored','marker=created')+'\nCOHERENT_NATIVE_PROBE marker=restored');self.assertNotEqual(self.run_check(),0)
 def test_native_error_rejected(self):
  (self.s/'logs/expansion-restart-result.json').write_text(json.dumps({'exit_code':0,'missing_markers':[],'iwe_errors':['failure']}));self.assertNotEqual(self.run_check(),0)
 def test_missing_region_rejected(self):
  (self.s/'userdata/r.4.0.7rg').unlink();self.assertNotEqual(self.run_check(),0)
 def test_mode_mismatch_rejected(self):
  (self.c/'.iwe-expansion').write_text('another mode');self.assertNotEqual(self.run_check(),0)
if __name__=='__main__':unittest.main()
