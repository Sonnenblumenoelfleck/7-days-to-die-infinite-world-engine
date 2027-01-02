import pathlib,struct,sys,tempfile,unittest
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from equipment import names,save_problem
def packed(*all):return struct.pack('<ii',1,len(all))+b''.join(struct.pack('<i',i)+bytes([len(n)])+n.encode() for i,n in enumerate(all))
class SaveProblem(unittest.TestCase):
 """The launcher also protects builds that do not check their saves themselves."""
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);self.root=pathlib.Path(self.temp.name);mod=self.root/'runtime/Mods/InfiniteWorldEngine';(mod/'Config').mkdir(parents=True);self.mod=mod
  (mod/'Config/blocks.xml').write_text('<configs><append xpath="/blocks"><block name="IWE_growLight"/></append></configs>');self.save=self.root/'userdata/Saves/World/Game';self.save.mkdir(parents=True);self.iwe=self.root/'userdata/IWE/key';self.iwe.mkdir(parents=True)
 def library(self,text):(self.mod/'InfiniteWorld.Core.dll').write_bytes(b'MZ\0\1'+text.encode('utf-16-le')+b'\x01rest')
 def test_blocks(self):
  self.assertIsNone(save_problem(self.root));f=self.save/'blockmappings.nim';f.write_bytes(packed('air','oldModBlock','IWE_growLight'));self.assertIsNone(save_problem(self.root))
  data=packed('air','IWE_growLight','IWE_waterPump');f.write_bytes(data);p=save_problem(self.root);self.assertIn('IWE_waterPump',p);self.assertNotIn('growLight',p);self.assertEqual(f.read_bytes(),data)
  f.write_bytes(data[:-3]);self.assertIsNone(names(f));self.assertIsNone(save_problem(self.root))
 def test_items(self):
  (self.save/'itemmappings.nim').write_bytes(packed('foodCropCorn','IWE_growLight'));self.assertIsNone(save_problem(self.root));(self.save/'itemmappings.nim').write_bytes(packed('IWE_module'));self.assertIn('Gegenstände',save_problem(self.root))
 def test_data(self):
  (self.iwe/'features.txt').write_text('IWE-FEATURES-1\nbloodmoon=1\nplants=3\ncheck=00\n');self.library('IWE-DATA;plants=3;bloodmoon=1;');self.assertIsNone(save_problem(self.root))
  self.library('IWE-DATA;plants=2;bloodmoon=1;');self.assertIn('plants 3',save_problem(self.root));self.library('older build');p=save_problem(self.root);self.assertIn('bloodmoon 1',p);self.assertIn('plants 3',p)
 def test_source_and_reader_agree(self):
  text=(pathlib.Path(__file__).resolve().parents[2]/'InfiniteWorld.Core/WorldFeatures.cs').read_text();import re;formats=re.search(r'Formats="([^"]+)"',text)[1];self.assertRegex(formats,r'^IWE-DATA;(?:\w+=\d+;)+$')
if __name__=='__main__':unittest.main()
