#!/usr/bin/env python3
"""Aggregate actual standalone offline evidence; never mark graphic multiplayer complete."""
import hashlib,json,pathlib,sqlite3,sys,subprocess
from importlib.util import spec_from_file_location,module_from_spec
spec=spec_from_file_location('worlddata',pathlib.Path(__file__).with_name('validate-iwe-world.py'));module=module_from_spec(spec);spec.loader.exec_module(module)
s,c=map(lambda p:pathlib.Path(p).resolve(),sys.argv[1:3])
try:
 a=module.validate(s);b=module.validate(c)
 first=json.loads((s/'logs/iwe-native-first-coherent.json').read_text());restart=json.loads((s/'logs/iwe-native-restart-coherent.json').read_text());client=json.loads((c/'logs/client-coherent.json').read_text());dash=json.loads((s/'logs/iwe-dashboard-bridge.json').read_text());meta=(s/'.iwe-world').read_text()
 databases=list((s/'userdata/IWE').glob('*/world.sqlite'));sql=False;plans=False
 for db in databases:
  with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True) as connection:
   identity=connection.execute('SELECT definition,committed_run FROM iwe_bootstrap').fetchone();rows=connection.execute('SELECT generator,substr(payload,1,4) FROM iwe_region').fetchall();sql=identity[0]==meta and identity[1]>=3 and connection.execute('PRAGMA integrity_check').fetchall()==[('ok',)];plans=bool(rows) and all(g.startswith('terrain-plan-v1/coherent-height/') and p==b'IWT1' for g,p in rows)
 source=dash['native_snapshot']['data'];serverlog=(s/'logs/iwe-native-restart.log').read_text();checks={'own_source_files_and_reference_samples':a['sourceManifestVerified'] and b['sourceManifestVerified'],'same_world_identity_and_profile':a['id']==b['id'] and (s/'.iwe-coherent-profile').read_bytes()==(c/'.iwe-coherent-profile').read_bytes(),'native_world_start':'WORLD_START name=IWE_World_001/' in serverlog,'native_blocks_and_rebuild':first['passed'] and first['marker']=='created','native_block_restart':restart['passed'] and restart['marker']=='restored','native_dtm_mapping':'IWE_BOOTSTRAP_HEIGHTS_VERIFIED' in serverlog,'sqlite_identity_and_commit':sql,'real_coherent_plans_not_fixtures':plans,'client_headless_lod_data':client['passed'],'dashboard_world_metadata':dash['passed'] and source['worldType']=='IWE standalone finite' and source['worldId']==a['id'] and source['generatorProfile']==a['profile'] and source['bootstrapSize']==a['size'],'dashboard_instance_and_shutdown':dash['automaticDiscoveryVerified'] and dash['offline_after_shutdown']}
 result={'world':a,'checks':checks,'passed':all(checks.values()),'graphicalMultiplayerComplete':False,'spawnInGameTested':False,'renderingAndCollisionTested':False,'visualLodTransitionTested':False};(s/'logs/iwe-world-validation.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2));sys.exit(0 if result['passed'] else 1)
except (OSError,ValueError,KeyError,sqlite3.Error) as e:sys.exit('Standalone evidence failed: '+str(e))
