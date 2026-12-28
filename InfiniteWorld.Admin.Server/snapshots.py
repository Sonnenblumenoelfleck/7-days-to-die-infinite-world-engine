"""Verified copies of a stopped world, and the only code that puts data back into one.

A snapshot holds every file the server owns for its saves: players (also those who are offline), chunks with their containers, vehicles and the IWE
databases. The format of the game's files does not matter here; they are copied byte by byte. Not included: generated rasters, which never change,
the administrator list and the keys of the dashboard bridge, because old rights must not come back with an old world.

Changing a world always follows the same way: complete new content beside the world, check it, swap whole folders by renaming, check again. A journal
beside the world is written before each step, and its presence keeps every launcher from starting the world.
"""
import hashlib,json,os,pathlib,re,shutil,stat,time,uuid
from core import Problem,atomic_write
FORMAT=1;LOCK='.iwe-maintenance';MODE_FILE='.iwe-equipment';CHUNK=1<<20
AREAS=('userdata/Saves','userdata/IWE');EXCLUDED={'userdata/Saves/serveradmin.xml','userdata/IWE/Admin','userdata/IWE/Diagnostics'}
IDENT=re.compile(r'^[0-9]{8}T[0-9]{6}Z-[a-f0-9]{8}$')
FINAL=('Done','RolledBack')

def utc():return time.strftime('%Y-%m-%dT%H:%M:%SZ',time.gmtime())
def sync_folder(path):
 fd=os.open(path,os.O_RDONLY)
 try:os.fsync(fd)
 finally:os.close(fd)
def units(root):
 """Paths that are swapped as a whole, relative to the world."""
 rows=[]
 for area in AREAS:
  base=root/area
  if base.is_symlink():raise Problem(409,'Symbolischer Link statt Datenordner: '+area)
  if base.is_dir():rows+=[area+'/'+p.name for p in base.iterdir() if area+'/'+p.name not in EXCLUDED]
 if (root/MODE_FILE).exists():rows.append(MODE_FILE)
 return sorted(rows)
def files(root):
 for unit in units(root):
  base=root/unit;stack=[base]
  while stack:
   path=stack.pop();info=path.lstat()
   if stat.S_ISDIR(info.st_mode):
    children=sorted(path.iterdir());stack+=children
    # An empty folder can carry meaning for the game, so it is recorded as well.
    if not children:yield path.relative_to(root).as_posix()+'/',info
   elif stat.S_ISREG(info.st_mode):yield path.relative_to(root).as_posix(),info
   else:raise Problem(409,'Keine gewöhnliche Datei, Sicherung abgebrochen: '+path.relative_to(root).as_posix())
def digest(path):
 sha=hashlib.sha256()
 with path.open('rb') as stream:
  while block:=stream.read(CHUNK):sha.update(block)
 return sha.hexdigest()
def copy(source,target):
 """Copies one file, returns the digest of what was read. The data is on the disk when it returns."""
 target.parent.mkdir(parents=True,exist_ok=True);sha=hashlib.sha256()
 with source.open('rb') as a,target.open('xb') as b:
  while block:=a.read(CHUNK):sha.update(block);b.write(block)
  b.flush();os.fsync(b.fileno())
 return sha.hexdigest()
def commands():
 rows=[]
 for entry in pathlib.Path('/proc').iterdir():
  if entry.name.isdigit():
   try:rows.append((int(entry.name),(entry/'cmdline').read_bytes().split(b'\0')))
   except OSError:continue
 return rows
def processes(root,known=None):
 """Processes that have this world open, whoever started them."""
 wanted=os.fsencode('-UserDataFolder='+str((root/'userdata').resolve())).lower();found=[]
 for pid,args in commands() if known is None else known:
  if any(a.lower()==wanted for a in args) or any(a==os.fsencode(str(root)) for a in args[1:]) and any(b'server_supervisor.py' in a for a in args):found.append(pid)
 return found
def needs(root):return sum(info.st_size for _,info in files(root))
def space(folder,size,free=None):
 free=shutil.disk_usage(folder).free if free is None else free;wanted=size+size//20+(64<<20)
 if free<wanted:raise Problem(507,'Zu wenig Speicherplatz: '+str(wanted>>20)+' MiB nötig, '+str(free>>20)+' MiB frei. Es wurde nichts verändert.')

