"""Equipment system of a world: fixed when the world is created, changed only by a migration.

The classic system is a module of settings in the server of one world (tools/ClassicEquipmentMod.cs). A new world can be created with it. No direction can be
migrated: READERS is empty until a reader for the player and container files has been written against the real game and proven there. Tests register their own.
"""
import collections,copy as copies,hashlib,json,os,pathlib,re,shutil,struct,subprocess,threading,uuid,time
from core import Problem,atomic_write
from snapshots import Change,Snapshots,FINAL,LOCK,MODE_FILE,commands,files,processes,utc
MODES=('modern','classic');CONTRACT='classic-equipment-v1'
# Native modules that make a mode playable, and readers for player and container files per game version.
MODULE='ZY_IweClassicEquipment';SEAL='IWE.ClassicEquipment';MODULES={'modern':'game','classic':MODULE};READERS={}
MISSING='Die Spielanbindung für klassische Slots und Gegenstände fehlt noch. Dafür werden Programmcode und Einstellungen der installierten Spielversion gebraucht (tools/export-equipment-interfaces.sh).'
NO_READER='Für die Spieler- und Containerdateien dieser Spielversion gibt es noch keinen geprüften Leser. Ohne ihn wäre eine Migration nicht sicher.'

def mode_text(world,mode,acknowledged=None):
 if mode not in MODES or not re.fullmatch(r'[A-Za-z0-9-]{1,64}',world):raise ValueError('equipment mode')
 body='IWE-EQUIPMENT-1\nworld='+world+'\nmode='+mode+'\ncontract='+(CONTRACT if mode=='classic' else 'game')+'\n'+('acknowledged='+acknowledged+'\n' if acknowledged else '');return body+'sha256='+hashlib.sha256(body.encode()).hexdigest()+'\n'
def read_mode(root,world):
 """A world without the file is older than this choice and uses the system of the game. A damaged file is never read as 'modern'."""
 path=pathlib.Path(root)/MODE_FILE
 if not path.exists() and not path.is_symlink():return 'modern'
 try:
  text=path.read_text();fields=dict(l.split('=',1) for l in text.splitlines()[1:]);mode=fields['mode']
  if text!=mode_text(world,mode,fields.get('acknowledged')):raise ValueError()
  return mode
 except (OSError,ValueError,KeyError):raise Problem(409,'Die Festlegung des Ausrüstungssystems dieser Welt ist beschädigt. Die Welt startet nicht, bis die Datei '+MODE_FILE+' wiederhergestellt ist.')
def start_problem(root,world):
 """None if the world may start."""
 state=Change(root,None).state()
 if state:return 'Eine Wartung dieser Welt ist nicht abgeschlossen ('+state['kind']+', '+state['state']+'). Unter „Backups und Migrationen“ zu Ende führen oder zurücksetzen.'
 try:mode=read_mode(root,world)
 except Problem as e:return e.message
 if mode not in MODULES:return 'Diese Welt verwendet das klassische Ausrüstungssystem. '+MISSING
 module=pathlib.Path(root)/'runtime/Mods'/MODULE
 if mode=='modern' and module.exists():return 'In dieser modernen Welt liegt das Modul der klassischen Ausrüstung. Sie startet nicht, weil Gegenstände verloren gehen könnten.'
 unreadable=save_problem(root)
 if unreadable or mode=='modern':return unreadable
 return None if MODULES[mode]!=MODULE or sealed(module) else 'Das Modul der klassischen Ausrüstung dieser Welt fehlt oder ist verändert.'
def names(path):
 """Names of blocks or items the game noted for a save. None if the file has another form; then the server itself checks."""
 try:
  data=path.read_bytes();version,count=struct.unpack_from('<ii',data);at=8;found=[]
  if version!=1 or not 0<=count<=1000000:return None
  for _ in range(count):
   at+=4;size=shift=0
   while True:
    byte=data[at];at+=1;size|=(byte&127)<<shift;shift+=7
    if byte<128:break
   if at+size>len(data):return None
   found.append(data[at:at+size].decode());at+=size
  return found if at==len(data) else None
 except (OSError,struct.error,IndexError,UnicodeError):return None
