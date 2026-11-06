#!/usr/bin/env python3
import pathlib,json,base64,gzip,collections,argparse,hashlib
p=argparse.ArgumentParser();p.add_argument('discovery',type=pathlib.Path);p.add_argument('native',type=pathlib.Path);a=p.parse_args();d=json.loads(a.discovery.read_text());meta={v['name']:v for v in d['prefabs'] if v['status']=='NotYetValidated'};audits={};errors={}
for line in a.native.read_text().splitlines():
 v=line.split('\t')
 if v[0]=='ERROR':errors[v[1]]=v[2];continue
 name=v[0];audits.setdefault(name,[]).append(v)
lines=['// Generated from the installed b10 XML and mapped native block audit; metadata only.','using System; namespace InfiniteWorld.Generation { public static partial class VanillaPrefabCatalog { public static readonly VanillaPrefabDescriptor[] Entries=new[]{']
for name in sorted(audits):
 if name not in meta or name in errors or len(audits[name])!=4:continue
 m=meta[name];m['status']='SupportedWithRestrictions' if m['yOffset']!=-1 or m['biomes'] or int(m['size'][1])>40 else 'Supported';m['reason']='Footprint/height/biome/township/ground profile constraints; gameplay validation per asset pending'
 for v in sorted(audits[name],key=lambda v:int(v[1])):
  _,r,w,h,z,y,tier,north,sleepers,raw=v;packed=base64.b64encode(gzip.compress(base64.b64decode(raw),mtime=0)).decode()
  strs=[json.dumps(m[k]) for k in ('name','tags','questTags')]
  lines.append('new VanillaPrefabDescriptor('+','.join(strs)+','+','.join([w,h,z,tier,r,north,'0',sleepers])+','+json.dumps(packed)+','+json.dumps(m['category'])+','+y+','+json.dumps(m['biomes'])+','+json.dumps(m['townships'])+',true),')
for name,m in meta.items():
 if m['status']=='NotYetValidated':m['reason']=errors.get(name,'Incomplete native audit');m['status']='NotYetValidated'
counts=collections.Counter(m['status'] for m in d['prefabs']);fingerprint=hashlib.sha256(a.discovery.read_bytes()+a.native.read_bytes()).hexdigest();lines+=['};public const string CatalogFingerprint="'+fingerprint+'";public const int Discovered='+str(len(d['prefabs']))+';public const int Standalone='+str(sum(m['path'].startswith('POIs/') for m in d['prefabs']))+';public const string Coverage='+json.dumps(json.dumps(dict(counts),sort_keys=True))+';}}'];pathlib.Path('InfiniteWorld.Generation/VanillaPrefabCatalog.Generated.cs').write_text('\n'.join(lines)+'\n');d['counts']=dict(counts);d['fingerprint']=fingerprint;pathlib.Path('artifacts/catalog/pp6-coverage.json').write_text(json.dumps(d,indent=2)+'\n');print(counts,'variants',sum(len(v) for k,v in audits.items() if k not in errors))
