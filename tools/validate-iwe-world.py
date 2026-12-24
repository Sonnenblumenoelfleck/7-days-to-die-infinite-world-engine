#!/usr/bin/env python3
"""Validate self-authored immutable inputs. Native derived caches remain engine-owned."""
import os,tempfile
import hashlib,json,pathlib,re,sqlite3,struct,subprocess,sys,xml.etree.ElementTree as ET,zlib

def fields(text,header):
 lines=text.splitlines()
 if not lines or lines[0]!=header:raise ValueError('Wrong world/profile header')
 out={}
 for line in lines[1:]:
  key,value=line.split('=',1)
  if key in out:raise ValueError('Duplicate field')
  out[key]=value
 return out

def png_rows(path):
 raw=path.read_bytes()
 if raw[:8]!=b'\x89PNG\r\n\x1a\n':raise ValueError('Invalid PNG signature')
 at=8;parts=[];size=None
 while at<len(raw):
  n=struct.unpack_from('>I',raw,at)[0];kind=raw[at+4:at+8];data=raw[at+8:at+8+n];crc=struct.unpack_from('>I',raw,at+8+n)[0]
  if zlib.crc32(kind+data)!=crc:raise ValueError('PNG CRC mismatch')
  if kind==b'IHDR':
   w,h,depth,color,*rest=struct.unpack('>IIBBBBB',data)
   if depth!=8 or color!=6 or rest!=[0,0,0]:raise ValueError('Unsupported bootstrap PNG')
   size=(w,h)
  if kind==b'IDAT':parts.append(data)
  at+=12+n
  if kind==b'IEND':break
 if not size or max(size)>4096:raise ValueError('Invalid PNG dimensions')
 pixels=zlib.decompress(b''.join(parts),wbits=15)
 if len(pixels)!=(size[0]*4+1)*size[1]:raise ValueError('Invalid PNG scanline length')
 if any(pixels[y*(size[0]*4+1)] for y in range(size[1])):raise ValueError('Unsupported filter')
 return size,pixels

