#!/usr/bin/env python3
"""Synthetic log fixtures exercise parser rejection; never stored as native evidence."""
import json,pathlib,subprocess,tempfile,unittest
class LiveParser(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);r=pathlib.Path(self.temp.name);self.s=r/'server.log';self.c=r/'client.log'
  common='Version: V 3.4.0 (b10)\nPROFILE_ACCEPTED modBuild='+'a'*24+'\nPLAYABLE_ARMED\n'
  self.s.write_text(common+'HANDSHAKE_ACCEPTED\nPLAYABLE_STATE state=Ready readyChunks=160\nPLAYABLE_STATE state=Playable readyChunks=160\n');self.c.write_text(common+'HANDSHAKE_SERVER_VALIDATED\nPLAYABLE_CLIENT_CONFIRMED\nPLAYABLE_BOUNDARY_REPLACED\nPLAYABLE_RADIATION_REPLACED\n')
 def check(self):return subprocess.run(['python3','tools/validate-playable-live.py',str(self.s),str(self.c)],capture_output=True,text=True)
 def test_positive_control_path_never_proves_survival(self):
  p=self.check();self.assertEqual(p.returncode,0);self.assertFalse(json.loads(p.stdout)['M5BComplete'])
 def test_missing_radiation_execution_denied(self):
  self.c.write_text(self.c.read_text().replace('PLAYABLE_RADIATION_REPLACED',''));self.assertNotEqual(self.check().returncode,0)
 def test_mixed_builds_denied(self):
  self.c.write_text(self.c.read_text().replace('a'*24,'b'*24));self.assertNotEqual(self.check().returncode,0)
if __name__=='__main__':unittest.main()
