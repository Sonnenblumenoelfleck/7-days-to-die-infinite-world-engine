import json,pathlib,sys,tempfile,unittest,xml.etree.ElementTree as ET
from unittest.mock import Mock,patch
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
from lifecycle import Lifecycle
from core import Problem
class LifecycleTests(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.temp.name);(self.root/'runtime').mkdir();self.config=self.root/'runtime/serverconfig.xml';self.config.write_text('<ServerSettings><property name="ServerMaxPlayerCount" value="8"/><property name="ServerPort" value="26990"/><property name="ServerPassword" value="secret"/></ServerSettings>');self.world={'name':'Test','root':str(self.root),'clientRoot':'unused','id':'a'*32,'worldId':'b'*32,'compatible':True};self.snap={'maxPlayers':8,'pid':123,'worldId':'b'*32,'instance':'c'*32};self.worlds=Mock();self.worlds.root=self.root;self.worlds.bridge.cfg={};self.l=Lifecycle(self.worlds);self.l.current=Mock(return_value=(self.world,self.snap))
 def tearDown(self):self.temp.cleanup()
 def test_slots_atomic_backup_and_active_distinction(self):
  before=self.config.read_bytes();result=self.l.slots(16);self.assertEqual((result['active'],result['pending'],result['restartRequired']),(8,16,True));backups=list(self.config.parent.glob('*.backup-*'));self.assertEqual(len(backups),1);self.assertEqual(backups[0].read_bytes(),before);cfg=dict((e.get('name'),e.get('value')) for e in ET.parse(self.config).getroot());self.assertEqual(cfg['ServerPassword'],'secret');self.assertEqual(cfg['ServerPort'],'26990');self.assertEqual(json.loads((self.root/'server-runtime-settings.json').read_text())['maxPlayers'],16)
 def test_interrupted_journal_not_reported_ready(self):
  (self.root/'server-lifecycle.json').write_text(json.dumps({'state':'Stopping','world':'test'}))
  service=Lifecycle(self.worlds);self.assertEqual(service.job['state'],'Failed');self.worlds._start_world.assert_not_called()
 def test_offline_selected_world_slots(self):
  self.l.current.side_effect=Problem(409,'offline');self.worlds.bridge.online.return_value=False;self.worlds.process=None;self.worlds.selected.return_value={'id':self.world['id']};self.worlds.list.return_value={'worlds':[self.world]}
  result=self.l.slots(24);self.assertFalse(result['running']);self.assertIsNone(result['active']);self.assertEqual(result['pending'],24)
 def test_online_mismatch_never_falls_back_to_selected_world(self):
  self.l.current.side_effect=Problem(409,'wrong active world');self.worlds.bridge.online.return_value=True
  with self.assertRaises(Problem):self.l.slots(16)
  self.worlds.selected.assert_not_called()
 def test_validation(self):
  for value in (True,'16',0,65,-1,1.2):
   with self.assertRaises(Problem):self.l.slots(value)
 def test_conflicting_controls_rejected(self):
  self.l.lock.acquire()
  try:
   with self.assertRaises(Problem):self.l.slots(16)
   with self.assertRaises(Problem):self.l.restart()
  finally:self.l.lock.release()
 def test_restart_no_console_no_shutdown(self):
  with patch.object(self.l,'identity',return_value=(123,'456')):
   with self.assertRaises(Problem):self.l.restart()
  self.assertFalse(self.l.lock.locked());self.worlds._start_world.assert_not_called()
 def test_fixed_console_commands(self):
  with self.assertRaises(ValueError):self.l.console({},'shutdown; rm -rf /')
 def test_native_save_failure_preserves_process(self):
  self.l.lock.acquire()
  with patch.object(self.l,'owns_port',return_value=True),patch.object(self.l,'identity',return_value=(123,'456')),patch.object(self.l,'console',side_effect=Problem(409,'Save failed')) as console:
   self.l.worker(self.world,self.snap,(123,'456'),{'ServerMaxPlayerCount':'8','TelnetPort':'26993'})
  self.assertEqual(self.l.job['state'],'Failed');console.assert_called_once_with({'ServerMaxPlayerCount':'8','TelnetPort':'26993'},'saveworld');self.worlds._start_world.assert_not_called();self.assertFalse(self.l.lock.locked())
 def test_process_change_prevents_commands(self):
  self.l.lock.acquire()
  with patch.object(self.l,'identity',return_value=(123,'DIFFERENT')),patch.object(self.l,'console') as console:self.l.worker(self.world,self.snap,(123,'456'),{})
  self.assertEqual(self.l.job['state'],'Failed');console.assert_not_called()
if __name__=='__main__':unittest.main()
