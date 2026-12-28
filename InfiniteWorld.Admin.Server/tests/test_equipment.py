import hashlib,errno,json,os,pathlib,subprocess,sys,tempfile,threading,time,unittest
from unittest.mock import patch
sys.path[:0]=[str(pathlib.Path(__file__).resolve().parents[1]),str(pathlib.Path(__file__).resolve().parent)]
import equipment,snapshots
from core import Audit,Problem,private_dir
from equipment import Equipment,classify,conserved,convert,mode_text,plan,read_mode,start_problem
from equipment_fixture import Reader,fill,item
from snapshots import Change,LOCK,MODE_FILE,files
WORLD='a'*32;ID='0f0e0d0c-1111-2222-3333-444455556666'
class Lifecycle:
 def __init__(self):self.lock=threading.Lock()
class Bridge:
 root=None
 def online(self):return False
class Worlds:
 """Only what the maintenance needs of the world management."""
 def __init__(self,base):
  self.root=private_dir(base/'state');self.lifecycle=Lifecycle();self.bridge=Bridge();self.process=None;self.audit=Audit(private_dir(base/'audit'));self.list_at=0
  self.server=base/'w-server';self.client=base/'w-client';self.server.mkdir();self.client.mkdir();fill(self.server)
 def list(self):return {'worlds':[{'id':WORLD,'worldId':ID,'name':'Testwelt','root':str(self.server),'clientRoot':str(self.client),'gameVersion':'fixture','serverBuild':'b1','profile':'p'}]}
def content(root):return {n:None if n.endswith('/') else (root/n).read_bytes() for n,_ in files(root)}
class Base(unittest.TestCase):
 def setUp(self):
  self.temp=tempfile.TemporaryDirectory();self.base=pathlib.Path(self.temp.name);self.worlds=Worlds(self.base);self.root=self.worlds.server;self.service=Equipment(self.worlds);self.before=content(self.root)
  for p in (patch.dict(equipment.READERS,{'fixture':Reader()}),patch.dict(equipment.MODULES,{'classic':'fixture'})):p.start();self.addCleanup(p.stop)
 def tearDown(self):
  for path in self.base.rglob('*'):
   if path.is_file() and not path.is_symlink():path.chmod(0o600)
  self.temp.cleanup()
 def wait(self,job=None):self.service.thread.join(60);self.assertFalse(self.service.guard.locked());self.assertFalse(self.worlds.lifecycle.lock.locked());return self.service.job
 def migrate(self,target='classic'):summary=self.service.plan(WORLD,target);self.service.migrate(WORLD,target,summary['token'],'Testwelt');return summary,self.wait()
 def leftovers(self):return [p.name for p in self.root.iterdir() if p.name.startswith('.iwe-change') or p.name==LOCK]