def save_problem(root):
 """Does the installed build of a world have every IWE block, item and kind of data of its save? Protects also builds that do not check this themselves."""
 root=pathlib.Path(root);mods=root/'runtime/Mods'
 if not mods.is_dir():return None
 text='\n'.join(p.read_text(errors='replace') for n in ('blocks.xml','items.xml') for p in sorted(mods.glob('*/Config/'+n)));have=set(re.findall(r'<(?:block|item)\s[^>]*?name="(IWE_[^"]+)"',text))
 for file,kind in (('blockmappings.nim','Blöcke'),('itemmappings.nim','Gegenstände')):
  for path in sorted((root/'userdata/Saves').glob('*/*/'+file)):
   gone=sorted({n for n in names(path) or [] if n.startswith('IWE_')}-have)
   if gone:return f'Der Spielstand enthält IWE-{kind}, die der installierte IWE-Stand dieser Welt nicht kennt: '+', '.join(gone[:8])+(' …' if len(gone)>8 else '')+'. Die Welt startet nicht, damit nichts verloren geht. Mit dem IWE-Stand starten, der sie enthält, oder einem neueren. Es wurde nichts verändert.'
 lists=sorted((root/'userdata/IWE').glob('*/features.txt'))
 if not lists:return None
 try:library=(mods/'InfiniteWorldEngine/InfiniteWorld.Core.dll').read_bytes()
 except OSError:return None
 found=re.search(rb'(?:[\x20-\x7e]\x00)+',library[library.find('IWE-DATA;'.encode('utf-16-le')):]) if 'IWE-DATA;'.encode('utf-16-le') in library else None
 known=dict((k,int(v)) for k,v in re.findall(r'(\w+)=(\d+);',found[0].decode('utf-16-le'))) if found else {}
 for path in lists:
  newer=[f'{k} {v}' for k,v in re.findall(r'^(\w+)=(\d+)$',path.read_text(errors='replace'),re.M) if int(v)>known.get(k,0)]
  if newer:return 'Die Welt wurde schon mit einem neueren IWE-Stand gespielt und enthält Daten, die der installierte Stand nicht lesen kann: '+', '.join(newer)+'. Mit dem neueren Stand starten. Es wurde nichts verändert.'
 return None
def sealed(module):
 """The same check as in the server mod."""
 try:
  names=sorted(p.relative_to(module).as_posix() for p in module.rglob('*') if p.is_file() and p.relative_to(module).as_posix()!=SEAL)
  return (module/SEAL).read_text()=='IWE-CLASSIC-MODULE-1\ncontract='+CONTRACT+'\n'+''.join(hashlib.sha256((module/n).read_bytes()).hexdigest()+'  '+n+'\n' for n in names)
 except (OSError,ValueError):return False
def install_module(tool,root):
 """Writes the module for the game this server runtime was made from. Nothing remains if that fails."""
 root=pathlib.Path(root);target=root/'runtime/Mods'/MODULE;run=subprocess.run(['mono',str(tool),str(root/'runtime'),str(target)],capture_output=True,text=True,timeout=120)
 if run.returncode or not sealed(target):shutil.rmtree(target,ignore_errors=True);raise RuntimeError('Klassische Ausrüstung nicht eingerichtet: '+(run.stderr.strip() or 'unvollständig')[:300])

# ---- What happens to items. Independent of the file format.
def flat(item):
 yield item
 for part in item.get('mods',[]):yield from flat(part)
def key(item):return json.dumps(item,sort_keys=True,separators=(',',':'))
def classify(item,catalogue,source):
 """kept: belongs to both systems. armor / part: piece or modification of the system that is left. unknown: the catalogue does not know it, or a part of it."""
 row=catalogue.get(item.get('name'))
 if type(row) is not dict or type(item.get('count',1)) is not int or item.get('count',1)<1:return 'unknown'
 if row['system'] not in ('common',source):return 'foreign'
 if row['system']==source:return row.get('kind','armor')
 inner=[classify(p,catalogue,source) for p in item.get('mods',[])];return 'unknown' if any(c!='kept' for c in inner) else 'kept'
