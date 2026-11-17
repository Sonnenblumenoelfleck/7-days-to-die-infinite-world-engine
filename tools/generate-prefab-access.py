#!/usr/bin/env python3
"""Supplement the existing catalog from verified b10 RoadExit XML markers."""
import argparse,hashlib,json,pathlib,re,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('prefabs',type=pathlib.Path);a=p.parse_args();repo=pathlib.Path(__file__).resolve().parents[1]
names=sorted(set(re.findall(r'new VanillaPrefabDescriptor\("([^"]+)"',(repo/'InfiniteWorld.Generation/VanillaPrefabCatalog.Generated.cs').read_text())))
files={p.stem:p for p in sorted(a.prefabs.rglob('*.xml'))};entries=[];audit=[];hashes=[]
for name in names:
 path=files.get(name)
 if path is None:continue
 raw=path.read_bytes();hashes.append(name+':'+hashlib.sha256(raw).hexdigest());props={n.get('name'):n.get('value','') for n in E.fromstring(raw).findall('property')}
 dims=[int(v.strip()) for v in props['PrefabSize'].split(',')];types=props.get('POIMarkerType','').split(',');starts=props.get('POIMarkerStart','').split('#');sizes=props.get('POIMarkerSize','').split('#');exits=[]
 for i,kind in enumerate(types):
  if kind.strip()!='RoadExit':continue
  if i>=len(starts) or i>=len(sizes):raise ValueError('Incomplete RoadExit metadata '+name)
  start=[int(v.strip()) for v in starts[i].split(',')];size=[int(v.strip()) for v in sizes[i].split(',')]
  if len(start)!=3 or len(size)!=3:raise ValueError('Invalid marker '+name)
  exits.append(start+size)
 # Explicit checked override: 12x2x12 tier-0 crop patch, no transport marker.
 isolated=name=='blueberryfield_sm' and dims==[12,2,12] and props.get('DifficultyTier')=='0' and not exits
 markerCode=','.join('new PrefabRoadMarker('+','.join(map(str,row))+')' for row in exits)
 entries.append('{'+json.dumps(name)+',new PrefabAccessRecord('+str(dims[0])+','+str(dims[2])+','+str(isolated).lower()+',new PrefabRoadMarker[]{'+markerCode+'})}')
 audit.append({'name':name,'xmlSha256':hashlib.sha256(raw).hexdigest(),'roadExitMarkers':exits,'verifiedIsolatedOverride':isolated})
fingerprint=hashlib.sha256('\n'.join(hashes).encode()).hexdigest();output=repo/'InfiniteWorld.Generation/VanillaPrefabAccessCatalog.Generated.cs'
output.write_text('// Generated from installed b10 RoadExit XML metadata; do not hand-edit.\nusing System.Collections.Generic;namespace InfiniteWorld.Generation {public static class VanillaPrefabAccessCatalog {public const string Fingerprint="'+fingerprint+'";public static readonly Dictionary<string,PrefabAccessRecord> Entries=new Dictionary<string,PrefabAccessRecord>{\n'+',\n'.join(entries)+'\n};}}\n')
path=repo/'artifacts/analysis/pp14/road-exit-metadata-audit.json';path.write_text(json.dumps({'fingerprint':fingerprint,'source':'installed b10 XML','prefabs':audit},indent=2)+'\n');print('ACCESS_CATALOG prefabs='+str(len(entries))+' withRoadExit='+str(sum(bool(x['roadExitMarkers']) for x in audit)))