class Mode(Base):
 def test_module_belongs_to_the_world(self):
  module=self.root/'runtime/Mods'/equipment.MODULE;tool=self.base/'tool'
  def run(command,**_):
   target=pathlib.Path(command[3]);(target/'Config').mkdir(parents=True);(target/'Config/items.xml').write_text('<iwe/>')
   if self.sealing:
    digest=hashlib.sha256(b'<iwe/>').hexdigest();(target/equipment.SEAL).write_text('IWE-CLASSIC-MODULE-1\ncontract=classic-equipment-v1\n'+digest+'  Config/items.xml\n')
   return subprocess.CompletedProcess(command,0,'','')
  with patch.dict(equipment.MODULES,{'classic':equipment.MODULE}),patch('equipment.subprocess.run',run):
   (self.root/MODE_FILE).write_text(mode_text(ID,'classic'));self.assertIsNotNone(start_problem(self.root,ID));self.sealing=False
   with self.assertRaises(RuntimeError):equipment.install_module(tool,self.root)
   self.assertFalse(module.exists());self.sealing=True;equipment.install_module(tool,self.root);self.assertIsNone(start_problem(self.root,ID))
   (module/'Config/items.xml').write_text('<iwe> </iwe>');self.assertIsNotNone(start_problem(self.root,ID));(module/'Config/items.xml').write_text('<iwe/>');(module/'more').write_text('');self.assertIsNotNone(start_problem(self.root,ID));(module/'more').unlink()
   (self.root/MODE_FILE).write_text(mode_text(ID,'modern'));self.assertIsNotNone(start_problem(self.root,ID))
   # Even with a reader the real module cannot be migrated yet.
   for target in ('classic','modern'):self.assertIsNotNone(self.service.direction('modern' if target=='classic' else 'classic',target,'fixture'))
 def test_choice_is_fixed_checked_and_never_guessed(self):
  self.assertEqual(read_mode(self.root,ID),'modern');self.service.fix((self.root,self.worlds.client),ID,'modern','Testwelt');self.assertEqual(read_mode(self.root,ID),'modern');self.assertIsNone(start_problem(self.root,ID))
  path=self.root/MODE_FILE;good=path.read_text()
  for bad in ('',good.replace('modern','classic'),good[:-2],good+'x',good.replace(ID,'other')):
   with self.subTest(bad[:40]):
    path.write_text(bad)
    with self.assertRaises(Problem):read_mode(self.root,ID)
    self.assertIn('beschädigt',start_problem(self.root,ID))
 def test_classic_world_needs_module_and_acknowledgement(self):
  with self.assertRaises(Problem):self.service.validate_choice('classic','Neue Welt')
  first=self.service.acknowledge('Neue Welt');self.service.validate_choice('classic','Neue Welt');self.assertEqual(Equipment(self.worlds).acknowledge('Neue Welt'),first)
  with self.assertRaises(Problem):self.service.validate_choice('classic','Andere Welt')
  with patch.dict(equipment.MODULES,clear=True):
   equipment.MODULES['modern']='game'
   with self.assertRaises(Problem):self.service.validate_choice('classic','Neue Welt')
   (self.root/MODE_FILE).write_text(mode_text(ID,'classic'));self.assertIn('klassische',start_problem(self.root,ID))
  for mode in (None,True,'Legacy',''):
   with self.assertRaises(Problem):self.service.validate_choice(mode,'Neue Welt')
 def test_real_game_is_blocked_in_both_directions(self):
  with patch.dict(equipment.READERS,clear=True):
   row=self.service.overview()['worlds'][0];self.assertEqual(row['migrationBlocked'],equipment.NO_READER)
   with self.assertRaises(Problem):self.service.plan(WORLD,'classic')
   self.service.migrate(WORLD,'classic','x','Testwelt');self.assertEqual(self.wait()['state'],'Failed')
  self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[])
 def test_real_world_management_refuses(self):
  from worlds import Worlds as Real
  real=Real({'WorldStateDirectory':str(self.base/'real')},Bridge(),self.worlds.audit)
  try:
   with patch.dict(equipment.MODULES,clear=True):
    equipment.MODULES['modern']='game'
    for mode in ('classic','Legacy',None):
     with self.assertRaises(Problem):real.create({'name':'Neue Welt','seed':'1','equipment':mode})
   self.assertEqual(real.jobs,{});(self.root/'.iwe-world').write_text('IWE\nid='+ID+'\n');real.may_start(self.root);(self.root/LOCK).write_text('{}')
   with self.assertRaises(Problem):real.may_start(self.root)
   with self.assertRaises(Problem):real.preflight_target({'root':str(self.root)})
  finally:real.close()
