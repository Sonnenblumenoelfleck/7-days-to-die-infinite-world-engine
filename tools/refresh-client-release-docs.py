#!/usr/bin/env python3
"""Create a NEW documentation revision of the latest immutable binary package."""
import datetime,hashlib,json,pathlib,re,sys,uuid,zipfile
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from client_release import validate,ALLOWED
repo=pathlib.Path(__file__).resolve().parent.parent;base=repo/'artifacts/releases/client';m=json.loads((base/'latest.json').read_text());old=(base/m['zip']).resolve()
if base.resolve() not in old.parents:sys.exit('Invalid release pointer')
validate(old)
with zipfile.ZipFile(old) as z:files={n:z.read(n) for n in z.namelist()}
files['INSTALLATION.md']=(repo/'CLIENT_INSTALLATION.md').read_bytes();meta=json.loads(files['RELEASE.json']);feature=re.search(r'public const string Version="([^"]+)"',(old.parent/'source/InfiniteWorld.Generation/PlayableWorldPlanning.cs').read_text())[1];meta['feature_generator']=feature;meta['preview']='Playable Preview 5' if feature.endswith('preview-v5') else 'Playable Preview 4' if feature.endswith('preview-v4') else 'Playable Preview 3' if feature.endswith('preview-v3') else meta.get('preview','Unspecified preview');meta['documentation_updated_utc']=datetime.datetime.now(datetime.timezone.utc).isoformat();files['RELEASE.json']=(json.dumps(meta,indent=2)+'\n').encode();files['FILE_SHA256SUMS']=''.join(hashlib.sha256(files[n]).hexdigest()+'  '+n+'\n' for n in sorted(ALLOWED-{'FILE_SHA256SUMS'})).encode()
new=old.with_name(old.stem+'-docs-'+uuid.uuid4().hex[:8]+'.zip')
with zipfile.ZipFile(new,'x',compression=zipfile.ZIP_DEFLATED) as z:
 for n in sorted(files):z.writestr(n,files[n])
validate(new);pathlib.Path(str(new)+'.sha256').write_text(hashlib.sha256(new.read_bytes()).hexdigest()+'  '+new.name+'\n');tmp=base/('latest-'+uuid.uuid4().hex+'.tmp');tmp.write_text(json.dumps(dict(zip=str(new.relative_to(base)),source_build=m['source_build']),indent=2)+'\n');tmp.replace(base/'latest.json');print(new)
