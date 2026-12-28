#!/usr/bin/env python3
"""The compatibility catalogue must describe the sources completely. Reads sources and reviewed manifests only."""
import json,pathlib,re,runpy,subprocess,sys,tempfile,unittest
ROOT=pathlib.Path(__file__).resolve().parents[1];sys.path[:0]=[str(ROOT/'tools'),str(ROOT/'InfiniteWorld.Admin.Server')]
read=lambda name:(ROOT/name).read_text()
BRIDGE=[p for d in ('InfiniteWorld.Bridge','InfiniteWorld.Bridge.Server','InfiniteWorld.Bridge.Client') for p in sorted((ROOT/d).glob('*.cs'))]
TERRAIN=sorted((ROOT/'InfiniteWorld.Terrain.Experiment').glob('*.cs'));NATIVE=BRIDGE+TERRAIN
CATALOGUE=read('InfiniteWorld.Core/GameCapabilities.cs')
PATCHES=re.findall(r'P\(GameCapability\.(\w+),(true|false),"(both|server|client)","([^"]+)"\)',CATALOGUE)
def code(path):return re.sub(r'//[^\n]*|/\*[\s\S]*?\*/','',path.read_text())
class Sources(unittest.TestCase):
 def test_catalogue_equals_reviewed_manifests(self):
  self.assertEqual(len(PATCHES),CATALOGUE.count('   P(GameCapability.'))
  # Patches without a recorded fingerprint: never critical, and moved to the other list as soon as they are recorded.
  new=re.findall(r'N\(GameCapability\.(\w+),"(?:both|server|client)","([^"]+)"\)',CATALOGUE);order=re.search(r'enum GameCapability\s*\{([^}]+)\}',CATALOGUE)[1].replace('\n','').replace(' ','').split(',')
  self.assertEqual(len(new),CATALOGUE.count('   N(GameCapability.'));self.assertTrue(all(order.index(c)>order.index('DistantView') for c,_ in new));self.assertFalse({s for _,s in new}&{p[3] for p in PATCHES})
  for role in ('server','client'):
   manifest=[m['signature'] for m in json.loads(read('Compatibility/v340b10-'+role+'-methods.json'))['methods']];mine=[p[3] for p in PATCHES if p[2] in ('both',role)]
   self.assertEqual(len(mine),len(set(mine)));self.assertEqual(sorted(set(manifest)),sorted(mine),role)
 def test_generator_review_matches_the_sources(self):
  # Unreviewed sources give the generator a new identity, and a build of them refuses existing worlds. The landscapes themselves are proven by "verify".
  tool=runpy.run_path(str(ROOT/'tools/legacy-generator-contract.py'));contract=json.loads(tool['CONTRACT'].read_text());advanced,terrain=tool['sources']()
  self.assertEqual((contract['reviewedAdvanced'],contract['reviewedTerrain'],contract['reviewedNatural']),(advanced,terrain,tool['natural_source'](advanced,terrain)),'run tools/legacy-generator-contract.py review')
  identity=(ROOT/'InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text();self.assertIn(contract['releaseAdvanced'],identity);self.assertIn(contract['releaseTerrain'],identity);self.assertIn(contract['recordedNatural'],identity)
 def test_every_native_class_has_an_owner(self):
  listed=set(' '.join(re.findall(r'add\(GameCapability\.\w+,"([^"]+)"\)',CATALOGUE)).split());missing={}
  for path in NATIVE:
   depth=0;text=re.sub(r'@"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\'','""',code(path))
   for m in re.finditer(r'\{|\}|\b(?:class|struct|enum|interface)\s+(\w+)|\bdelegate\s+[\w.<>\[\]]+\s+(\w+)\s*\(',text):
    if m.group()=='{':depth+=1
    elif m.group()=='}':depth-=1
    elif depth==1:
     name=m.group(1) or m.group(2)
     if name not in listed and not name.endswith('Probe'):missing[name]=path.name
  self.assertEqual(missing,{})
 def test_compiled_preferences_are_compared(self):
  used={v for p in NATIVE for v in re.findall(r'\bEnumGamePrefs\.(\w+)',code(p))};table=read('InfiniteWorld.Bridge/InlinedGameValues.cs');pinned=re.findall(r'"(\w+)",EnumGamePrefs\.(\w+)\)',table)
  self.assertTrue(all(a==b for a,b in pinned));self.assertEqual(used,{a for a,_ in pinned})
  literals=set(re.findall(r'"MarchingCubes::(\w+)"',read('InfiniteWorld.Core/GameContract.cs')));self.assertEqual({v for p in NATIVE for v in re.findall(r'\bMarchingCubes\.(Density\w+)',code(p))},literals)
 def test_prefabs_are_read_in_one_place(self):
  # Prefab.readBlockData uses static buffers. Two loads at once give wrong buildings (found on the real server).
  self.assertIn('lock(gate)if(!prefab.Load(',read('InfiniteWorld.Terrain.Experiment/NativePrefabs.cs'))
  for path in NATIVE:
   if path.name!='NativePrefabs.cs' and not path.name.endswith('Probe.cs'):self.assertNotRegex(code(path),r'new Prefab\(\)|new PrefabCache\(',path.name)
 def test_every_patch_asks_the_guard(self):
  self.assertEqual({p[1] for p in PATCHES if p[0]=='ViewDistance'},{'true'})
  for path in NATIVE:
   text=code(path)
   if re.search(r'\.Patch\(',text):self.assertIn('RuntimeGuard.RequirePatchTarget(',text,path.name)
   # Replacing instructions is limited to the view distance, whose patches are strict: unknown code switches the capability off.
   self.assertNotRegex(text,r'PatchAll|HarmonyTranspiler'+('' if path.name=='NativeChunkStreaming.cs' else '|transpiler:'),path.name)
   if path.name!='RuntimeGuard.cs':self.assertNotRegex(text,r'RuntimeGuard\.Current\.Build|"3\.4\.0 b\d+"',path.name)
 def test_every_package_is_in_the_network_contract(self):
  text=read('tools/generate-build-identity.py');network=text[text.index('NETWORK=['):text.index('RULES=[')]
  for path in NATIVE:
   if re.search(r':\s*NetPackage\b',code(path)):self.assertIn(path.name,network)
  # The inbox only queues received messages and never defines their format.
  for path in (ROOT/'InfiniteWorld.Protocol').glob('*.cs'):
   if path.name!='HandshakeInbox.cs':self.assertIn(path.name,network)
 def test_parts_agree(self):
  from core import COMPATIBILITY;import server_supervisor
  self.assertEqual(COMPATIBILITY,set(re.search(r'enum CompatibilityStatus\{([^}]+)\}',read('InfiniteWorld.Core/GameCompatibility.cs'))[1].split(',')))
  self.assertEqual(server_supervisor.REFUSED,int(re.search(r'RefusedExitCode=(\d+)',read('InfiniteWorld.Bridge/RuntimeGuard.cs'))[1]))
  js=read('InfiniteWorld.Admin.Server/web/app.js')
  for name in re.search(r'enum GameCapability\s*\{([^}]+)\}',CATALOGUE)[1].replace('\n','').split(','):self.assertIn(name.strip()+':',js)
 def test_matrix_holds_only_checked_versions(self):
  matrix=json.loads(read('Compatibility/compatibility-matrix.json'));profiles={(p['role'],p['build'],p['sha256']) for p in json.loads(read('Compatibility/game-profiles.json'))['profiles']}
  for e in matrix['entries']:
   self.assertRegex(e['sha256'],r'^[a-f0-9]{64}$');self.assertNotIn('*',e['game'])
   if e['status']=='Verified':self.assertIn((e['role'],int(e['game'].rsplit('b',1)[1]),e['sha256']),profiles)
   else:self.assertTrue(e.get('evidence'))
class Offline(unittest.TestCase):
 """The real program and the script around it, with an unusable game: the answer must be a refusal."""
 def test_refusal_reaches_the_start_scripts(self):
  import game_compatibility as g
  if len(sys.argv)>1 and FIXTURES:
   with tempfile.TemporaryDirectory() as folder:
    root=pathlib.Path(folder);data=root/'runtime/7DaysToDieServer_Data';(data/'Managed').mkdir(parents=True);(root/'logs').mkdir()
    (data/'Managed/Assembly-CSharp.dll').write_bytes((FIXTURES/'build11/Assembly-CSharp.dll').read_bytes());(data/'globalgamemanagers').write_bytes(b'\0'*20+b'2022.3.62f2\0')
    for mod in g.MODS:(root/'runtime/Mods'/mod).mkdir(parents=True)
    g.executable=lambda:FIXTURES/'IWE.Compatibility.exe'
    with self.assertRaisesRegex(ValueError,'IWE start refused, game V.* Unknown'):g.preflight('server',root)
    saved=json.loads((root/'logs/compatibility-last.json').read_text());self.assertFalse(saved['worldAllowed']);self.assertFalse(saved['tested'])
    from lifecycle import Lifecycle
    self.assertEqual(Lifecycle.last_compatibility(root)['status'],'Unknown')
    (data/'Managed/Assembly-CSharp.dll').write_bytes(b'no assembly')
    with self.assertRaisesRegex(ValueError,'Compatibility check failed'):g.preflight('server',root)
  else:self.skipTest('run through tools/test-compatibility.sh')
FIXTURES=pathlib.Path(sys.argv[1]) if len(sys.argv)>1 else None
if __name__=='__main__':unittest.main(argv=sys.argv[:1])
