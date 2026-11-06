#!/usr/bin/env python3
"""Patch only b10's coordinate sentinel in a private COPY of its terrain bundle.
Requires UnityPy/lz4 in IWE_ASSET_PYTHON. Never writes to the game installation.
The sentinel is larger than the entire Int64 domain, so its saturated multiplier
is the identity at every supported global coordinate. Texture/lighting unchanged.
"""
import hashlib,json,pathlib,struct,sys
import UnityPy,lz4.block
source=pathlib.Path(sys.argv[1])/'Data/Addressables/Standalone/terraintextures_assets_all.bundle'
out=pathlib.Path(sys.argv[2]);expected='df42899fec3a71ba9720d810a8875b870ad4baa2072bf5153a04e6189701d537'
assert hashlib.sha256(source.read_bytes()).hexdigest()==expected,'Unknown terrain bundle; audit before patching'
e=UnityPy.load(str(source));counts={}
for obj in e.objects:
 if obj.type.name!='Shader':continue
 d=obj.read_typetree();name=d.get('m_ParsedForm',{}).get('m_Name','')
 blob=bytes(d['compressedBlob']);rebuilt=bytearray();total=0
 for i,platform in enumerate(d['platforms']):
  for j,(offset,length,size) in enumerate(zip(list(d['offsets'][i]),list(d['compressedLengths'][i]),list(d['decompressedLengths'][i]))):
   raw=lz4.block.decompress(blob[offset:offset+length],uncompressed_size=size)
   if platform==15: # GLCore source; preserve all program table offsets/lengths.
    n=raw.count(b'9999.0');raw=raw.replace(b'9999.0',b'1.0e20')
   elif platform==18: # Unity's Vulkan SMOL-V stream stores this float verbatim.
    old=struct.pack('<f',9999.0);n=raw.count(old);raw=raw.replace(old,struct.pack('<f',1e20))
   else:raise RuntimeError('Unaudited shader platform '+str(platform))
   total+=n
   packed=lz4.block.compress(raw,store_size=False)
   d['offsets'][i][j]=len(rebuilt);d['compressedLengths'][i][j]=len(packed);rebuilt.extend(packed)
 if total:
  d['compressedBlob']=list(rebuilt);obj.save_typetree(d);counts[name]=total
assert counts.get('MicroSplat/Game',0)>0,counts
# Give the private bundle a distinct identity; loading cannot alias the original.
for obj in e.objects:
 if obj.type.name=='AssetBundle':
  d=obj.read_typetree();d['m_Name']='iwe-preview5-terrain'
  shaders=[{'m_FileID':0,'m_PathID':s.path_id} for s in e.objects if s.type.name=='Shader']
  d['m_PreloadTable']=shaders
  d['m_Container']=[(key,{'preloadIndex':0,'preloadSize':len(shaders),'asset':value['asset']}) for key,value in d['m_Container'] if key.endswith('/MicroSplat.shader')]
  d['m_Dependencies']=[name for name in d['m_Dependencies'] if 'unitybuiltin' in name.lower()]
  obj.save_typetree(d)
# Ship only the three shader objects; no original texture arrays/config assets.
# A distinct serialized-file identity avoids aliasing the loaded original bundle.
bundle=next(iter(e.files.values()))
for key,sf in list(bundle.files.items()):
 if hasattr(sf,'objects'):
  sf.objects={k:o for k,o in sf.objects.items() if o.type.name in ('Shader','AssetBundle')}
  bundle.files.pop(key);bundle.files['CAB-iwe-preview5-terrain']=sf
 else:bundle.files.pop(key)
out.parent.mkdir(parents=True,exist_ok=True)
out.write_bytes(next(iter(e.files.values())).save(packer='lz4'))
out.with_suffix('.json').write_text(json.dumps({'source_sha256':expected,'sentinel':1e20,'patches':counts},indent=2)+'\n')
print('PP5_SHADER_PATCH',counts)
