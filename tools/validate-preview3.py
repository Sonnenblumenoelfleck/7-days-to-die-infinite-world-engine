#!/usr/bin/env python3
"""Require original-prefab/finder/render-input evidence, without claiming pixels or mouse input."""
import argparse,json,pathlib,sys
from native_log_validation import iwe_errors
p=argparse.ArgumentParser();p.add_argument('server',type=pathlib.Path);p.add_argument('client',type=pathlib.Path);p.add_argument('--first',default='pp3-first');p.add_argument('--restart',default='pp3-restart');a=p.parse_args()
for label,restart in ((a.first,False),(a.restart,True)):
 text=(a.server/'logs'/(label+'.log')).read_text(errors='replace')
 required=['SHUTDOWN_COMPLETE sessionClosed=True','M6_NATIVE_COMPLETE sites=4','M8_NATIVE_COMPLETE biomes=4 sites=5','IWE_PREVIEW_NATIVE_COMPLETE sites=6 nativeColumns=1536','PP3_NATIVE_RENDER_ENCODING topsoilTrue=bootstrapSplat topsoilFalse=nativeAsphalt','PP3_POI_NATIVE_AUDIT','nativeFinder=true','result=original-prefab-native-finder','PP3_POI_REGISTERED','finder=true originalTags=oldwest','PP3_POI_PERSISTENCE restoredAir=true' if restart else 'PP3_POI_PERSISTENCE destroyed=true']
 if restart:required.append('IWE_CHILD_PERSISTENCE_AUDIT sites=4 allNativeChildrenAir=true')
 rows=[s for s in text.splitlines() if 'PP2_DAMAGE_NATIVE chunk=' in s]
 missing=[s for s in required if s not in text]
 if len(rows)!=4 or any(('marker=restored' if restart else 'marker=created') not in s for s in rows):missing.append('four damage fixture sites with correct persistence phase')
 if text.count('M8_FINAL_CHUNK_AUDIT topsoilSplatDisabled=true columns=256')!=5:missing.append('five finalized native block/render-input column audits')
 result=json.loads((a.server/'logs'/(label+'-result.json')).read_text())
 errors=iwe_errors(text)
 if result.get('interrupted') or result.get('exit_code')!=0:errors.append('ungraceful native process')
 if missing or errors:sys.exit(json.dumps(dict(label=label,missing=missing,errors=errors),indent=2))
text=(a.client/'logs/pp3-ui.log').read_text(errors='replace')
for s in ['PP2_NATIVE_MESH_SEAM verticesCompared=129 maxEdgeError=0','PP2_HUD_NATIVE togglePersistence=true snapshot=true missingWorldSafe=true','IWE_LOD_UI_PROBE controls=9']:
 if s not in text:sys.exit('Missing native UI/mesh/HUD evidence: '+s)
print(json.dumps(dict(passed=True,native_material_inputs=True,native_prefab=True,native_position_finder=True,original_tags=True,poi_damage_api_and_restart=True,damage_api_sites=4,tree_children_reload=True,headless_ui=True,pixel_rendering_accepted=False,normal_mouse_attack_tested=False,multiplayer_tested=False,quest_integration_tested=False),indent=2))