def plan(containers,catalogue,source,target):
 """Counts from the actual data. Nothing is changed."""
 count=collections.Counter();problems=[];owners=set();affected=set()
 for box in containers:
  if box.get('player'):owners.add(box['owner'])
  for slot,item in enumerate(box['items']):
   if item is None:continue
   kind=classify(item,catalogue,source);count[kind]+=1
   if kind in ('armor','part'):
    if box.get('player'):affected.add(box['owner'])
    count['modifications']+=sum(1 for _ in flat(item))-1;count['dyes']+=1 if item.get('dye') else 0
    # The archive keeps every piece. A part nobody knows is still a loss of knowledge, so it is named.
    problems+=['Unbekannte Modifikation in '+box['id']+' Platz '+str(slot)+': '+str(p.get('name')) for p in flat(item) if p.get('name') not in catalogue]
   elif kind!='kept':problems.append(('Unbekannter oder beschädigter Gegenstand' if kind=='unknown' else 'Gegenstand des Zielsystems in einer Welt des alten Systems')+' in '+box['id']+' Platz '+str(slot)+': '+str(item.get('name')))
 return {'source':source,'target':target,'players':len(owners),'playersAffected':len(affected),'containers':len(containers),'kept':count['kept'],'armor':count['armor'],'parts':count['part'],'modifications':count['modifications'],'dyes':count['dyes'],'unknown':count['unknown']+count['foreign'],'problems':problems[:200],'blocked':bool(problems)}
def convert(containers,catalogue,source):
 """New containers and the archive. Items that are kept stay in their slot, unchanged. Pieces of the old system leave their slot for the archive; nothing is translated."""
 result=copies.deepcopy(containers);archive=[]
 for box in result:
  for slot,item in enumerate(box['items']):
   if item is not None and classify(item,catalogue,source) in ('armor','part'):archive.append({'container':box['id'],'slot':slot,'item':item});box['items'][slot]=None
 return result,archive
def conserved(before,after,archive):
 """Every item exists exactly once afterwards: in its old place or in the archive."""
 where=lambda boxes:{(b['id'],s):key(i) for b in boxes for s,i in enumerate(b['items']) if i is not None}
 old=where(before);new=where(after);kept={(a['container'],a['slot']):key(a['item']) for a in archive}
 return len(kept)==len(archive) and not set(new)&set(kept) and {**new,**kept}==old and [{k:v for k,v in b.items() if k!='items'} for b in before]==[{k:v for k,v in b.items() if k!='items'} for b in after]