class Backup(Base):
 def test_snapshot_is_complete_and_verified(self):
  self.service.snapshot(WORLD);job=self.wait();self.assertEqual(job['state'],'Done',job['error']);row=self.service.snapshots.list(WORLD)[0];self.assertEqual((row['players'],row['mode'],row['modBuild'],row['damaged']),(3,'modern','b1',False))
  value=self.service.snapshots.verify(WORLD,row['id']);self.assertEqual(set(value['files']),set(self.before));self.assertNotIn('userdata/IWE/Admin/key',value['files']);self.assertNotIn('userdata/Saves/serveradmin.xml',value['files']);self.assertIn('userdata/Saves/World/Game/Region/empty/',value['files']);self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[])
 def test_damaged_snapshot_is_recognised(self):
  self.service.snapshot(WORLD);ident=self.wait()['result']['snapshot'];folder=self.service.snapshots.folder(WORLD,ident);data=folder/'data/userdata/IWE/abc/world.sqlite';data.chmod(0o600);raw=data.read_bytes();data.write_bytes(raw[:-1]+b'x')
  self.service.verify(WORLD,ident);self.assertIn('world.sqlite',self.wait()['error']);self.service.restore(WORLD,ident,'Testwelt');self.assertEqual(self.wait()['state'],'Failed');self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[])
  data.write_bytes(raw);self.service.verify(WORLD,ident);self.assertEqual(self.wait()['state'],'Done');m=folder/'manifest.json';m.chmod(0o600);m.write_text(m.read_text().replace('"players": 3','"players": 4'));self.assertTrue(self.service.snapshots.list(WORLD)[0]['damaged'])
 def test_full_disk_and_write_errors_change_nothing(self):
  with patch('snapshots.shutil.disk_usage') as usage:usage.return_value.free=1000;self.service.snapshot(WORLD);self.assertIn('Speicherplatz',self.wait()['error'])
  real=snapshots.copy
  def full(a,b):
   if b.name=='world.sqlite':raise OSError(errno.ENOSPC,'No space left on device')
   return real(a,b)
  with patch('snapshots.copy',full):self.service.snapshot(WORLD);self.assertEqual(self.wait()['state'],'Failed')
  self.assertEqual(self.service.snapshots.list(WORLD),[]);self.assertEqual(list((self.worlds.root/'snapshots'/WORLD).iterdir()),[]);self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[])
 def test_file_that_changes_or_is_a_link(self):
  real=snapshots.copy;ttp=self.root/'userdata/Saves/World/Game/Player/b.ttp'
  def touched(a,b):
   r=real(a,b)
   if a==ttp:a.write_bytes(b'new')
   return r
  with patch('snapshots.copy',touched):self.service.snapshot(WORLD);self.assertIn('verändert',self.wait()['error'])
  (self.root/'userdata/Saves/World/link').symlink_to('/etc/hostname');self.service.snapshot(WORLD);self.assertIn('gewöhnliche Datei',self.wait()['error'])
 def test_restore_keeps_the_present_state_and_the_admin_list(self):
  self.service.snapshot(WORLD);ident=self.wait()['result']['snapshot'];player=self.root/'userdata/Saves/World/Game/Player/a.ttp';player.write_bytes(b'later progress');(self.root/'userdata/Saves/World/Game/new.dat').write_bytes(b'n');(self.root/'userdata/Saves/serveradmin.xml').write_text('<admins>new</admins>');later=content(self.root)
  with self.assertRaises(Problem):self.service.restore(WORLD,ident,'testwelt')
  self.service.restore(WORLD,ident,'Testwelt');job=self.wait();self.assertEqual(job['state'],'Done',job['error']);self.assertEqual(content(self.root),self.before);self.assertIn('new',(self.root/'userdata/Saves/serveradmin.xml').read_text());self.assertEqual((self.root/'userdata/IWE/Admin/key').read_text(),'secret')
  self.service.restore(WORLD,job['result']['safety'],'Testwelt');self.assertEqual(self.wait()['state'],'Done');self.assertEqual(content(self.root),later);self.assertEqual(self.leftovers(),[])
 def test_running_server_and_parallel_jobs_are_refused(self):
  process=subprocess.Popen([sys.executable,'-c','import time;time.sleep(30)','-UserDataFolder='+str(self.root/'userdata')])
  try:
   time.sleep(.2)
   with self.assertRaises(Problem):self.service.snapshot(WORLD)
   with self.assertRaises(Problem):self.service.plan(WORLD,'classic')
  finally:process.kill();process.wait()
  self.assertFalse(self.service.guard.locked());self.worlds.lifecycle.lock.acquire()
  with self.assertRaises(Problem):self.service.snapshot(WORLD)
  self.worlds.lifecycle.lock.release();hold=threading.Event();begun=threading.Event();real=snapshots.copy
  with patch('snapshots.copy',lambda a,b:(begun.set(),hold.wait(10),real(a,b))[2]):
   self.service.snapshot(WORLD);self.assertTrue(begun.wait(10));self.assertIsNotNone(start_problem(self.root,ID))
   for again in (lambda:self.service.snapshot(WORLD),lambda:self.service.migrate(WORLD,'classic','x','Testwelt'),lambda:self.service.rollback(WORLD,'Testwelt')):
    with self.assertRaises(Problem):again()
   hold.set();self.assertEqual(self.wait()['state'],'Done')