class Snapshots:
 def __init__(self,base):self.base=pathlib.Path(base);self.seen={}
 def folder(self,world,ident):
  if not re.fullmatch(r'[a-f0-9]{32}',world or '') or not IDENT.fullmatch(ident or ''):raise Problem(404,'Unbekannte Sicherung.')
  path=self.base/world/ident
  if not path.is_dir():raise Problem(404,'Unbekannte Sicherung.')
  return path
 def manifest(self,world,ident):
  path=self.folder(world,ident)
  try:
   raw=(path/'manifest.json').read_bytes();value=json.loads(raw)
   if (path/'manifest.sha256').read_text().strip()!=hashlib.sha256(raw).hexdigest() or value['format']!=FORMAT or value['id']!=ident or value['world']!=world:raise ValueError()
   for name in value['files']:
    if name.startswith('/') or '..' in name.split('/'):raise ValueError()
   return value
  except (OSError,ValueError,KeyError,TypeError):raise Problem(409,'Sicherung '+ident+' ist beschädigt: Inhaltsverzeichnis ungültig.')
 def create(self,world,root,facts,reason,progress=lambda done,total:None):
  """Complete or absent: the folder gets its final name only after everything has been written, read back and compared."""
  root=pathlib.Path(root);parent=self.base/world;parent.mkdir(parents=True,exist_ok=True,mode=0o700);listing=list(files(root))
  if not listing:raise Problem(409,'Diese Welt hat noch keine Spielstände.')
  # Left by a copy that was killed. Only one job runs at a time, so nobody is writing there.
  for rest in parent.glob('.partial-*'):shutil.rmtree(rest,ignore_errors=True)
  total=sum(i.st_size for _,i in listing);space(parent,total);ident=time.strftime('%Y%m%dT%H%M%SZ',time.gmtime())+'-'+uuid.uuid4().hex[:8];partial=parent/('.partial-'+ident);partial.mkdir(mode=0o700)
  try:
   rows={};done=0
   for name,info in listing:
    target=partial/'data'/name
    if name.endswith('/'):target.mkdir(parents=True);rows[name]={'size':0,'sha256':None};continue
    sha=copy(root/name,target);now=(root/name).stat()
    if (now.st_size,now.st_mtime_ns)!=(info.st_size,info.st_mtime_ns) or target.stat().st_size!=info.st_size:raise Problem(409,'Datei wurde während der Sicherung verändert: '+name+'. Läuft noch ein Server?')
    rows[name]={'size':info.st_size,'sha256':sha};done+=info.st_size;progress(done,total*2)
   if [n for n,_ in files(root)]!=[n for n,_ in listing]:raise Problem(409,'Dateien der Welt haben sich während der Sicherung geändert.')
   for name,row in rows.items():
    if row['sha256'] is not None:
     if digest(partial/'data'/name)!=row['sha256']:raise Problem(500,'Sicherung ist nicht lesbar wie geschrieben: '+name)
     done+=row['size'];progress(done,total*2)
   value={'format':FORMAT,'id':ident,'world':world,'createdUtc':utc(),'reason':reason,'bytes':total,'units':units(root),'files':rows,**facts};raw=json.dumps(value,sort_keys=True,indent=1).encode()
   atomic_write(partial/'manifest.json',raw);atomic_write(partial/'manifest.sha256',(hashlib.sha256(raw).hexdigest()+'\n').encode())
   for path in partial.rglob('*'):
    if path.is_file():path.chmod(0o400)
   sync_folder(partial);partial.rename(parent/ident);sync_folder(parent)
  except BaseException:
   # Only the unfinished copy made here is removed.
   shutil.rmtree(partial,ignore_errors=True);raise
  return self.manifest(world,ident)
 def verify(self,world,ident,progress=lambda done,total:None):
  value=self.manifest(world,ident);data=self.folder(world,ident)/'data';done=0
  for name,row in value['files'].items():
   path=data/name
   if row['sha256'] is None:
    if not path.is_dir():raise Problem(409,'Sicherung unvollständig: '+name)
    continue
   if path.is_symlink() or not path.is_file() or path.stat().st_size!=row['size'] or digest(path)!=row['sha256']:raise Problem(409,'Sicherung beschädigt oder unvollständig: '+name)
   done+=row['size'];progress(done,value['bytes'])
  return value
 def list(self,world):
  rows=[]
  for path in sorted((self.base/world).glob('*'),reverse=True) if (self.base/world).is_dir() else []:
   if not IDENT.fullmatch(path.name):continue
   # The dashboard asks often. A list of files that has not changed is not read and checked again.
   try:
    info=(path/'manifest.json').stat();mark=(info.st_mtime_ns,info.st_size);old=self.seen.get(path)
    if old and old[0]==mark:rows.append(old[1]);continue
   except OSError:mark=None
   try:value=self.manifest(world,path.name);rows.append({k:value.get(k) for k in ('id','createdUtc','reason','bytes','mode','gameVersion','modBuild','players')}|{'files':len(value['files']),'damaged':False});self.seen[path]=(mark,rows[-1])
   except Problem as e:rows.append({'id':path.name,'damaged':True,'problem':e.message})
  return rows