class Equipment:
 """Snapshots, migrations and restores for the dashboard. One job at a time, never while a server uses the world."""
 def __init__(self,worlds):
  self.worlds=worlds;self.snapshots=Snapshots(worlds.root/'snapshots');self.guard=threading.Lock();self.job=None;self.thread=None;self.acks=worlds.root/'equipment-acknowledged.json';self.fail=lambda step:None;self.tool=pathlib.Path(__file__).resolve().parent.parent/'artifacts/IWE.ClassicEquipment.exe'
 # -- State
 def world(self,ident):
  world=next((w for w in self.worlds.list()['worlds'] if w['id']==ident),None)
  if world is None:raise Problem(404,'Unbekannte Welt.')
  return world
 def direction(self,source,target,version):
  if source==target:return 'Die Welt verwendet dieses System bereits.'
  if target not in MODULES:return MISSING
  # A migration does not exchange the settings module of the runtime. That has to be added together with the first real reader.
  return None if version in READERS and MODULES['classic']!=MODULE else NO_READER
 def overview(self):
  rows=[];known=commands()
  for w in self.worlds.list()['worlds']:
   root=pathlib.Path(w['root'])
   try:mode,problem=read_mode(root,w['worldId']),None
   except Problem as e:mode,problem=None,e.message
   state=Change(root,self.snapshots).state();target='classic' if mode=='modern' else 'modern'
   rows.append({'id':w['id'],'name':w['name'],'mode':mode,'problem':problem,'fixed':(root/MODE_FILE).exists(),'target':target,'migrationBlocked':problem or self.direction(mode,target,w.get('gameVersion')),'gameVersion':w.get('gameVersion'),'serverBuild':w.get('serverBuild'),'running':bool(processes(root,known)),
    'maintenance':None if state is None else {k:state.get(k) for k in ('id','kind','state','startedUtc','updatedUtc','snapshot','source','target','error','failedAt')},'snapshots':self.snapshots.list(w['id'])})
  return {'modes':{m:{'available':m in MODULES,'reason':None if m in MODULES else MISSING} for m in MODES},'acknowledged':self.acknowledged(),'worlds':rows,'job':self.job}
 def acknowledged(self):
  try:value=json.loads(self.acks.read_text());return value if type(value) is dict else {}
  except (OSError,ValueError):return {}
 def acknowledge(self,name):
  """The hint about the classic system belongs to one planned world and appears once for it. Migrations ask on their own every time."""
  from worlds import NAME
  if not isinstance(name,str) or not NAME.fullmatch(name):raise Problem(400,'Ungültiger Weltname.')
  value=self.acknowledged();value.setdefault(name,utc());value=dict(list(value.items())[-256:]);atomic_write(self.acks,json.dumps(value).encode());return {'acknowledged':value[name]}
 def validate_choice(self,mode,name):
  if mode not in MODES:raise Problem(400,'Unbekanntes Ausrüstungssystem.')
  if mode not in MODULES:raise Problem(409,MISSING)
  if mode=='classic' and name not in self.acknowledged():raise Problem(409,'Der Hinweis zum klassischen Ausrüstungssystem wurde für diese Welt noch nicht bestätigt.')
 def fix(self,roots,world,mode,name):
  """roots: server first. Only the server needs the module; the game sends its settings to the players."""
  if mode=='classic':install_module(self.tool,roots[0])
  text=mode_text(world,mode,self.acknowledged().get(name) if mode=='classic' else None)
  for root in roots:atomic_write(pathlib.Path(root)/MODE_FILE,text.encode())
 # -- Jobs
 def start(self,kind,ident,work):
  world=self.world(ident)
  if not self.guard.acquire(False):raise Problem(409,'Es läuft bereits eine Sicherung, Migration oder Wiederherstellung.')
  if not self.worlds.lifecycle.lock.acquire(False):self.guard.release();raise Problem(409,'Ein Server startet oder stoppt gerade.')
  try:
   root=pathlib.Path(world['root'])
   if processes(root) or self.worlds.process is not None and self.worlds.process.poll() is None or self.worlds.bridge.online() and self.worlds.bridge.root and self.worlds.bridge.root.resolve().parents[2]==root.resolve():raise Problem(409,'Der Server läuft. Erst alle Spieler trennen und regulär stoppen; dann speichert das Spiel alle Spielerstände.')
   self.job={'id':uuid.uuid4().hex,'kind':kind,'world':ident,'name':world['name'],'state':'Running','phase':'Vorbereitung','progress':0,'error':None,'startedUtc':utc()}
   self.thread=threading.Thread(target=self.run,args=(work,world,root),name='iwe-maintenance',daemon=True);self.thread.start();return dict(self.job)
  except BaseException:self.worlds.lifecycle.lock.release();self.guard.release();raise
 def run(self,work,world,root):
  job=self.job
  def phase(text,share=None):job.update(phase=text,**({} if share is None else {'progress':share}))
  try:result=work(world,root,phase);job.update(phase='Abgeschlossen und geprüft',progress=100,result=result,finishedUtc=utc(),state='Done')
  except Exception as e:job.update(error=e.message if isinstance(e,Problem) else type(e).__name__+': '+str(e)[:300],finishedUtc=utc(),state='Failed')
  finally:self.worlds.list_at=0;self.worlds.lifecycle.lock.release();self.guard.release()
  # The result above stands, even if the disk has no room for one more line in the audit.
  try:self.worlds.audit.add(job['kind'],job['state'].lower())
  except OSError:pass
 def facts(self,world,root):
  return {'worldId':world['worldId'],'worldName':world['name'],'mode':read_mode(root,world['worldId']),'gameVersion':world.get('gameVersion'),'modBuild':world.get('serverBuild'),'profile':world.get('profile'),'players':sum(1 for n,_ in files(root) if '/Player/' in n and n.endswith('.ttp'))}
 def copy(self,world,root,phase,reason):
  bar=lambda done,total:phase('Sicherung wird geschrieben und zurückgelesen',round(done*60/max(1,total)));return self.snapshots.create(world['id'],root,self.facts(world,root),reason,bar)
 def snapshot(self,ident):
  def work(world,root,phase):
   change=Change(root,self.snapshots);self.stale(change);change.begin('snapshot')
   # Nothing in the world is changed, so the lock can always go again.
   try:value=self.copy(world,root,phase,'manual')
   finally:change.end()
   return {'snapshot':value['id']}
  return self.start('snapshot',ident,work)
 @staticmethod
 def stale(change):
  """A lock of a copy that was interrupted. The world was only read; no other job can be running, because this one holds the guard."""
  state=change.state()
  if state and state['kind']=='snapshot':change.end()
 def verify(self,ident,snapshot):
  self.snapshots.manifest(ident,snapshot);return self.start('verify',ident,lambda world,root,phase:{'snapshot':self.snapshots.verify(ident,snapshot,lambda d,t:phase('Prüfsummen werden verglichen',round(d*100/max(1,t))))['id']})
 def restore(self,ident,snapshot,name):
  """Puts an old state over a world that may have been played since. The present state is copied first."""
  if name!=self.world(ident)['name']:raise Problem(400,'Zur Bestätigung den genauen Weltnamen eingeben.')
  manifest=self.snapshots.manifest(ident,snapshot)
  def work(world,root,phase):
   change=Change(root,self.snapshots);self.stale(change)
   if manifest['worldId']!=world['worldId']:raise Problem(409,'Die Sicherung gehört zu einer anderen Welt.')
   if manifest['modBuild']!=world.get('serverBuild'):raise Problem(409,'Die Sicherung stammt von einem anderen IWE-Build ('+str(manifest['modBuild'])+').')
   self.snapshots.verify(ident,snapshot);change.begin('restore',snapshot=snapshot)
   try:safety=self.copy(world,root,phase,'before-restore')
   except BaseException:change.end();raise
   change.write(snapshot=safety['id'],requested=snapshot)
   try:
    phase('Welt wird zurückgesetzt',65);change.restore(ident,snapshot,lambda d,t:phase('Welt wird zurückgesetzt',65+round(d*30/max(1,t))));self.mirror(world,root);change.end()
   except Exception as e:
    # The world stays locked. The way back leads to the state before the restore.
    change.write(state='Failed',snapshot=safety['id'],failedAt='restore',error=e.message if isinstance(e,Problem) else type(e).__name__);raise
   return {'snapshot':snapshot,'safety':safety['id']}
  return self.start('restore',ident,work)
 def reader(self,world,source,target):
  why=self.direction(source,target,world.get('gameVersion'))
  if why:raise Problem(409,why)
  return READERS[world['gameVersion']]
 def plan(self,ident,target):
  world=self.world(ident);root=pathlib.Path(world['root']);source=read_mode(root,world['worldId'])
  if target not in MODES:raise Problem(400,'Unbekanntes Ausrüstungssystem.')
  reader=self.reader(world,source,target)
  if processes(root):raise Problem(409,'Der Server läuft. Die Prüfung braucht einen gestoppten Server.')
  return plan(reader.read(root),reader.catalogue,source,target)|{'token':self.token(root)}
 @staticmethod
 def token(root):return hashlib.sha256(json.dumps([(n,i.st_size,i.st_mtime_ns) for n,i in files(root)]).encode()).hexdigest()
 def migrate(self,ident,target,token,name):
  if name!=self.world(ident)['name']:raise Problem(400,'Zur Bestätigung den genauen Weltnamen eingeben.')
  if target not in MODES:raise Problem(400,'Unbekanntes Ausrüstungssystem.')
  def work(world,root,phase):
   source=read_mode(root,world['worldId']);reader=self.reader(world,source,target);change=Change(root,self.snapshots);self.stale(change);change.begin('migration',source=source,target=target)
   step='Preparing'
   try:
    if self.token(root)!=token:raise Problem(409,'Die Welt hat sich seit der Prüfung geändert. Prüfung wiederholen.')
    step='Snapshot';snapshot=self.copy(world,root,phase,'before-migration');change.write(state='Snapshot',snapshot=snapshot['id']);self.fail(step)
    step='Planned';phase('Bestand wird geprüft',62);before=reader.read(root);summary=plan(before,reader.catalogue,source,target)
    if summary['blocked']:raise Problem(409,'Migration nicht möglich: '+'; '.join(summary['problems'][:5]))
    change.write(state='Planned',plan={k:v for k,v in summary.items() if k!='problems'});self.fail(step)
    step='Staged';stage,_=change.stage(world['id'],snapshot['id'],lambda d,t:phase('Zielzustand wird vorbereitet',62+round(d*20/max(1,t))));after,archive=convert(before,reader.catalogue,source);reader.write(stage,after)
    atomic_write(stage/MODE_FILE,mode_text(world['worldId'],target,utc()).encode());folder=stage/'userdata/IWE/EquipmentArchive';folder.mkdir(parents=True,exist_ok=True)
    atomic_write(folder/(snapshot['id']+'.json'),json.dumps({'format':1,'snapshot':snapshot['id'],'source':source,'target':target,'items':archive},sort_keys=True,indent=1).encode());change.write(state='Staged');self.fail(step)
    step='Validated';phase('Zielzustand wird geprüft',85)
    def check(folder):
     if not conserved(before,reader.read(folder),archive):raise Problem(500,'Zielzustand ist nicht vollständig: Gegenstände fehlen oder sind doppelt.')
     if read_mode(folder,world['worldId'])!=target:raise Problem(500,'Zielzustand nennt das falsche Ausrüstungssystem.')
    check(stage);change.write(state='Validated');self.fail(step)
    step='Swapping';change.write(state='Swapping');phase('Zielzustand wird übernommen',90);change.clear('old');self.fail('BeforeSwap');change.swap();self.fail(step)
    step='Swapped';change.write(state='Swapped');phase('Welt wird erneut geprüft',95);check(root);self.fail(step)
    self.mirror(world,root);change.write(state='Done',finishedUtc=utc());change.clear('new');change.clear('old');change.end();return summary|{'snapshot':snapshot['id'],'archived':len(archive)}
   except Exception as e:
    reason=e.message if isinstance(e,Problem) else type(e).__name__+': '+str(e)[:200];state=change.write(state='Failed',failedAt=step,error=reason)
    if not state.get('snapshot'):change.end();raise
    # Back to the state before. If that fails too, the world stays locked and the dashboard offers the way back again.
    phase('Fehler, ursprünglicher Zustand wird wiederhergestellt',96)
    try:self.back(world,root,change)
    except Exception as second:change.write(state='Failed',error=reason+' · Wiederherstellung fehlgeschlagen: '+(second.message if isinstance(second,Problem) else type(second).__name__));raise Problem(500,change.state()['error'])
    raise Problem(409,reason+' · Der ursprüngliche Zustand wurde wiederhergestellt und geprüft (Sicherung '+state['snapshot']+').')
  return self.start('migration',ident,work)
 @staticmethod
 def mirror(world,root):
  """The prepared client carries the same choice as the server."""
  client=pathlib.Path(world['clientRoot'])
  if not client.is_dir():return
  if (root/MODE_FILE).exists():atomic_write(client/MODE_FILE,(root/MODE_FILE).read_bytes())
  else:(client/MODE_FILE).unlink(missing_ok=True)
 def back(self,world,root,change,progress=lambda d,t:None):
  state=change.state();manifest=change.restore(world['id'],state['snapshot'],progress);self.mirror(world,root)
  if read_mode(root,world['worldId'])!=manifest['mode']:raise Problem(500,'Ausrüstungssystem nach dem Zurücksetzen falsch.')
  change.end()
 def rollback(self,ident,name):
  """Ends a change that did not finish. Possible only while the world is still locked, so nobody has played since."""
  if name!=self.world(ident)['name']:raise Problem(400,'Zur Bestätigung den genauen Weltnamen eingeben.')
  def work(world,root,phase):
   change=Change(root,self.snapshots);state=change.state()
   if state is None:raise Problem(409,'Keine unvollständige Wartung. Für eine ältere Sicherung gibt es die Wiederherstellung.')
   if state['kind']=='snapshot':change.end();return {'snapshot':None}
   if state.get('state') in FINAL:self.mirror(world,root);change.clear('new');change.clear('old');change.end();return {'snapshot':state.get('snapshot')}
   # A restore that broke off before the present state had been copied has changed nothing either.
   if state['state']=='Preparing' and state['kind'] in ('migration','restore'):change.end();return {'snapshot':None}
   if state['state']=='Unreadable':raise Problem(409,'Das Wartungsprotokoll ist nicht lesbar. Bitte die Sicherungen prüfen und das Protokoll '+LOCK+' von Hand klären; es wird nichts geraten.')
   phase('Ursprünglicher Zustand wird wiederhergestellt',5);self.back(world,root,change,lambda d,t:phase('Ursprünglicher Zustand wird wiederhergestellt',5+round(d*90/max(1,t))));return {'snapshot':state['snapshot']}
  return self.start('rollback',ident,work)
