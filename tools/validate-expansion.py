#!/usr/bin/env python3
"""Native offline evidence only. A headless LOD sample is never a GPU/Multiplayer result."""
import json,pathlib,sys,re,sqlite3
s,c=map(lambda p:pathlib.Path(p).resolve(),sys.argv[1:])
for root in (s,c):
    if not (root/'.iwe-test-environment').is_file():raise SystemExit('Unmarked test root')
    if not (root/'.iwe-expansion').is_file():raise SystemExit('Missing expansion mode')
if (s/'.iwe-expansion').read_bytes()!=(c/'.iwe-expansion').read_bytes():raise SystemExit('Expansion mode mismatch')
for label,marker in [('expansion-first','created'),('expansion-restart','restored')]:
    text=(s/'logs'/(label+'.log')).read_text(errors='replace')
    result=json.loads((s/'logs'/(label+'-result.json')).read_text())
    if result['exit_code']!=0 or result['missing_markers'] or result['iwe_errors']:raise SystemExit('Failed native lifecycle: '+label)
    evidence=re.search(r'EXPANSION_NATIVE_PROBE chunkA=128,0 chunkB=129,0 blockX=2049 bootstrapMaxExclusive=2048 heights=true biomes=true identity=true rebuild=true marker=(created|restored) playerAdmission=closed renderingTested=false',text)
    if not evidence or evidence[1]!=marker:raise SystemExit('Missing outside native evidence: '+label)
    if 'SHUTDOWN_COMPLETE' not in text:raise SystemExit('Missing clean shutdown: '+label)
text=(c/'logs/client-headless.log').read_text(errors='replace')
client_result=json.loads((c/'logs/client-result.json').read_text())
if client_result['exit_code']!=0 or client_result['missing_markers']:raise SystemExit('Failed headless client lifecycle')
if 'EXPANSION_LOD_PROBE' not in text:raise SystemExit('Missing outside LOD data probe')
regions=list((s/'userdata').rglob('r.4.0.7rg'))
if not regions:raise SystemExit('Missing native outer region r.4.0.7rg')
databases=list((s/'userdata/IWE').glob('*/world.sqlite'))
if len(databases)!=1:raise SystemExit('Exactly one world metadata database required')
with sqlite3.connect(databases[0].as_uri()+'?mode=ro',uri=True) as db:
    if db.execute('PRAGMA integrity_check').fetchall()!=[('ok',)]:raise SystemExit('SQLite integrity failure')
    identity=db.execute('SELECT definition,committed_run FROM iwe_bootstrap').fetchone()
    if not identity or identity[0]!=(s/'.iwe-world').read_text() or identity[1]<3:raise SystemExit('World identity or restart commits missing')
    if not db.execute('SELECT 1 FROM iwe_region WHERE x=4 AND z=0').fetchone():raise SystemExit('Outside logical region not persisted')
result={'nativeOutsideChunks':[128,129],'worldBoundaryX':2048,'markerRestoredAfterProcessRestart':True,'lodDataOutsideBootstrap':True,'sqliteIntegrity':'ok','outsideLogicalRegionPersisted':[4,0],'nativeRegionFiles':[str(p.relative_to(s)) for p in regions],'playerAdmission':'closed','M5A':'partial: isolated outside chunks, not a whole playable region','M5B':'not tested','M5C':'not implemented'}
(s/'logs/expansion-validation.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
