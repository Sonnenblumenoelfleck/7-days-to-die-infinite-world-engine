#!/usr/bin/env python3
"""Verify explicit native damage layers; never upgrades API tests to player proof."""
import argparse,json,pathlib,sys
from native_log_validation import iwe_errors
p=argparse.ArgumentParser();p.add_argument('server',type=pathlib.Path);p.add_argument('client',type=pathlib.Path);p.add_argument('--first',default='pp2-first');p.add_argument('--restart',default='pp2-restart');a=p.parse_args()
for label,restored in ((a.first,False),(a.restart,True)):
 text=(a.server/'logs'/(label+'.log')).read_text(errors='replace');required=['SHUTDOWN_COMPLETE sessionClosed=True','M6_NATIVE_COMPLETE sites=4','M8_NATIVE_COMPLETE biomes=4 sites=5','IWE_PREVIEW_NATIVE_COMPLETE sites=6 nativeColumns=1536']
 if restored:required+=['IWE_CHILD_PERSISTENCE_AUDIT sites=4 allNativeChildrenAir=true']
 else:
  if text.count('PP2_TREE_DAMAGE biome=')!=4:sys.exit('Missing four native DamageBlock tree sites')
 rows=[line for line in text.splitlines() if 'PP2_DAMAGE_NATIVE chunk=' in line]
 if len(rows)!=4 or any(('marker=restored' if restored else 'marker=created') not in line for line in rows):sys.exit('Missing four material damage/persistence sites')
 missing=[s for s in required if s not in text];errors=iwe_errors(text)
 if missing or errors:sys.exit(json.dumps(dict(label=label,missing=missing,errors=errors),indent=2))
text=(a.client/'logs/pp2-ui.log').read_text(errors='replace')
for expected in ('PP2_NATIVE_MESH_SEAM verticesCompared=129 maxEdgeError=0','PP2_HUD_NATIVE togglePersistence=true snapshot=true missingWorldSafe=true','IWE_LOD_UI_PROBE controls=9'):
 if expected not in text:sys.exit('Missing native UI/mesh/HUD evidence: '+expected)
print(json.dumps(dict(passed=True,damage_api_materials=5,damage_api_sites=4,native_tree_damage_biomes=4,native_restart=True,tree_children_reload=True,mesh_edge_vertices=129,headless_ui=True,normal_mouse_attack_tested=False,network_damage_tested=False,lod_world_graphics_accepted=False),indent=2))
