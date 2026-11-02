#!/usr/bin/env python3
"""Generate runtime allowlist only from reviewed checked-in manifests; never enroll installed files."""
import json,pathlib
root=pathlib.Path(__file__).resolve().parents[1];manifest=json.loads((root/'Compatibility/game-profiles.json').read_text());lines=['// Generated from reviewed Compatibility manifests. Do not hand-edit.','namespace InfiniteWorld.Core { public static partial class VerifiedGameProfiles {','public static readonly GameBuildProfile[] All = new GameBuildProfile[] {']
for profile in manifest['profiles']:
 p=json.loads((root/'Compatibility'/(profile['id']+'-methods.json')).read_text())
 assert all(p[k]==profile[k] for k in ('id','role','build','sha256','unity'))
 lines.append('new GameBuildProfile('+','.join([json.dumps(p['role']),str(p['build']),json.dumps(p['sha256']),json.dumps(p['unity'])])+', new VerifiedMethod[] {')
 for m in p['methods']:lines.append('new VerifiedMethod('+','.join([str(m['token']),json.dumps(m['type']),json.dumps(m['name']),str(m['parameter_count']),json.dumps(m['il_sha256']),json.dumps(m['signature'])])+'),')
 lines.append('}),')
lines+=['}; }}'];(root/'InfiniteWorld.Core/VerifiedGameProfiles.Generated.cs').write_text('\n'.join(lines)+'\n')