class Items(unittest.TestCase):
 def test_unknown_items_and_parts_block(self):
  c=Reader.catalogue;self.assertEqual([classify(i,c,'modern') for i in (item('steel'),item('modernVest'),item('modernPlateMod'),item('classicPuffer'),item('gone'),{'count':1},item('steel',0),item('gunPistol',mods=[item('gone')]))],['kept','armor','part','foreign','unknown','unknown','unknown','unknown'])
  box=lambda *i:[{'id':'x','owner':'a','player':True,'items':list(i)}];self.assertTrue(plan(box(item('gone')),c,'modern','classic')['blocked']);self.assertTrue(plan(box(item('modernVest',mods=[item('gone')])),c,'modern','classic')['blocked']);self.assertFalse(plan(box(item('modernVest'),None),c,'modern','classic')['blocked'])
 def test_loss_change_and_duplicates_are_found(self):
  before=[{'id':'x','owner':'a','player':True,'items':[item('steel',5),item('modernVest',mods=[item('modernPlateMod')]),None]}];after,archive=convert(before,Reader.catalogue,'modern');self.assertTrue(conserved(before,after,archive));self.assertEqual(archive[0]['item'],before[0]['items'][1]);self.assertEqual(after[0]['items'],[item('steel',5),None,None])
  self.assertFalse(conserved(before,after,[]));self.assertFalse(conserved(before,after,archive*2));self.assertFalse(conserved(before,before,archive))
  for bad in ([None,None,None],[item('steel',4),None,None],[item('steel',5),None,item('steel',5)],[item('steel',5,use=.26),None,None]):self.assertFalse(conserved(before,[dict(after[0],items=bad)],archive))
