#!/usr/bin/env python3
"""Validate supplied real b10 logs; cannot prove visual quality or changed-block persistence."""
import json,pathlib,re,sys
if len(sys.argv)!=3:sys.exit('Usage: validate-b10-live.py SERVER_LOG CLIENT_LOG')
s,c=(pathlib.Path(p).read_text(errors='replace') for p in sys.argv[1:])
def profile(text,role):return re.search(r'PROFILE_ACCEPTED role='+role+r' game=V3\.4\.0-b10 .*modBuild=([a-f0-9]{24})',text)
def coherent(text,role):return re.search(r'COHERENT_ARMED role='+role+r' fingerprint=([a-f0-9]{64})',text)
sp,cp=profile(s,'server'),profile(c,'client');sg,cg=coherent(s,'server'),coherent(c,'client')
checks={'server_b10':'Version: V 3.4.0 (b10)' in s,'client_b10':'Version: V 3.4.0 (b10)' in c,'same_verified_mod_build':bool(sp and cp and sp[1]==cp[1]),'same_coherent_profile':bool(sg and cg and sg[1]==cg[1]),'server_handshake':'HANDSHAKE_ACCEPTED' in s,'client_handshake':'HANDSHAKE_SERVER_VALIDATED' in c,'client_lod_bound':'COHERENT_LOD_BOUND' in c,'native_terrain_generated':'COHERENT_GENERATION nativeTerrainMs=' in s,'no_iwe_failure':not any('[IWE]' in line and ('FAILED' in line or ' ERR ' in line) for line in (s+'\n'+c).splitlines())}
print(json.dumps({'checks':checks,'passed':all(checks.values()),'visual_lod_transition_proven':False,'native_changed_block_restart_proven':False,'dashboard_fresh_snapshot_proven':False,'note':'Inspect real graphics, changed blocks after restart and live signed dashboard separately. Passing logs alone does not complete b10 acceptance.'},indent=2));sys.exit(0 if all(checks.values()) else 1)
