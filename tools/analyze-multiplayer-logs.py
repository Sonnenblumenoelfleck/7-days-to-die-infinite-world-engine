#!/usr/bin/env python3
"""Summarize supplied full logs. Export only IWE diagnostics, never authentication/Discord tokens."""
import hashlib,json,pathlib,re,sys
if len(sys.argv)!=4:sys.exit('Usage: analyze-multiplayer-logs.py SERVER_LOG CLIENT_LOG OUTPUT.json')
result={'provenance':'Existing real multiplayer logs; inspected offline, not a new live test','logs':{}}
for role,path in zip(('server','client'),sys.argv[1:3]):
 p=pathlib.Path(path);raw=p.read_bytes();text=raw.decode(errors='replace');lines=text.splitlines()
 snapshots=[list(map(int,m)) for m in re.findall(r'NATIVE_SNAPSHOT chunks=(\d+) observedAdded=(\d+) observedRemoved=(\d+) players=(\d+)',text)]
 result['logs'][role]={'path':str(p),'sha256':hashlib.sha256(raw).hexdigest(),'line_count':len(lines),'version_v340_b9':'Version: V 3.4.0 (b9)' in text,'snapshot_count':len(snapshots),'max_observed_chunks':max((s[0] for s in snapshots),default=0),'max_observed_players':max((s[3] for s in snapshots),default=0),'observed_additions':sum(s[1] for s in snapshots),'observed_removals':sum(s[2] for s in snapshots),'server_identity_validated':'HANDSHAKE_SERVER_VALIDATED' in text,'client_response_accepted':'HANDSHAKE_ACCEPTED' in text,'iwe_error_lines':[line for line in lines if '[IWE]' in line and (' ERR ' in line or 'FAILED' in line or 'REJECTED' in line)],'graphics_api':re.findall(r'Graphics API: ([^\r\n]+)',text),'vulkan_renderer':re.findall(r'Vulkan renderer=([^\r\n]+)',text),'iwe_excerpts':[line for line in lines if '[IWE]' in line]}
result['positive_exchange_observed']=result['logs']['server']['client_response_accepted'] and result['logs']['client']['server_identity_validated']
result['not_proven']=['wrong mod version rejection','reconnect','specific native block modification surviving restart','IWE-owned native streaming','new terrain beyond original world extent','performance improvement']
pathlib.Path(sys.argv[3]).write_text(json.dumps(result,indent=2)+'\n')
print(json.dumps({role:{k:v for k,v in info.items() if k not in ('iwe_excerpts','path','iwe_error_lines')} for role,info in result['logs'].items()},indent=2))
