#!/usr/bin/env python3
"""Validate operator-supplied live logs; cannot manufacture a native border-crossing proof."""
import argparse,json,pathlib,re,sys
p=argparse.ArgumentParser();p.add_argument('server_log');p.add_argument('client_log');p.add_argument('--require-transition',action='store_true');p.add_argument('--expect-rejection',action='store_true');a=p.parse_args()
s=pathlib.Path(a.server_log).read_text(errors='replace');c=pathlib.Path(a.client_log).read_text(errors='replace')
if a.expect_rejection:
 checks={'negative_fixture_reply':'NEGATIVE_HANDSHAKE_TEST_REPLY version=0.0.0-test' in c,'server_rejects_identity':'HANDSHAKE_REJECTED' in s,'native_disconnect':'Player disconnected:' in s}
else:
 entries=re.findall(r'REGION_PLAYER_ENTER entity=(\d+) region=(-?\d+),(-?\d+)',s);by_player={}
 for entity,x,z in entries:by_player.setdefault(entity,set()).add((x,z))
 checks={'server_accepts_identity':'HANDSHAKE_ACCEPTED' in s,'client_validates_server':'HANDSHAKE_SERVER_VALIDATED' in c,'new_native_region_link':bool(re.search(r'NATIVE_REGION_LINK chunks=[1-9]\d* players=[1-9]\d* regions=[1-9]',s)),'sampled_player_region_enter':bool(entries),'clean_save':'SESSION_SAVED' in s and 'SHUTDOWN_COMPLETE sessionClosed=True' in s}
 if a.require_transition:checks['same_player_enters_distinct_regions']=any(len(v)>1 for v in by_player.values())
 checks['no_iwe_runtime_failure']=not any('[IWE]' in line and ('FAILED' in line or ' ERR ' in line) for line in (s+'\n'+c).splitlines())
result={'checks':checks,'passed':all(checks.values()),'native_terrain_beyond_original_bounds_proven':False,'specific_native_block_persistence_proven':False,'note':'Region telemetry is sampled. Physical terrain/physics/rendering and exact block persistence need additional in-game observations.'}
print(json.dumps(result,indent=2));sys.exit(0 if result['passed'] else 1)
