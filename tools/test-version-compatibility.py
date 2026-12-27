#!/usr/bin/env python3
"""Offline assembly/patch evidence, not a multiplayer or native persistence test."""
import hashlib,json,pathlib,subprocess,sys,unittest,tempfile,os
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from assembly_inventory import Assembly
ROOT=pathlib.Path(__file__).resolve().parents[1]
class Profiles(unittest.TestCase):
 def check_installed_profile(self,role,build,variable):
  root=os.environ.get(variable)
  if not root:self.skipTest(variable+' not configured; installed profile not tested')
  profiles=json.loads((ROOT/'Compatibility/game-profiles.json').read_text())['profiles']
  p=next(p for p in profiles if p['role']==role and p['build']==build)
  file=pathlib.Path(root)/('7DaysToDieServer_Data' if role=='server' else '7DaysToDie_Data')/'Managed/Assembly-CSharp.dll'
  self.assertEqual(hashlib.sha256(file.read_bytes()).hexdigest(),p['sha256'])
  spec=json.loads((ROOT/'Compatibility'/(p['id']+'-methods.json')).read_text());a=Assembly(str(file));report=a.report(sorted({m['type'] for m in spec['methods']}));methods={int(m['token'],16):m for t in report['types'].values() for m in t['methods']}
  signatures={int(row.split('\t')[0]):row.split('\t')[4] for row in subprocess.check_output(['mono',str(ROOT/'artifacts/ExportGameMethods.exe'),str(file)],text=True).splitlines()}
  for m in spec['methods']:
   actual=methods[m['token']];self.assertEqual(actual['name'],m['name']);self.assertEqual(hashlib.sha256(bytes.fromhex(actual['il'])).hexdigest(),m['il_sha256']);self.assertEqual(signatures[m['token']],m['signature'])
 def test_installed_client_b10(self):self.check_installed_profile('client',10,'CLIENT_DIR')
 def test_installed_server_b10(self):self.check_installed_profile('server',10,'SERVER_DIR')
 def test_installed_server_b9(self):self.check_installed_profile('server',9,'SERVER_B9_DIR')
 def test_mixed_preparation_does_not_create_partial_environment(self):
  if not os.environ.get('CLIENT_DIR'):self.skipTest('CLIENT_DIR not configured')
  if not (ROOT/'artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/IWE.Package.json').is_file():self.skipTest('fresh native client packages required')
  with tempfile.TemporaryDirectory() as folder:
   peer=pathlib.Path(folder)/'server';peer.mkdir()
   for name in ('.iwe-test-environment','.iwe-coherent-profile','coherent-test.json'):(peer/name).write_text('staging-only fixture')
   mod=peer/'runtime/Mods/InfiniteWorldEngine';mod.mkdir(parents=True)
   meta=json.loads((ROOT/'artifacts/mods/client/InfiniteWorldEngine/IWE.Package.json').read_text());meta['role']='server';meta['profile']=next(p for p in json.loads((ROOT/'Compatibility/game-profiles.json').read_text())['profiles'] if p['role']=='server' and p['build']==9);(mod/'IWE.Package.json').write_text(json.dumps(meta))
   target=pathlib.Path(folder)/'should-not-exist'
   result=subprocess.run(['bash','tools/prepare-coherent-test.sh','client',str(target),str(peer)],cwd=ROOT,capture_output=True,text=True)
   self.assertNotEqual(result.returncode,0);self.assertIn('mixed staging is refused',result.stderr);self.assertFalse(target.exists())
 def test_wrong_package_role(self):
  game=os.environ.get('CLIENT_DIR')
  if not game:self.skipTest('CLIENT_DIR not configured')
  with tempfile.TemporaryDirectory() as folder:
   package=pathlib.Path(folder)
   (package/'IWE.Package.json').write_text(json.dumps({'role':'server','profile':{}}))
   result=subprocess.run([sys.executable,'tools/package-profile.py','check','client',game,str(package)],cwd=ROOT,capture_output=True,text=True)
   self.assertNotEqual(result.returncode,0);self.assertIn('Wrong package role',result.stderr)
 def test_live_validator_with_explicit_synthetic_logs(self):
  # Parser test only. These fixture logs are never stored as game evidence.
  with tempfile.TemporaryDirectory() as folder:
   r=pathlib.Path(folder);server=r/'server';client=r/'client'
   common='Version: V 3.4.0 (b10)\n'
   def profile(role):return 'PROFILE_ACCEPTED role='+role+' game=V3.4.0-b10 mod=0.1.0 modBuild='+'a'*24+'\nCOHERENT_ARMED role='+role+' fingerprint='+'b'*64+'\n'
   server.write_text(common+profile('server')+'HANDSHAKE_ACCEPTED\nCOHERENT_GENERATION nativeTerrainMs=1\n')
   client.write_text(common+profile('client')+'HANDSHAKE_SERVER_VALIDATED\nCOHERENT_LOD_BOUND\n')
   cmd=[sys.executable,'tools/validate-b10-live.py',str(server),str(client)]
   result=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True);self.assertEqual(result.returncode,0);self.assertFalse(json.loads(result.stdout)['native_changed_block_restart_proven'])
   client.write_text(client.read_text().replace('(b10)','(b9)'));self.assertNotEqual(subprocess.run(cmd,cwd=ROOT,capture_output=True).returncode,0)
 def test_b10_reviewed_unknown_build_not_trusted(self):
  profiles=json.loads((ROOT/'Compatibility/game-profiles.json').read_text())['profiles'];self.assertTrue(any(p['build']==10 and p['role']=='server' for p in profiles));self.assertFalse(any(p['build']==11 for p in profiles)) # may start only as an untested candidate, see test-compatibility.sh
if __name__=='__main__':unittest.main()
