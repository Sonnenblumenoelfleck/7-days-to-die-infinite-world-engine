#!/usr/bin/env python3
"""Evidence for offline data paths only. Never upgrades A/B/C to completed."""
import argparse,hashlib,json,pathlib,re,sys,xml.etree.ElementTree as E
def digest(path):
 h=hashlib.sha256()
 with path.open('rb') as stream:
  for block in iter(lambda:stream.read(1024*1024),b''):h.update(block)
 return h.hexdigest()
p=argparse.ArgumentParser();p.add_argument('root');p.add_argument('label');p.add_argument('--marker',choices=['any','created','restored'],default='any');a=p.parse_args();root=pathlib.Path(a.root).resolve()
if not (root/'.iwe-test-environment').is_file():raise SystemExit('Marked test root required.')
cfg=json.loads((root/'generation-test.json').read_text());log=(root/'logs'/(a.label+'.log')).read_text(errors='replace');base=json.loads((root/'logs'/(a.label+'-result.json')).read_text());checks={'native_lifecycle':base['exit_code']==0 and not base['missing_markers'] and not base['iwe_errors']}
result={'target':cfg['target'],'mode':cfg['mode'],'network_tested':False,'rendering_tested':False,'collision_tested':False,'tier_A_complete':False,'tier_B_complete':False,'tier_C_complete':False,'checks':checks}
if cfg['mode']=='terrain':
 match=re.search(r'TERRAIN_NATIVE_PROBE chunks=2 voxelVerified=true marker=(created|restored)',log)
 checks['native_voxels_verified']=bool(match);checks['expected_marker']=bool(match and (a.marker=='any' or match[1]==a.marker));files=list((root/'userdata').rglob('*.7rg'));checks['native_region_files']=bool(files);result['marker']=match[1] if match else None;result['native_region_files']=[str(f.relative_to(root)) for f in files]
 result['fill_ms']=[float(v) for v in re.findall(r'nativeTerrainMs=([0-9.]+)',log)]
else:
 worlds=list((root/'userdata/GeneratedWorlds').glob('*/map_info.xml'));checks['one_generated_world']=len(worlds)==1
 if len(worlds)==1:
  info=E.parse(worlds[0]);props={n.get('name'):n.get('value') for n in info.getroot().findall('property') if n.get('value') is not None};generation=next((n for n in info.getroot().findall('property') if n.get('class')=='Generation'),None);generation_props={n.get('name'):n.get('value') for n in generation} if generation is not None else {}
  checks['official_6144_size']=props.get('HeightMapSize')=='6144,6144';checks['fixed_seed']=generation_props.get('Seed')==cfg['rwgSeed'];checks['raw_u16_size']=(worlds[0].parent/'dtm.raw').stat().st_size==6144*6144*2
  files=['dtm.raw','biomes.png','splat3.png','splat4.png','prefabs.xml','spawnpoints.xml','main.ttw','map_info.xml'];checks['native_world_assets']=all((worlds[0].parent/f).is_file() for f in files);result['world']=worlds[0].parent.name;result['world_properties']=props;result['asset_sha256']={f:digest(worlds[0].parent/f) for f in files}
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/'InfiniteWorld.Admin.Server'))
from core import Bridge,Audit,DEFAULTS,private_dir,METRIC
bridge=Bridge(DEFAULTS|{'BridgeDirectory':str(root/'userdata/IWE/Admin')},Audit(private_dir(root/'dashboard-validation')));bridge.refresh();checks['signed_dashboard_snapshot']=bridge.data is not None and bridge.data.get('gameVersion')==cfg['target']
if cfg['mode']=='terrain':
 # Historical evidence must remain valid after the live metric ring's retention window expires.
 checks['dashboard_native_save_metric']=bool(bridge.data and any(name=='nativeSaveRequestMs' for row in bridge.data['logs'] for name,value in METRIC.findall(row['message'])))
result['dashboard_socket_tested']=False
result['offline_checks_passed']=all(checks.values());out=root/'logs'/(a.label+'-generation.json');out.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
if not result['offline_checks_passed']:raise SystemExit(1)
