#!/usr/bin/env python3
"""Reader for trader places, with an invented miniature game directory. Real names appear nowhere here."""
import pathlib,subprocess,sys,tempfile,unittest
TOOL=pathlib.Path(__file__).with_name('trader_catalogue.py')
CONFIG={'blocks.xml':'<blocks><block name="fixtureBase"><property name="Spawns" value="fixtureEntity"/></block><block name="fixtureSpawner"><property name="Extends" value="fixtureBase"/></block><block name="fixtureBroken"><property name="Spawns" value="fixtureLost"/></block></blocks>',
 'entityclasses.xml':'<e><entity_class name="fixtureEntity"><property name="NPCID" value="fixture_npc"/></entity_class><entity_class name="fixtureLost"><property name="NPCID" value="nobody"/></entity_class></e>',
 'npc.xml':'<npc><npc_info id="fixture_npc" trader_id="7" dialog_id="talk" quest_list="jobs"/></npc>','traders.xml':'<t><trader_info id="7"/></t>','quests.xml':'<q><quest_list id="jobs"/></q>','dialogs.xml':'<d><dialog id="talk"/></d>'}
class TraderCatalogue(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);self.root=pathlib.Path(self.temp.name)/'game';(self.root/'Data/Config').mkdir(parents=True);(self.root/'Data/Prefabs/POIs').mkdir(parents=True)
  for name,text in CONFIG.items():(self.root/'Data/Config'/name).write_text(text)
 def prefab(self,name,block='fixtureSpawner',trader='True',tts=True,**props):
  values=dict(PrefabSize='40, 12, 50',YOffset='-2',RotationToFaceNorth='2',Tags='fixture',TraderArea=trader,POIMarkerType='POISpawn,RoadExit',POIMarkerStart='0,0,0#18,2,0',POIMarkerSize='4,4,4#4,1,2');values.update(props);path=self.root/'Data/Prefabs/POIs'/(name+'.xml')
  path.write_text('<prefab>'+''.join('<property name="%s" value="%s"/>'%p for p in values.items())+'</prefab>');path.with_name(name+'.blocks.nim').write_bytes(b'\1\0\0\0\5\0'+block.encode()+b'\0')
  if tts:path.with_suffix('.tts').write_bytes(b'tts')
 def run_tool(self):
  out=self.root.parent/'out.txt';r=subprocess.run([sys.executable,str(TOOL),str(self.root),str(out)],capture_output=True,text=True);return r,out.read_text().splitlines() if out.exists() else []
 def test_place_with_complete_references(self):
  self.prefab('fixture_one');self.prefab('fixture_house',trader='False');r,rows=self.run_tool();self.assertEqual(r.returncode,0,r.stderr);self.assertEqual(rows,['IWE-TRADER-CATALOGUE-1','fixture_one|fixture||40|12|50|0|2|-2|level||fixture_npc|18,2,0,4,1,2'])
 def test_broken_places_are_left_out(self):
  self.prefab('fixture_one');self.prefab('fixture_lost',block='fixtureBroken');self.prefab('fixture_empty',tts=False);self.prefab('fixture_big',PrefabSize='400,12,50');self.prefab('fixture_odd',Tags='a|b');r,rows=self.run_tool();self.assertEqual(len(rows),2);self.assertEqual(r.stdout.count(' excluded '),4)
 def test_unknown_npc_is_reported_not_guessed(self):
  self.prefab('fixture_one',block='somethingElse');r,rows=self.run_tool();self.assertIn('npc not named by the prefab blocks',r.stdout);self.assertIn('|level|||',rows[1])
 def test_missing_trader_definition(self):
  (self.root/'Data/Config/traders.xml').write_text('<t/>');self.prefab('fixture_one');r,rows=self.run_tool();self.assertNotEqual(r.returncode,0);self.assertIn('trader_id 7 missing in traders.xml',r.stdout)
 def test_game_without_traders(self):
  r,rows=self.run_tool();self.assertNotEqual(r.returncode,0);self.assertIn('no usable trader place',r.stderr);self.assertEqual(rows,[])
if __name__=='__main__':unittest.main()
