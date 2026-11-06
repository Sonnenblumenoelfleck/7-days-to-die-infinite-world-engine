#!/usr/bin/env python3
"""Validate native evidence; never infer pixels, player input or networking."""
import argparse,hashlib,json,pathlib,sys
from native_log_validation import iwe_errors
p=argparse.ArgumentParser();p.add_argument('server',type=pathlib.Path);p.add_argument('client',type=pathlib.Path)
p.add_argument('--first',default='pp4-first');p.add_argument('--restart',default='pp4-restart');p.add_argument('--ui',default='pp4-ui');a=p.parse_args()
packages=[json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text()) for root in (a.server,a.client)]
if packages[0]['modBuild']!=packages[1]['modBuild']:sys.exit('Native client/server source-build mismatch')
if (a.server/'.iwe-advanced-profile').read_bytes()!=(a.client/'.iwe-advanced-profile').read_bytes():sys.exit('Native client/server generation profile mismatch')
assets={'house_old_modular_01','house_old_modular_02','cabin_01','store_grocery_01','warehouse_05','barn_01'}
for label,restart in ((a.first,False),(a.restart,True)):
 text=(a.server/'logs'/(label+'.log')).read_text(errors='replace')
 required=['SHUTDOWN_COMPLETE sessionClosed=True','PP4_NATIVE_COMPLETE city=true nativePrefabs=24','M6_NATIVE_COMPLETE sites=4','M8_NATIVE_COMPLETE biomes=4 sites=5']
 rows=[s for s in text.splitlines() if 'PP4_CITY_POI_AUDIT asset=' in s]
 missing=[s for s in required if s not in text]
 for asset in assets:
  if not any('asset='+asset+' ' in s and 'nativeMetadataRoundtrip=true finder=true damageApi=true' in s for s in rows):missing.append('original native audit: '+asset)
  if restart and 'PP4_POI_PERSISTENCE asset='+asset+' destroyedBlockRestoredAir=true originalStorageItemRestored=true' not in text:missing.append('native restart persistence: '+asset)
 damage=[s for s in text.splitlines() if 'PP2_DAMAGE_NATIVE chunk=' in s]
 if len(damage)!=4 or any(('marker=restored' if restart else 'marker=created') not in s for s in damage):missing.append('four native damage API fixtures')
 result=json.loads((a.server/'logs'/(label+'-result.json')).read_text());errors=iwe_errors(text)
 if any("PP4_TILE_ENTITY_ABSENT" in line and "originalSaved=True" in line for line in text.splitlines()):errors.append("Originally saved native tileentity missing")
 if result.get('interrupted') or result.get('exit_code')!=0:errors.append('ungraceful native process')
 if text.count('PP5_NATIVE_REGIONAL_ROAD site=')!=4:missing.append('four native regional road sites')
 if not restart:
  fidelity=[line for line in text.splitlines() if 'PP5_PLACEMENT_FIDELITY asset=' in line]
  for asset in assets:
   for rotation in range(4):
    if not any('asset='+asset+' ' in line and ' rotation='+str(rotation)+' ' in line and ' mismatches=0 ' in line for line in fidelity):missing.append('exact stable placement '+asset+'/'+str(rotation))
 if missing or errors:sys.exit(json.dumps(dict(label=label,missing=missing,errors=errors),indent=2))
text=(a.client/'logs'/(a.ui+'.log')).read_text(errors='replace')
for value in ['PP4_CLIENT_NATIVE_PROBE shaderEncoding=true forestMaskPositions=8 nativeMetadataTiers=3 nativeFinder=true','PP2_NATIVE_MESH_SEAM verticesCompared=129 maxEdgeError=0','PP2_HUD_NATIVE togglePersistence=true snapshot=true missingWorldSafe=true','IWE_LOD_UI_PROBE controls=9']:
 if value not in text:sys.exit('Missing headless native evidence: '+value)
print(json.dumps(dict(passed=True,source_build=packages[0]["modBuild"],generator_profile_sha256=hashlib.sha256((a.server/".iwe-advanced-profile").read_bytes()).hexdigest(),native_original_assets=6,native_placed_orientations=24,native_restart=True,headless_ui=True,synthetic_native_mask_positions=8,visible_color_accepted=False,client_multiplayer_tested=False,entry_difficulty_ui_tested=False,sleeper_activation_tested=False,quest_reset_tested=False,normal_mouse_tested=False),indent=2))
