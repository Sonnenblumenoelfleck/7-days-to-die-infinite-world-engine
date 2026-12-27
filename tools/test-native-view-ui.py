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
if __name__=='__main__':unittest.main()
