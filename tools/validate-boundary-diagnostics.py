#!/usr/bin/env python3
"""Validate instrumentation evidence, never certify Survival, collision or player block persistence."""
import hashlib,json,pathlib,re,sys

def inspect(root,role):
 root=pathlib.Path(root).resolve()
 if not (root/'.iwe-test-environment').is_file() or not (root/'.iwe-infinite').is_file():raise ValueError('Marked M6 root required: '+str(root))
 logs=sorted((root/'logs').glob('manual-'+role+'-*.log'),key=lambda p:p.stat().st_mtime)
 if not logs:raise ValueError('No real manual '+role+' log in '+str(root))
 log=logs[-1];text=log.read_text(errors='replace');errors=[]
 package=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());build=package['modBuild']
 if not re.search(r'PROFILE_ACCEPTED role='+role+r'.*modBuild='+re.escape(build),text):errors.append('Running build differs from installed package or runtime profile missing')
 if 'BOUNDARY_DIAGNOSTICS_ENABLED role='+role not in text:errors.append('Diagnostic observers not enabled')
 hashes=[]
 for match in re.finditer(r'BOUNDARY_BINARY role='+role+r' build=(\w+) path=(.*?) sha256=([0-9a-f]{64}) mvid=',text):
  bid,path,sha=match.groups();p=pathlib.Path(path).resolve()
  if not p.is_relative_to(root/'runtime/Mods') or not p.is_file():errors.append('Loaded binary outside selected root: '+path);continue
  if bid!=build or hashlib.sha256(p.read_bytes()).hexdigest()!=sha:errors.append('Loaded binary changed or mismatched: '+path)
  hashes.append({'path':str(p.relative_to(root)),'sha256':sha})
 if len(hashes)!=3:errors.append('Expected three loaded assembly identity records')
 patches=re.findall(r'BOUNDARY_PATCH role='+role+r'.*target=(\S+)',text)
 for target in ['World.InBoundsForPlayersPercent','World.IsPositionInBounds','WorldBiomeProviderFromImage.GetRadiationAt','World.CanPlaceBlockAt','NetPackageSetBlock.ProcessPackage']+(['EntityPlayerLocal.WorldBoundsUpdate','EntityPlayerLocal.canEntityMove'] if role=='client' else []):
  if target not in patches:errors.append('No runtime patch inventory: '+target)
 events={}
 for match in re.finditer(r'BOUNDARY_DIAG role='+role+r' event=(\S+) calls=(\d+) (.*)',text):
  event,count,detail=match.groups();events[event]={'callsAtLastSample':int(count),'last':detail}
 if role=='client':
  if 'M6_WORLD_BOUND role=client' not in text:errors.append('Deferred native world never bound')
  if 'M6_CLIENT_CONFIRMED' not in text:errors.append('No server-confirmed client readiness')
  if not any('event=bounds-update' in l and 'originalRuns=False' in l for l in text.splitlines()):errors.append('No executed replacement WorldBoundsUpdate')
  for event in ['percent','radiation','world-placement','block-placement']:
   if event not in events:errors.append('No executed observer: '+event)
 return {'role':role,'log':str(log),'build':build,'binaries':hashes,'patches':patches,'events':events,'errors':errors}

def main():
 try:
  results=[inspect(sys.argv[1],'server'),inspect(sys.argv[2],'client')]
  if results[0]['build']!=results[1]['build']:results[0]['errors'].append('Client/server build mismatch')
  report={'kind':'live-instrumentation-evidence','survivalAcceptance':False,'manualChecksRequired':['Survival movement at x=2000, transition, 2050 and 2300; negative X/Z','No radiation, warning, pushback; jump/land; place/mine','Verify changes after full server restart'],'results':results}
  print(json.dumps(report,indent=2));return int(any(r['errors'] for r in results))
 except (OSError,ValueError,KeyError,IndexError) as ex:print(str(ex),file=sys.stderr);return 1
if __name__=='__main__':sys.exit(main())
