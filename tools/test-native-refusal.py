#!/usr/bin/env python3
"""Real dedicated server: a save of a newer build must be refused before the game opens it, and nothing in it may change.
Works on a world that tools/test-native-server.sh --keep has made and played. Each changed file is put back at the end, whatever happens."""
import argparse,hashlib,os,pathlib,re,signal,struct,subprocess,sys,time
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from native_server import REPO,Server,Work
sys.path.insert(0,str(REPO/'InfiniteWorld.Admin.Server'))
from equipment import save_problem
def hashes(root):return {str(f.relative_to(root)):hashlib.sha256(f.read_bytes()).hexdigest() for d in ('Saves','IWE') for f in sorted((root/'userdata'/d).rglob('*')) if f.is_file() and 'Admin' not in f.parts and f.suffix not in ('.log',)}
def more(data,name):version,count=struct.unpack_from('<ii',data);return struct.pack('<ii',version,count+1)+data[8:]+struct.pack('<i',32000)+bytes([len(name)])+name.encode()
def features(text):
 body='IWE-FEATURES-1\nplants=99\nseasons=1\n';return (body+'check='+hashlib.sha256(body.encode()).digest()[:16].hex()+'\n').encode()
def main():
 signal.signal(signal.SIGTERM,lambda *_:sys.exit(143))
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('world');a=p.parse_args();work=Work(os.environ.get('IWE_NATIVE_WORK','~/7dtd-development/iwe-native'),os.environ.get('SERVER_DIR','~/7dtd-development/server-b10'));work.build();root=work.worlds/(a.world+'-server');work.update(root)
 save=next((root/'userdata/Saves').glob('*/*/blockmappings.nim')).parent;folder=next((root/'userdata/IWE').glob('*/world.state')).parent;bad=[]
 cases=[('blocks',save/'blockmappings.nim',lambda b:more(b,'IWE_fromTheFuture'),'IWE_fromTheFuture'),('items',save/'itemmappings.nim',lambda b:more(b,'IWE_futureItem'),'IWE_futureItem'),('data',folder/'features.txt',features,'plants')]
 if save_problem(root):bad.append('unchanged world refused by the launcher')
 for name,file,change,word in cases:
  before=file.read_bytes() if file.exists() else None
  try:
   file.write_bytes(change(before));state=hashes(root);told=save_problem(root);label='refusal-%s-%s'%(time.strftime('%Y%m%d-%H%M%S'),name)
   if not told or word not in told:bad.append(name+': launcher says '+str(told))
   with Server(work,root,label) as server:
    try:code=server.process.wait(120)
    except subprocess.TimeoutExpired:code='still running'
    text=server.text();line=next((l for l in text.splitlines() if 'IWE_WORLD_START_REFUSED' in l),'')
   if code!=78 or word not in line:bad.append('%s: exit %s, %s'%(name,code,line))
   if 'WORLD_START name=' in text or 'power.dat' in text:bad.append(name+': the world was opened')
   changed=[k for k,v in hashes(root).items() if state.get(k)!=v]+[k for k in state if not (root/'userdata'/pathlib.Path(k).relative_to('userdata')).exists()]
   if changed:bad.append(name+': changed '+', '.join(changed[:5]))
   print(name,'exit',code,re.sub(r'^.*reason=','',line)[:260],flush=True)
  finally:
   if before is None:file.unlink(missing_ok=True)
   else:file.write_bytes(before)
 for line in bad:print('FAIL',line)
 print('PASS native refusal, 3 cases, save unchanged' if not bad else 'FAIL native refusal');return 1 if bad else 0
if __name__=='__main__':sys.exit(main())
