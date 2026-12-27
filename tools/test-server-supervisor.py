#!/usr/bin/env python3
"""Supervisor decisions with short shell processes in place of the game server."""
import json,os,pathlib,signal,subprocess,sys,tempfile,threading,time,unittest
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from server_supervisor import Supervisor,scan
class SupervisorTests(unittest.TestCase):
 def setUp(self):self.tmp=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.tmp.name);self.logs=self.root/'logs';self.logs.mkdir();self.pauses=[]
 def tearDown(self):self.tmp.cleanup()
 def make(self,script,restarts=0,**kw):
  # Every start writes its own native log, as the launcher does.
  prefix='log="'+str(self.logs)+'/manual-server-$(date +%s%N).log"; '
  return Supervisor(self.root,['bash','-c',prefix+script],restarts,sleep=self.pauses.append,**kw)
 def report(self):return json.loads((self.logs/'supervisor-last-exit.json').read_text())
 def crashes(self):return len(list(self.logs.glob('crash-*.json')))
 def test_regular_end(self):
  self.assertEqual(self.make('echo "SESSION_READY SHUTDOWN_COMPLETE sessionClosed=True" >$log',5).run(),0);r=self.report();self.assertTrue(r['expected']);self.assertEqual((r['restart'],self.crashes(),self.pauses),('regular-end',0,[]))
 def test_exit_zero_without_clean_save_is_not_regular(self):
  self.make('echo SESSION_READY >$log').run();self.assertFalse(self.report()['expected']);self.assertEqual(self.crashes(),1)
 def test_default_never_restarts(self):
  self.assertEqual(self.make('printf "SESSION_READY\\nIWE_HEALTH state=Degraded reason=x\\nCaught fatal signal - signo:11\\n" >$log; exit 3').run(),3);r=self.report();self.assertEqual(r['restart'],'automatic-restart-disabled');self.assertEqual(self.pauses,[]);self.assertIn('Caught fatal signal',r['crashMarkers'][0]);self.assertIn('state=Degraded',r['lastHealth']);self.assertTrue(r['logTail'])
 def test_signal_is_recorded(self):
  self.assertEqual(self.make('echo SESSION_READY >$log; kill -SEGV $$').run(),128+11);self.assertEqual(self.report()['signal'],11)
 def test_consistency_error_blocks_restart(self):
  for marker in ('IWE_SAFE_STATE reason=store','IWE_FAULT severity=Critical component=store','SHUTDOWN_SAVE_FAILED x'):
   with self.subTest(marker):self.make('printf "SESSION_READY\\n'+marker+'\\n" >$log; exit 1',5).run();self.assertEqual(self.report()['restart'],'consistency-error-needs-operator');self.assertEqual(self.pauses,[])
 def test_refused_game_version_blocks_restart(self):
  self.assertEqual(self.make('printf "SESSION_READY\\nIWE_COMPATIBILITY_REJECTED status=Incompatible component=TerrainGeneration\\n" >$log; exit 78',5).run(),78);r=self.report();self.assertEqual((r['restart'],self.pauses),('game-version-not-compatible',[]));self.assertIn('TerrainGeneration',r['compatibilityRefusal'][0])
 def test_lost_database_waits_for_operator(self):
  self.assertEqual(self.make('printf "IWE_WORLD_START_REFUSED reason=World_a:_the_IWE_database_is_missing existingData=unchanged\n" >$log; exit 78',5).run(),78);self.assertEqual((self.report()['restart'],self.pauses),('world-database-needs-operator',[]))
 def test_never_ready_blocks_restart(self):self.make('echo start >$log; exit 1',5).run();self.assertEqual(self.report()['restart'],'server-never-became-ready')
 def test_missing_log_blocks_restart(self):self.make('exit 1',5).run();self.assertEqual(self.report()['restart'],'no-server-log')
 def test_crash_loop_stops(self):
  self.make('echo SESSION_READY >$log; exit 1',2).run();self.assertEqual(self.pauses,[10,30]);self.assertEqual(self.report()['restart'],'crash-loop');self.assertEqual(self.crashes(),3)
 def test_requested_stop(self):
  s=self.make('trap "exit 143" TERM; echo SESSION_READY >$log; while :; do sleep .05; done',5);threading.Timer(.6,lambda:s.stop(signal.SIGTERM)).start();began=time.monotonic();s.run();self.assertLess(time.monotonic()-began,10);self.assertEqual(self.report()['restart'],'stop-requested');self.assertEqual(self.crashes(),0)
 def test_limits_and_large_log(self):
  self.assertRaises(ValueError,Supervisor,self.root,['true'],6);self.assertRaises(ValueError,Supervisor,self.root/'missing',['true']);big=self.logs/'big.log'
  with big.open('w') as f:
   f.write('SESSION_READY\nIWE_SAFE_STATE early\n')
   for _ in range(40):f.write('x'*99999+'\n')
  found=scan(big);self.assertTrue(found['ready']);self.assertEqual(found['unsafe'],['IWE_SAFE_STATE early'])
if __name__=='__main__':unittest.main()
