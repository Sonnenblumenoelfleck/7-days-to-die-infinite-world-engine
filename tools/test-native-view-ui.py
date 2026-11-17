"""Packaging contract only; actual b10 UI parsing is a separate native test."""
import csv,pathlib,unittest,xml.etree.ElementTree as ET
ROOT=pathlib.Path(__file__).resolve().parents[1]
class NativeViewUI(unittest.TestCase):
 def test_no_empty_attribute_setters(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml')
  for node in doc.getroot().findall('set'):
   if '/@' in node.get('xpath',''):self.assertTrue((node.text or '').strip(),'b10 rejects empty XML.SetByXPath attribute replacement')
 def test_numeric_native_entry_has_valid_localizations(self):
  doc=ET.parse(ROOT/'Packaging/TerrainClient/Config/XUi_Menu/windows.xml');sets={n.get('xpath'):n.text for n in doc.getroot().findall('set')};prefix=next(v for k,v in sets.items() if "@name='ViewDistance'" in k and k.endswith('/@localization_prefix'));values=next(v for k,v in sets.items() if "@name='ViewDistance'" in k and k.endswith('/@values')).split(',');self.assertEqual(values,[str(n) for n in range(4,13)])
  with (ROOT/'Packaging/TerrainClient/Config/Localization.txt').open() as f:labels={r['Key']:r for r in csv.DictReader(f)}
  for value in values:self.assertEqual(labels[prefix+value]['english'],value)
if __name__=='__main__':unittest.main()
