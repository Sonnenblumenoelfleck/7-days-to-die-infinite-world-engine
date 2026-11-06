#!/usr/bin/env python3
"""Independently inspect static snapshots for native PP4/PP6 destruction fixtures."""
import argparse,gzip,json,pathlib,struct
p=argparse.ArgumentParser();p.add_argument('server',type=pathlib.Path);a=p.parse_args()

def snapshot(path):
 data=gzip.decompress(path.read_bytes());at=0
 def string():
  nonlocal at
  n=0;shift=0
  while True:
   b=data[at];at+=1;n|=(b&127)<<shift
   if not b&128:break
   shift+=7
  value=data[at:at+n].decode();at+=n;return value
 assert string()=='IWE-STATIC-BLOCKS-1'
 identity=string();x,z,revision=struct.unpack_from('<qqq',data,at);at+=24;source=string();at+=256
 blocks=[]
 while len(blocks)<65536:
  count,raw,damage,density,textures=struct.unpack_from('<HIibq',data,at);at+=19
  assert 0<count<=65536-len(blocks)
  blocks.extend([(raw,damage,density,textures)]*count)
 assert at==len(data)
 return dict(x=x,z=z,revision=revision,source=source,blocks=blocks)

rows=[]
for fixture in sorted((a.server/'userdata/IWE').glob('pp4-poi-fixture-*')):
 x,y,z=map(int,fixture.read_text().splitlines()[0].split(','));cx,cz=x//16,z//16
 candidates=list((a.server/'userdata/IWE/StaticLod-v1').glob('*/snapshots/%s_%s.blocks1'%(cx,cz)))
 row=dict(fixture=fixture.name,position=[x,y,z],snapshotPresent=len(candidates)==1)
 if len(candidates)==1:
  s=snapshot(candidates[0]);raw=s['blocks'][((z%16)*16+x%16)*256+y][0]
  row.update(revision=s['revision'],source=s['source'],actualRaw=raw,destroyedBlockIsAir=raw==0)
 rows.append(row)
print(json.dumps(dict(fixtures=rows,passed=bool(rows) and all(r.get('destroyedBlockIsAir') and r.get('revision',0)>0 for r in rows)),indent=2))
raise SystemExit(0 if rows and all(r.get('destroyedBlockIsAir') and r.get('revision',0)>0 for r in rows) else 1)
