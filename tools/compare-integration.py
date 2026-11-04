#!/usr/bin/env python3
"""Compare inventories; raw IL hash differences are not semantic differences."""
import json,pathlib
s=json.loads(pathlib.Path('Documentation/server-integration-metadata.json').read_text());c=json.loads(pathlib.Path('Documentation/client-integration-metadata.json').read_text())
shared=set(s['managed_files'])&set(c['managed_files']);api=[];fields=[];bodies=[]
for name,st in s['types'].items():
 ct=c['types'].get(name)
 if ct is None:api.append({'type':name,'difference':'server only'});continue
 sm={(m['name'],m['signature']):m for m in st['methods']};cm={(m['name'],m['signature']):m for m in ct['methods']}
 if set(sm)!=set(cm):api.append({'type':name,'server_only':sorted(set(sm)-set(cm)),'client_only':sorted(set(cm)-set(sm))})
 sf={(f['name'],f['type']) for f in st['fields']};cf={(f['name'],f['type']) for f in ct['fields']}
 if sf!=cf:fields.append({'type':name,'server_only':sorted(sf-cf),'client_only':sorted(cf-sf)})
 for key in sm.keys()&cm.keys():
  if sm[key]['il_sha256']!=cm[key]['il_sha256']:bodies.append(name+'.'+key[0]+' '+key[1])
r={'target':'V3.4.0 b9','server_steam_build':'26237934','client_steam_build':'26237568','shared_managed_count':len(shared),'different_shared_files':[n for n in sorted(shared) if s['managed_files'][n]!=c['managed_files'][n]],'server_only_files':sorted(set(s['managed_files'])-set(c['managed_files'])),'client_only_files':sorted(set(c['managed_files'])-set(s['managed_files'])),'selected_api_differences':api,'selected_field_type_differences':fields,'selected_different_method_body_hashes':sorted(bodies),'harmony_hash_equal':s['harmony']['sha256']==c['harmony']['sha256']}
pathlib.Path('Documentation/integration-comparison.json').write_text(json.dumps(r,indent=2)+'\n')
print('Compared',len(shared),'Managed filenames;',len(r['different_shared_files']),'hash differences;',len(api),'selected method signature differences;',len(fields),'selected field type differences')