class Migration(Base):
 def test_both_directions(self):
  summary,job=self.migrate();self.assertEqual(job['state'],'Done',job['error']);self.assertEqual({k:summary[k] for k in ('players','playersAffected','armor','parts','modifications','dyes','unknown')},{'players':3,'playersAffected':2,'armor':4,'parts':1,'modifications':1,'dyes':1,'unknown':0});self.assertEqual(job['result']['archived'],5)
  self.assertEqual(read_mode(self.root,ID),'classic');self.assertEqual((self.worlds.client/MODE_FILE).read_bytes(),(self.root/MODE_FILE).read_bytes());self.assertIsNone(start_problem(self.root,ID));self.assertEqual(self.leftovers(),[])
  after=content(self.root);same=[n for n in self.before if not n.endswith('.items.json')];self.assertTrue(all(after[n]==self.before[n] for n in same));old=Reader();boxes={b['id']:b['items'] for b in old.read(self.root)}
  self.assertEqual(boxes['userdata/Saves/World/Game/Player/a.items.json#equipment'],[None,None]);self.assertEqual(boxes['userdata/Saves/World/Game/Player/a.items.json#bag'][0]['mods'][0]['name'],'modScope');self.assertEqual(len([i for i in boxes['userdata/Saves/World/Game/Player/b.items.json#bag'] if i]),45)
  archive=json.loads(next((self.root/'userdata/IWE/EquipmentArchive').iterdir()).read_text());self.assertEqual(sorted(i['item']['name'] for i in archive['items']),['modernHelmet','modernHelmet','modernPlateMod','modernVest','modernVest'])
  path=self.root/'userdata/Saves/World/Game/Player/c.items.json';value=json.loads(path.read_text());value['parts']['equipment'][0]=item('classicSteelHelmet',mods=[item('classicLiner')]);value['parts']['bag']=[item('steel',7)];path.write_text(json.dumps(value,sort_keys=True))
  summary,job=self.migrate('modern');self.assertEqual((job['state'],summary['armor']),('Done',1));self.assertEqual(read_mode(self.root,ID),'modern');self.assertEqual(json.loads(path.read_text())['parts']['bag'],[item('steel',7)]);self.assertEqual(len(list((self.root/'userdata/IWE/EquipmentArchive').iterdir())),2)
  self.service.migrate(WORLD,'modern',self.service.token(self.root),'Testwelt');self.assertIn('bereits',self.wait()['error']);self.assertEqual(len(self.service.snapshots.list(WORLD)),2)
 def test_stale_plan_and_wrong_name(self):
  token=self.service.plan(WORLD,'classic')['token'];(self.root/'userdata/Saves/World/Game/Player/a.ttp').write_bytes(b'played')
  with self.assertRaises(Problem):self.service.migrate(WORLD,'classic',token,'Welt')
  self.service.migrate(WORLD,'classic',token,'Testwelt');self.assertIn('geändert',self.wait()['error']);self.assertEqual(self.leftovers(),[])
 def test_damaged_data_blocks_before_any_change(self):
  path=self.root/'userdata/Saves/World/Game/Player/a.items.json';good=path.read_text();value=json.loads(good);value['parts']['bag'][0]['mods']=[item('modFromElsewhere')]
  for text in (json.dumps(value),good[:50]):
   path.write_text(text);now=content(self.root);self.service.migrate(WORLD,'classic',self.service.token(self.root),'Testwelt');job=self.wait();self.assertEqual(job['state'],'Failed');self.assertEqual(content(self.root),now);self.assertEqual(self.leftovers(),[])
 def test_error_in_every_step_returns_to_the_original(self):
  for step in ('Snapshot','Planned','Staged','Validated','BeforeSwap','Swapping','Swapped'):
   with self.subTest(step):
    def fail(at):
     if at==step:raise OSError(errno.EIO,'injected')
    self.service.fail=fail;_,job=self.migrate();self.assertEqual(job['state'],'Failed');self.assertIn('wiederhergestellt',job['error']);self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[]);self.assertIsNone(start_problem(self.root,ID))
  self.service.fail=lambda s:None;self.assertEqual(self.migrate()[1]['state'],'Done')
 def test_wrong_target_state_is_found(self):
  for damage in (lambda boxes:boxes[0]['items'].__setitem__(0,None),lambda boxes:boxes[-1]['items'].append(item('steel',5)),lambda boxes:boxes[1]['items'].__setitem__(0,item('steel',21))):
   real=Reader.write
   def write(reader,root,boxes):boxes=json.loads(json.dumps(boxes));damage(boxes);real(reader,root,boxes)
   with patch.object(Reader,'write',write):_,job=self.migrate();self.assertIn('nicht vollständig',job['error']);self.assertEqual(content(self.root),self.before)
 def test_failed_rollback_keeps_the_world_locked_until_it_works(self):
  def fail(at):
   if at=='Swapped':raise OSError('injected')
  self.service.fail=fail
  with patch.object(Change,'restore',side_effect=OSError('disk')):_,job=self.migrate()
  self.assertIn('Wiederherstellung fehlgeschlagen',job['error']);self.assertIsNotNone(start_problem(self.root,ID));row=self.service.overview()['worlds'][0]['maintenance'];self.assertEqual((row['state'],row['failedAt'],row['target']),('Failed','Swapped','classic'));self.assertTrue(row['snapshot'])
  with self.assertRaises(Problem):self.service.rollback(WORLD,'x')
  self.service.rollback(WORLD,'Testwelt');job=self.wait();self.assertEqual(job['state'],'Done',job['error']);self.assertEqual(content(self.root),self.before);self.assertIsNone(start_problem(self.root,ID));self.assertFalse((self.worlds.client/MODE_FILE).exists())
  history=[json.loads(p.read_text()) for p in (self.root/'logs').glob('maintenance-*.json')];self.assertEqual([h['state'] for h in history],['RolledBack']);self.assertIn('injected',history[0]['error']);self.service.rollback(WORLD,'Testwelt');self.assertIn('Keine unvollständige',self.wait()['error'])
 def test_unreadable_journal_is_not_guessed(self):
  (self.root/LOCK).write_text('{');self.assertIsNotNone(start_problem(self.root,ID));self.service.rollback(WORLD,'Testwelt');self.assertEqual(self.wait()['state'],'Failed');self.assertTrue((self.root/LOCK).exists());self.assertEqual(content(self.root),self.before)