def validate(root,pre_native=False):
 root=pathlib.Path(root).resolve()
 if not (root/'.iwe-test-environment').is_file():raise ValueError('Marked test root required')
 meta=fields((root/'.iwe-world').read_text(),'IWE-WORLD-1');name=meta['name']
 if not re.fullmatch(r'IWE_[A-Za-z0-9_]{1,48}',name):raise ValueError('Invalid world name')
 if meta.get('implementation')!=re.search(r'TerrainAlgorithmId="([a-f0-9]{64})"',(pathlib.Path(__file__).resolve().parents[1]/'InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text())[1]:raise ValueError('Terrain implementation changed; new world required')
 w=root/'runtime/Data/Worlds'/name;profile=(root/'.iwe-coherent-profile').read_text();p=fields(profile,'IWE-COHERENT-2');size=int(meta['size'])
 if (w/'.iwe-world').read_text()!=(root/'.iwe-world').read_text() or (w/'.iwe-coherent-profile').read_text()!=profile:raise ValueError('Root/world identity differs')
 if int(p['seed'])!=int(meta['seed']) or hashlib.sha256(profile.encode()).hexdigest()!=meta['profile']:raise ValueError('Profile fingerprint or seed mismatch')
 if [int(p[k]) for k in ['minX','minZ','maxX','maxZ']]!=[-size//2,-size//2,size//2,size//2]:raise ValueError('Profile/world bounds differ')
 if size not in (1024,2048,4096):raise ValueError('Unsupported finite bootstrap size')
 if set(x.name for x in (root/'runtime/Data/Worlds').iterdir())!={name}:raise ValueError('Standalone runtime contains other world assets')
 for row in (w/'IWE-SOURCE-SHA256').read_text().splitlines():
  digest,file=row.split('  ',1)
  if pathlib.Path(file).name!=file or (w/file).is_symlink():raise ValueError('Unsafe source manifest path')
  if hashlib.sha256((w/file).read_bytes()).hexdigest()!=digest:raise ValueError('Immutable bootstrap input changed: '+file)
 for path in w.iterdir():
  if 'navezgane' in path.name.lower():raise ValueError('Forbidden copied world name')
  if path.suffix in ('.xml','.txt') or path.name in ('.iwe-world','.iwe-coherent-profile'):
   text=path.read_text()
   if re.search(r'navezgane|/home/|[A-Za-z]:\\',text,re.I):raise ValueError('Foreign world marker/absolute path in '+path.name)
 if (w/'dtm.raw').stat().st_size!=size*size*2:raise ValueError('DTM is not square uint16 data')
 for name in ('biomes.png','splat1.png','splat2.png','splat3.png','splat4.png'):
  dims,pixels=png_rows(w/name)
  if name=='biomes.png':biome_pixels=pixels
  if dims!=(size,size):raise ValueError('PNG/DTM extent differs')
 oracle=pathlib.Path(__file__).resolve().parents[1]/'artifacts/VerifyBootstrapSource.exe'
 # Cache only a successful exact oracle result, bound to all immutable inputs
 # (which were hashed above), the oracle and the actual compiled generator.
 identity={name:hashlib.sha256(path.read_bytes()).hexdigest() for name,path in {
  'manifest':w/'IWE-SOURCE-SHA256','oracle':oracle,
  'generation':oracle.parent/'InfiniteWorld.Generation.dll','core':oracle.parent/'InfiniteWorld.Core.dll',
  'validator':pathlib.Path(__file__)}.items()}
 key=hashlib.sha256(json.dumps(identity,sort_keys=True).encode()).hexdigest()
 certificate=w/'IWE-Planning'/('oracle-'+key+'.json');output=None
 if os.environ.get('IWE_FORCE_SOURCE_VERIFICATION')!='1' and certificate.is_file() and certificate.stat().st_size<1024*1024:
  try:
   cached=json.loads(certificate.read_text())
   if cached.get('identity')==identity and hashlib.sha256(cached['output'].encode()).hexdigest()==cached['checksum'] and re.fullmatch(r'(?:[0-9]+,[0-9]+,[0-4]\n)+',cached['output']):output=cached['output']
  except (OSError,ValueError,KeyError,TypeError):pass
 if output is None:
  result=subprocess.run(['mono',str(oracle),str(w)],capture_output=True,text=True,timeout=900)
  if result.returncode:raise ValueError('Authoritative terrain oracle failed: '+result.stderr.strip())
  output=result.stdout
  try:
   certificate.parent.mkdir(exist_ok=True);fd,tmp=tempfile.mkstemp(prefix='oracle-',suffix='.tmp',dir=certificate.parent)
   try:
    with os.fdopen(fd,'w') as stream:json.dump({'identity':identity,'output':output,'checksum':hashlib.sha256(output.encode()).hexdigest()},stream)
    os.replace(tmp,certificate)
   finally:
    if os.path.exists(tmp):os.unlink(tmp)
  except OSError:pass
 palette=[bytes([0,64,0,255]),bytes([255,228,119,255]),bytes([255,255,255,255]),bytes([186,0,255,255])]
 if (w/'.iwe-advanced-profile').exists():
  if not (root/'.iwe-advanced-profile').is_file() or (w/'.iwe-advanced-profile').read_bytes()!=(root/'.iwe-advanced-profile').read_bytes():raise ValueError('M8 root/world profile differs')
  palette[3]=bytes([255,168,0,255]);palette.append(bytes([186,0,255,255]))
 for row in output.splitlines():
  x,z,biome=map(int,row.split(','));offset=(size-1-z)*(size*4+1)+1+x*4
  if not 0<=biome<len(palette):raise ValueError("Unsupported authoritative biome index")
  if biome_pixels[offset:offset+4]!=palette[biome]:raise ValueError('Biome PNG/coordinate orientation differs from authoritative sampler')
 info=ET.parse(w/'map_info.xml');props={n.get('name'):n.get('value') for n in info.getroot()}
 if props.get('HeightMapSize')!=f'{size},{size}':raise ValueError('World metadata size differs')
 if len(ET.parse(w/'prefabs.xml').getroot()) or len(ET.parse(w/'water_info.xml').getroot()):raise ValueError('Minimal prototype requires empty POI/water catalogs')
 lock=root/'userdata/IWE/coherent-profile.lock'
 if lock.exists() and lock.read_text()!=profile:raise ValueError('Saved generator profile differs; new world required')
 for db in (root/'userdata/IWE').glob('*/world.sqlite'):
  with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True) as connection:
   if connection.execute("SELECT count(*) FROM sqlite_master WHERE name='iwe_bootstrap'").fetchone()[0]:
    row=connection.execute('SELECT definition FROM iwe_bootstrap WHERE id=1').fetchone()
    if row and row[0]!=(root/'.iwe-world').read_text():raise ValueError('SQLite world identity differs')
 if not pre_native and (w/'main.ttw').read_bytes()[:4]!=b'ttw\0':raise ValueError('Native genesis is absent/invalid')
 return {'worldType':'IWE standalone finite','name':meta['name'],'id':meta['id'],'size':size,'terrainSeed':meta['seed'],'profile':meta['profile'],'sourceManifestVerified':True,'onlyOwnWorldDirectory':True,'authoritativeDtmBiomeSamples':len(output.splitlines()),'nativeLoadTested':False}
if __name__=='__main__':
 try:print(json.dumps(validate(sys.argv[1],'--pre-native' in sys.argv),indent=2))
 except (OSError,ValueError,KeyError,ET.ParseError,subprocess.TimeoutExpired) as e:sys.exit('Standalone world validation failed: '+str(e))
