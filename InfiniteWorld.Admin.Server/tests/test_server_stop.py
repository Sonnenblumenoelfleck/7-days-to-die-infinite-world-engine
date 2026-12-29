"""Orderly and forced end of a server. Every process here is real and started by the test."""
import json,pathlib,socket,subprocess,sys,tempfile,threading,time,unittest
from unittest.mock import Mock
HERE=pathlib.Path(__file__).resolve().parent;sys.path.insert(0,str(HERE.parent))
from lifecycle import Lifecycle
from core import Problem
def free_port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
class Stop(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.base=pathlib.Path(self.temp.name);self.started=[]
 def tearDown(self):
  for p in self.started:
   if p.poll() is None:p.kill()
   p.wait();p.stdout.close()
  self.temp.cleanup()
 def world(self,name,mode):
  root=self.base/name;(root/'runtime').mkdir(parents=True);(root/'logs').mkdir();(root/'userdata/IWE/Admin').mkdir(parents=True);(root/'userdata/save.dat').write_text('kept');port=free_port()
  (root/'runtime/serverconfig.xml').write_text('<ServerSettings><property name="ServerMaxPlayerCount" value="8"/><property name="ServerPort" value="'+str(free_port())+'"/><property name="TelnetEnabled" value="true"/><property name="TelnetPort" value="'+str(port)+'"/></ServerSettings>')
  log=root/'logs/manual-server-1.log';p=subprocess.Popen(['7DaysToDieServer.test',str(HERE/'fake_server.py'),mode,str(port),str(log),'-logfile',str(log),'-UserDataFolder='+str(root/'userdata')],executable=sys.executable,stdout=subprocess.PIPE);self.started.append(p);self.assertEqual(p.stdout.readline().strip(),b'ready')
  return {'name':name,'root':str(root),'worldId':name,'compatible':True},p,log
 def service(self,worlds,active=None,process=None):
  w=Mock();w.root=self.base;w.list.return_value={'worlds':worlds};w.process=process;w.bridge.cfg={};w.bridge.online.return_value=active is not None
  if active is not None:world,p=active;w.bridge.root=pathlib.Path(world['root'])/'userdata/IWE/Admin';w.bridge.data={'pid':p.pid,'worldId':world['worldId'],'instance':'a'}
  l=Lifecycle(w);l.STOP_TIMEOUT=3;l.TERMINATE_TIMEOUT=1.5;return l
 def wait(self,l):
  end=time.monotonic()+40
  while l.lock.locked():
   self.assertLess(time.monotonic(),end,'no result');time.sleep(.05)
  return l.job
 def test_success_saves_first_and_leaves_other_servers_alone(self):
  a,pa,log=self.world('A','good');b,pb,_=self.world('B','good');l=self.service([a,b],(a,pa),pa);l.stop();job=self.wait(l)
  self.assertEqual((job['state'],job['clean'],job['forced']),('Stopped',True,False),job);self.assertEqual(pa.poll(),0);self.assertIsNone(pb.poll());self.assertEqual([x for x in log.read_text().split('\n') if x.startswith('command')],['command saveworld','command shutdown'])
  self.assertEqual((pathlib.Path(a['root'])/'userdata/save.dat').read_text(),'kept');l.worlds._start_world.assert_not_called();self.assertEqual(json.loads((self.base/'server-lifecycle.json').read_text())['state'],'Stopped')
  # Afterwards nothing is left to stop, and the state survives a restart of the dashboard.
  l.worlds.bridge.online.return_value=False;self.assertEqual(Lifecycle(l.worlds).job['state'],'Stopped')
  l=self.service([a]);self.assertRaises(Problem,l.stop);self.assertFalse(l.lock.locked());self.assertRaises(Problem,l.force,'A')
 def test_second_request_and_start_are_refused_meanwhile(self):
  a,p,_=self.world('A','good');l=self.service([a],(a,p),p);results=[]
  def request():
   try:l.stop();results.append('ok')
   except Problem:results.append('refused')
  threads=[threading.Thread(target=request) for _ in range(6)];[t.start() for t in threads];[t.join() for t in threads];self.assertEqual(sorted(results),['ok']+['refused']*5)
  self.assertRaises(Problem,l.restart);from worlds import Worlds
  holder=Mock();holder.lifecycle=l;self.assertRaises(Problem,Worlds.start,holder);holder._start_world.assert_not_called();self.assertEqual(self.wait(l)['state'],'Stopped')
 def test_timeout_keeps_process_and_force_needs_its_own_decision(self):
  a,p,_=self.world('A','stubborn');b,pb,_=self.world('B','good');l=self.service([a,b],(a,p),p);self.assertRaises(Problem,l.force,'A');l.stop();job=self.wait(l);self.assertEqual(job['state'],'Failed');self.assertTrue(job['alive']);self.assertEqual(job['log'],'manual-server-1.log');self.assertIsNone(p.poll());self.assertEqual(l.forceable(),'A')
  self.assertRaises(Problem,l.force,'B');self.assertIsNone(p.poll());l.force('A');job=self.wait(l);self.assertEqual((job['state'],job['forced']),('Stopped',True),job);self.assertEqual(p.poll(),-9);self.assertIsNone(pb.poll());self.assertIn('Speichern',job['error']);self.assertIsNone(l.forceable())
 def test_unconfirmed_save_never_shuts_down(self):
  a,p,log=self.world('A','nosave');l=self.service([a],(a,p),p);l.stop();job=self.wait(l);self.assertEqual(job['state'],'Failed');self.assertIsNone(p.poll());self.assertNotIn('command shutdown',log.read_text());self.assertIsNone(l.forceable())
 def test_end_without_clean_marker_is_reported(self):
  a,p,_=self.world('A','dirty');l=self.service([a],(a,p),p);l.stop();job=self.wait(l);self.assertEqual(job['state'],'Failed');self.assertFalse(job['alive']);self.assertIn('nicht bestätigt',job['error'])
 def test_server_left_by_an_earlier_dashboard(self):
  a,p,_=self.world('A','good');l=self.service([a]);self.assertTrue(l.can_stop());l.stop();
  # Not a child of this dashboard: the test itself has to collect it.
  p.wait(20);self.assertEqual(self.wait(l)['state'],'Stopped')
 def test_foreign_and_ambiguous_servers_are_never_touched(self):
  a,pa,_=self.world('A','good');b,pb,_=self.world('B','good');l=self.service([]);self.assertRaises(Problem,l.stop);l=self.service([a,b]);self.assertRaises(Problem,l.stop);self.assertIsNone(pa.poll());self.assertIsNone(pb.poll());self.assertFalse(l.lock.locked())
if __name__=='__main__':unittest.main()
