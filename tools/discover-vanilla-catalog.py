#!/usr/bin/env python3
"""Inventory every installed prefab XML; explicit conservative placement classes."""
import argparse,pathlib,xml.etree.ElementTree as E,json,hashlib,collections
p=argparse.ArgumentParser();p.add_argument('game',type=pathlib.Path);p.add_argument('output',type=pathlib.Path);a=p.parse_args();root=a.game/'Data/Prefabs';rows=[]
for f in sorted(root.rglob('*.xml'),key=lambda f:f.relative_to(root).as_posix()):
 rel=f.relative_to(root).as_posix();props={};reason='';status='NotYetValidated';category='Wilderness'
 try:
  props={e.get('name'):e.get('value','') for e in E.parse(f).getroot().findall('property')};dims=[int(v.strip()) for v in props.get('PrefabSize','0,0,0').split(',')];offset=int(props.get('YOffset','0'));tier=int(props.get('DifficultyTier','0'))
 except (E.ParseError,ValueError):dims=[0,0,0];offset=0;tier=0;reason='Invalid/missing metadata'
 tags=props.get('Tags','');zone=props.get('Zoning','').lower();name=f.stem;words=(name+' '+tags+' '+zone+' '+props.get('EditorGroups','')).lower()
 if name.startswith(('farm','barn')) or 'farmhouse' in name:category='Farm'
 elif name.startswith('cabin'):category='Cabin'
 elif 'industrial' in words or any(v in words for v in ('warehouse','factory','workshop','utility')):category='Industrial'
 elif any(v in words for v in ('farm','barn','rural')):category='Farm'
 elif any(v in words for v in ('police','fire_station','school','hospital','library','courthouse','church','public')):category='Civic'
 elif 'downtown' in words:category='Downtown'
 elif any(v in words for v in ('commercial','store','bar_','restaurant','diner','gas_station','business','office','motel')):category='Commercial'
 elif any(v in words for v in ('residential','house','apartment')):category='Residential'
 elif 'cabin' in words:category='Cabin'
 if not rel.startswith('POIs/'):status='Excluded';reason='Non-standalone '+rel.split('/')[0]
 elif not f.with_suffix('.tts').is_file():status='Excluded';reason='No native block blueprint'
 elif name.startswith(('part_','test_','aaa_','deco_','rwgtile_','rubble_','cornfield','potatofield')) or 'filler' in name or min(dims[0],dims[2])<8:status='Excluded';reason='Part, test, decoration or sub-POI footprint'
 elif props.get('TraderArea','false').lower()=='true' or name.startswith('trader'):status='RequiresSpecialPlacement';reason='Trader lifecycle/quests not validated'
 elif any(v in zone for v in ('navonly','devonly')):status='Excluded';reason='Original navigation/development-only zoning'
 elif len(dims)!=3 or min(dims)<1:status='Excluded';reason='No valid bounding box'
 elif max(dims[0],dims[2])>160 or dims[1]>110:status='RequiresSpecialPlacement';reason='Oversize/landmark/tall or underground structure'
 elif offset < -16 or offset>0:status='RequiresSpecialPlacement';reason='Deep basement or elevated placement'
 elif not tags and not props.get('AllowedTownships') and zone in ('','none','nozone'):status='Excluded';reason='No standalone POI/zoning metadata'
 else:status='NotYetValidated';reason='Native mapped block/terrain audit required'
 rows.append(dict(name=name,path=rel,size=dims,yOffset=offset,tier=tier,tags=tags,questTags=props.get('QuestTags',''),zone=props.get('Zoning',''),category=category,north=int(props.get('RotationToFaceNorth','2')),biomes=props.get('AllowedBiomes',''),townships=props.get('AllowedTownships',''),properties=props,status=status,reason=reason,sha256=hashlib.sha256(f.read_bytes()+ (f.with_suffix('.tts').read_bytes() if f.with_suffix('.tts').is_file() else b'')).hexdigest()))
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(dict(schema=1,counts=dict(collections.Counter(r['status'] for r in rows)),prefabs=rows),indent=2)+'\n');a.output.with_suffix('.names').write_text('\n'.join(r['name'] for r in rows if r['status']=='NotYetValidated')+'\n');print(len(rows),'prefabs',collections.Counter(r['status'] for r in rows))
