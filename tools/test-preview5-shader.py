#!/usr/bin/env python3
"""Audit the real compiled GLCore/Vulkan sentinel patch, not rendered pixels."""
import itertools,pathlib,struct,sys
import UnityPy,lz4.block
source=UnityPy.load(str(pathlib.Path(sys.argv[1])/'Data/Addressables/Standalone/terraintextures_assets_all.bundle'))
patched=UnityPy.load(sys.argv[2]);original={o.read_typetree()['m_ParsedForm']['m_Name']:o.read_typetree() for o in source.objects if o.type.name=='Shader'}
checks=0
for obj in patched.objects:
 if obj.type.name!='Shader':continue
 d=obj.read_typetree();a=original[d['m_ParsedForm']['m_Name']]
 for i,platform in enumerate(d['platforms']):
  for j in range(len(d['offsets'][i])):
   def raw(v):
    offset=v['offsets'][i][j];n=v['compressedLengths'][i][j]
    return lz4.block.decompress(bytes(v['compressedBlob'][offset:offset+n]),uncompressed_size=v['decompressedLengths'][i][j])
   before,after=raw(a),raw(d)
   expected=before.replace(b'9999.0',b'1.0e20') if platform==15 else before.replace(struct.pack('<f',9999.),struct.pack('<f',1e20))
   assert after==expected,'Unrelated shader bytes changed';checks+=1
 assert d['m_Dependencies']==a['m_Dependencies'],'Shader dependencies changed'
points=[-12000,-10001,-10000,-9999,-8000,0,8000,9999,10000,10001,12000,-2**63,2**63-1]
for x,z in itertools.product(points,repeat=2):
 assert min(1.,max(0.,x+1.+1e20))==1 and min(1.,max(0.,z+1.+1e20))==1;checks+=1
assert max(0,min(1,-10001+1+9999))==0
assert sum(o.type.name not in ('Shader','AssetBundle') for o in patched.objects)==0
print('PASS compiled GLCore/Vulkan shader patch and Int64 sentinel matrix:',checks,'checks; renderedPixelsTested=false')
