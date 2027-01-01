"""Packaging contract only; actual b10 UI parsing is a separate native test."""
import csv,pathlib,unittest,xml.etree.ElementTree as ET
ROOT=pathlib.Path(__file__).resolve().parents[1]
class NativeViewUI(unittest.TestCase):
 def test_no_empty_attribute_setters(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml')
  for node in doc.getroot().findall('set'):
   if '/@' in node.get('xpath',''):self.assertTrue((node.text or '').strip(),'b10 rejects empty XML.SetByXPath attribute replacement')
 def test_numeric_native_entry_has_valid_localizations(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml');sets={n.get('xpath'):n.text for n in doc.getroot().findall('set')};prefix=next(v for k,v in sets.items() if "@name='ViewDistance'" in k and k.endswith('/@localization_prefix'));values=next(v for k,v in sets.items() if "@name='ViewDistance'" in k and k.endswith('/@values')).split(',');self.assertEqual(values,[str(n) for n in range(4,65)])
  with (ROOT/'Packaging/TerrainClient/Config/Localization.txt').open() as f:labels={r['Key']:r for r in csv.DictReader(f)}
  for value in values:self.assertEqual(labels[prefix+value]['english'],value)
 def test_minimap_tab_matches_its_code(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml');code=(ROOT/'InfiniteWorld.Terrain.Experiment/HudMinimap.cs').read_text();import re
  wanted=set(re.findall(r'(?:Switch|List)\("(\w+)"\)',code));tabs=[n for n in doc.getroot().iter('rect') if n.get('name')=='iweMapTab'];self.assertEqual(len(tabs),2)
  with (ROOT/'Packaging/TerrainClient/Config/Localization.txt').open() as f:rows=list(csv.reader(f))
  self.assertEqual({len(r) for r in rows if r},{7});labels={r[0] for r in rows if r};self.assertEqual(len(labels),len([r for r in rows if r]))
  for tab in tabs:
   boxes={n.get('name'):n for n in tab.iter('combobox')};self.assertEqual(set(boxes),wanted)
   for n in tab.iter('label'):
    if n.get('text_key'):self.assertIn(n.get('text_key'),labels)
   for n in boxes.values():
    if n.get('localization_prefix','').startswith('iwe'):
     for v in n.get('values').split(','):self.assertIn(n.get('localization_prefix')+v,labels)
 def test_farm_tab_matches_its_code(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml');code=(ROOT/'InfiniteWorld.Terrain.Experiment/NativeFarming.cs').read_text();import re
  wanted=set(re.findall(r'=Switch\("(\w+)"\)',code));self.assertEqual(wanted,{'iweFarmProgress','iweFarmHint'});tabs=[n for n in doc.getroot().iter('rect') if n.get('name')=='iweFarmTab'];self.assertEqual(len(tabs),2)
  with (ROOT/'Packaging/TerrainClient/Config/Localization.txt').open() as f:labels={r[0] for r in csv.reader(f) if r}
  for tab in tabs:
   self.assertIn(tab.get('tab_key'),labels);self.assertEqual({n.get('name') for n in tab.iter('combobox')},wanted)
   for n in tab.iter('label'):
    if n.get('text_key'):self.assertIn(n.get('text_key'),labels)
  self.assertIn('iweFarmNote',labels)
 def test_lod_tab_matches_its_code(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml');code=(ROOT/'InfiniteWorld.Terrain.Experiment/LodGraphicsController.cs').read_text();import re
  wanted=set(re.findall(r'Combo\("(\w+)"\)',code))|{'iweEnabled'};tabs=[n for n in doc.getroot().iter('rect') if n.get('name')=='iweLodTab'];self.assertEqual(len(tabs),2)
  with (ROOT/'Packaging/TerrainClient/Config/Localization.txt').open() as f:labels={r[0] for r in csv.reader(f) if r}
  # One choice per value of the setting: LodGraphicsSettings.Validate.
  sizes={'iweObjects':5,'iweBuildings':4,'iweNearDetail':4,'iweShadows':5,'iweTransition':3,'iweHaze':2,'iweGeometry':3,'iweMaterial':3,'iweUploads':4,'iweCache':6,'iweTiles':2,'iweRadius':5,'iweProfile':5,'iweNativeDistance':61}
  for tab in tabs:
   boxes={n.get('name'):n for n in tab.iter('combobox')};self.assertEqual(set(boxes),wanted)
   for name,count in sizes.items():self.assertEqual(len(boxes[name].get('values').split(',')),count,name)
   for n in list(tab.iter('label'))+list(boxes.values()):
    for key in (n.get('text_key'),n.get('tooltip_key')):
     if key:self.assertIn(key,labels)
   for n in boxes.values():
    if n.get('localization_prefix','').startswith('iwe'):
     for v in n.get('values').split(','):self.assertIn(n.get('localization_prefix')+v,labels)
   grid=next(tab.iter('grid'));self.assertLessEqual(len(grid)*int(grid.get('cell_height')),470,'rows must end above the buttons')
if __name__=='__main__':unittest.main()