class Killed(Base):
 """The process dies without any cleanup, as in a power failure. A new process has to find its way."""
 CHILD='''
import os,sys,pathlib,time
sys.path[:0]=[%r,%r]
import equipment,snapshots
from equipment_fixture import Reader
from unittest.mock import patch
import test_equipment as t
equipment.READERS['fixture']=Reader();equipment.MODULES['classic']='fixture'
class W(t.Worlds):
 def __init__(self,base):
  self.root=base/'state';self.lifecycle=t.Lifecycle();self.bridge=t.Bridge();self.process=None;self.audit=t.Audit(base/'audit');self.list_at=0;self.server=base/'w-server';self.client=base/'w-client'
base=pathlib.Path(sys.argv[1]);point=sys.argv[2];s=equipment.Equipment(W(base));count=[0]
s.fail=lambda at:os._exit(9) if at==point else None
if point.startswith('rename'):
 real=pathlib.Path.rename
 def rename(self,target):
  r=real(self,target)
  if '.iwe-change' in str(target)+str(self):
   count[0]+=1
   if count[0]==int(point[6:]):os._exit(9)
  return r
 pathlib.Path.rename=rename
if point=='copy':
 real=snapshots.copy
 def copy(a,b):
  count[0]+=1
  if count[0]==4:os._exit(9)
  return real(a,b)
 snapshots.copy=copy
if sys.argv[3]=='migrate':s.migrate(t.WORLD,'classic',s.token(base/'w-server'),'Testwelt')
else:s.rollback(t.WORLD,'Testwelt')
s.thread.join();os._exit(0 if s.job['state']=='Done' else 5)
'''%(str(pathlib.Path(__file__).resolve().parents[1]),str(pathlib.Path(__file__).resolve().parent))
 def child(self,point,action='migrate'):return subprocess.run([sys.executable,'-c',self.CHILD,str(self.base),point,action],capture_output=True,text=True,timeout=60)
 def test_every_point(self):
  for point in ('copy','Snapshot','Staged','Validated','rename1','rename3','rename5','Swapped'):
   with self.subTest(point):
    result=self.child(point);self.assertEqual(result.returncode,9,result.stderr);self.assertIsNotNone(start_problem(self.root,ID));service=Equipment(self.worlds);self.service=service
    if point in ('rename3','Swapped'):self.assertEqual(self.child('rename2','rollback').returncode,9)
    service.rollback(WORLD,'Testwelt');job=self.wait();self.assertEqual(job['state'],'Done',job['error']);self.assertEqual(content(self.root),self.before);self.assertEqual(self.leftovers(),[]);self.assertIsNone(start_problem(self.root,ID))
  result=self.child('never');self.assertEqual(result.returncode,0,result.stderr);self.assertEqual(read_mode(self.root,ID),'classic')
if __name__=='__main__':unittest.main()