class Change:
 """One change of a world, from the lock to its end. Every step can be the last one before a power failure."""
 def __init__(self,root,snapshots):self.root=pathlib.Path(root);self.snapshots=snapshots;self.lock=self.root/LOCK
 def state(self):
  if not self.lock.exists() and not self.lock.is_symlink():return None
  try:
   value=json.loads(self.lock.read_text())
   if type(value) is not dict or not isinstance(value.get('state'),str) or not isinstance(value.get('kind'),str):raise ValueError()
   return value
  except (OSError,ValueError):return {'kind':'unknown','state':'Unreadable','error':'Wartungsprotokoll ist nicht lesbar.'}
 def write(self,**fields):
  value=(self.state() or {})|fields|{'updatedUtc':utc()};atomic_write(self.lock,json.dumps(value,sort_keys=True,indent=1).encode());sync_folder(self.root);return value
 def begin(self,kind,**fields):
  if self.state() is not None:raise Problem(409,'Für diese Welt läuft bereits eine Wartung oder eine ist unvollständig.')
  self.write(kind=kind,state='Preparing',id=uuid.uuid4().hex,startedUtc=utc(),error=None,**fields)
  if processes(self.root):self.end();raise Problem(409,'Die Welt ist noch von einem Server geöffnet. Erst regulär stoppen.')
 def end(self):
  """The lock goes last, after its history has been kept."""
  value=self.state()
  if value and value.get('state') in FINAL:
   history=self.root/'logs';history.mkdir(exist_ok=True);atomic_write(history/('maintenance-'+value['id']+'.json'),json.dumps(value,sort_keys=True,indent=1).encode())
  self.lock.unlink(missing_ok=True);sync_folder(self.root)
 def area(self,name):return self.root/('.iwe-change-'+name)
 def clear(self,name):
  # Folders with this prefix are made only by this class.
  path=self.area(name)
  if path.exists():shutil.rmtree(path)
 def stage(self,world,ident,progress=lambda done,total:None):
  """Copy of a snapshot beside the world, to be changed and checked there."""
  value=self.snapshots.manifest(world,ident);self.clear('new');space(self.root,value['bytes']);data=self.snapshots.folder(world,ident)/'data';target=self.area('new');target.mkdir(mode=0o700);done=0
  for name,row in value['files'].items():
   if row['sha256'] is None:(target/name).mkdir(parents=True,exist_ok=True);continue
   if copy(data/name,target/name)!=row['sha256']:raise Problem(409,'Sicherung beschädigt: '+name)
   done+=row['size'];progress(done,value['bytes'])
  return target,value
 def swap(self):
  """Whole folders change place by renaming. What was there before stays in a folder of its own until the result has been checked."""
  new=self.area('new');old=self.area('old');old.mkdir(mode=0o700,exist_ok=True)
  for unit in sorted(set(units(self.root))|set(units(new))):
   live=self.root/unit;kept=old/unit;fresh=new/unit
   if live.exists() and not kept.exists():kept.parent.mkdir(parents=True,exist_ok=True);live.rename(kept)
   if fresh.exists():live.parent.mkdir(parents=True,exist_ok=True);fresh.rename(live)
  for area in AREAS:
   if (self.root/area).is_dir():sync_folder(self.root/area)
  sync_folder(self.root)
 def compare(self,value):
  """The world must be exactly the snapshot."""
  listing={n:i for n,i in files(self.root)}
  if set(listing)!=set(value['files']):raise Problem(500,'Wiederhergestellte Welt hat andere Dateien als die Sicherung.')
  for name,row in value['files'].items():
   if row['sha256'] is not None and (listing[name].st_size!=row['size'] or digest(self.root/name)!=row['sha256']):raise Problem(500,'Wiederhergestellte Datei weicht ab: '+name)
 def restore(self,world,ident,progress=lambda done,total:None):
  """From any state to the snapshot. May be interrupted and repeated any number of times."""
  if processes(self.root):raise Problem(409,'Die Welt ist noch von einem Server geöffnet. Erst regulär stoppen.')
  self.write(state='Restoring',restoring=ident);self.snapshots.verify(world,ident);_,value=self.stage(world,ident,progress);self.clear('old');self.swap();self.compare(value)
  self.write(state='RolledBack',finishedUtc=utc());self.clear('new');self.clear('old');return value
