#!/usr/bin/env python3
import pathlib,sys,tempfile,unittest,zipfile,json,hashlib
ROOT=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'tools'))
from multiplayer_client import validate
class Packages(unittest.TestCase):
 @classmethod
 def setUpClass(cls):cls.archive=max((ROOT/'artifacts/releases').glob('IWE-Multiplayer-Client-v0.15.0-b10-*.zip'),key=lambda p:p.stat().st_mtime)
 def test_clean_candidate(self):
  meta=validate(self.archive);self.assertRegex(meta['sourceBuild'],r'^[0-9a-f]{24}$');
  with zipfile.ZipFile(self.archive) as package:self.assertEqual(meta['sourceBuild'],json.loads(package.read('Mods/InfiniteWorldEngine/IWE.Package.json'))['modBuild']);self.assertFalse(meta['gpuDriverIncluded']);self.assertFalse(meta['windowsValidation'])
 def test_unexpected_test_mod_rejected(self):
  with tempfile.TemporaryDirectory() as temp:
   p=pathlib.Path(temp)/'bad.zip';p.write_bytes(self.archive.read_bytes())
   with zipfile.ZipFile(p,'a') as out:out.writestr('Mods/ZZZ_TestMod/ModInfo.xml',b'<xml/>')
   with self.assertRaises(ValueError):validate(p)
 def test_tampered_file_rejected(self):
  with tempfile.TemporaryDirectory() as temp:
   p=pathlib.Path(temp)/'bad.zip'
   with zipfile.ZipFile(self.archive) as src,zipfile.ZipFile(p,'w') as dest:
    for name in src.namelist():dest.writestr(name,b'bad' if name.endswith('Rendering/terrain.bundle') else src.read(name))
   with self.assertRaises(ValueError):validate(p)
if __name__=='__main__':unittest.main()
