#!/usr/bin/env python3
"""Keep PP15 worlds valid while the generator gains new profiles.

World profiles store a hash of the generator sources. Adding a profile edits
those files although the release landscapes stay the same. The stored release
identity is therefore reused only for source bytes that were reviewed here:
the review runs the digest tool and requires results equal to those recorded
from the release sources. Unreviewed edits get a new identity (fail closed).
The same holds for natural-v1, recorded from commit f96a6ca: adapting the native
code to another game version must not turn existing worlds into foreign ones.

  python3 tools/legacy-generator-contract.py verify    compare with the release
  python3 tools/legacy-generator-contract.py review    verify, then accept the current sources
"""
import concurrent.futures,hashlib,json,os,pathlib,re,runpy,subprocess,sys
ROOT=pathlib.Path(__file__).resolve().parent.parent;CONTRACT=ROOT/'tools/legacy-generator-contract.json'
normal=runpy.run_path(str(ROOT/'tools/pp15-generator-contract.py'))['generation_source']
G,T='InfiniteWorld.Generation/','InfiniteWorld.Terrain.Experiment/'
# Order is part of the PP15 identity.
ADVANCED=[G+'LakePlanning.cs',G+'RoadPlanStore.cs',G+'TerrainRoadRouting.cs',T+'NativeHydrology.cs',G+'HydrologyPlanning.cs',G+'BridgePlanning.cs',G+'WorldgenOptions.cs',G+'VegetationEntry.cs',G+'VanillaVegetationCatalog.Generated.cs',G+'RuralPlanning.cs',G+'VanillaPrefabSelection.cs',G+'RegionalWorldSettings.cs',G+'RegionalRoads.cs',G+'AdvancedWorld.cs',G+'SettlementPlanning.cs',G+'PrefabAccess.cs',G+'VanillaPrefabAccessCatalog.Generated.cs',G+'VanillaPrefabDescriptor.cs',G+'VanillaPrefabCatalog.Generated.cs',T+'CityPoiRegistry.cs',T+'AdvancedWorldAdapter.cs',T+'CoherentTerrainMod.cs',G+'IweWorldBootstrapper.cs',T+'NativeBiomeConsistency.cs',G+'CoherentWorldSource.cs',G+'PlayableWorldPlanning.cs',G+'DecorationPlanning.cs',T+'NativeFeatureDecorator.cs',T+'NativeVanillaPoi.cs','Packaging/TerrainShared/Config/blocks.xml']
TERRAIN=G+'CoherentTerrain.cs'
NATURAL=[G+'NaturalTerrain.cs',G+'NaturalHydrology.cs',G+'NaturalVegetation.cs',G+'CityLayout.cs']
def sources():
 advanced=hashlib.sha256(b''.join(normal(ROOT/p) for p in ADVANCED)).hexdigest()
 return advanced,hashlib.sha256((ROOT/TERRAIN).read_bytes()).hexdigest()
def natural_source(advanced,terrain):return hashlib.sha256((advanced+terrain).encode()+b''.join((ROOT/p).read_bytes() for p in NATURAL)).hexdigest()
def identities():
 """(advanced, terrain, natural) identities for BuildIdentity.Generated.cs."""
 advanced,terrain=sources();natural=natural_source(advanced,terrain);contract=json.loads(CONTRACT.read_text())
 if contract['reviewedNatural']==natural:natural=contract['recordedNatural']
 # Both hashes are reviewed together: the files call each other.
 if contract['reviewedAdvanced']==advanced and contract['reviewedTerrain']==terrain:return contract['releaseAdvanced'],contract['releaseTerrain'],natural
 return advanced,terrain,natural
def digest_line(text):
 """Mono may add 'abort_threads: Failed aborting id ...' to the same stream when a busy computer ends the process. Exactly one line is the digest;
 with none or several the whole text is returned, so the comparison fails and shows it."""
 lines=[l for l in text.splitlines() if re.fullmatch('[0-9a-f]{64}',l)];return lines[0] if len(lines)==1 else text.strip()
def digests(directory):
 cases=[(section,str(v)) for section in ('structures','water','plants','fields') for v in range(4)]
 cases+=[(section,str(v),'natural-v1') for section in ('structures','water','plants','fields') for v in range(4)]
 def run(case):return '/'.join(case),digest_line(subprocess.run(['mono',str(directory/'LegacyGeneratorDigest.exe'),*case],check=True,capture_output=True,text=True).stdout)
 with concurrent.futures.ThreadPoolExecutor(max(1,min(6,os.cpu_count() or 2))) as pool:return dict(pool.map(run,cases))
def main():
 if len(sys.argv)!=2 or sys.argv[1] not in ('verify','review'):raise SystemExit(__doc__)
 contract=json.loads(CONTRACT.read_text());build='artifacts/legacy-contract';(ROOT/build).mkdir(parents=True,exist_ok=True)
 # Always compile the sources that are hashed below, never a stale artifact.
 libraries=' '.join('-r:'+build+'/InfiniteWorld.'+n+'.dll' for n in ('Core','Server','Generation'));compile=''.join(' && "${compiler[@]}" "${common[@]}" -optimize+ -target:library '+' '.join('-r:'+build+'/InfiniteWorld.'+r+'.dll' for r in refs)+' -out:'+build+'/InfiniteWorld.'+n+'.dll InfiniteWorld.'+n+'/*.cs' for n,refs in (('Core',()),('Server',('Core',)),('Generation',('Core','Server'))))
 script='source tools/compiler-env.sh >/dev/null'+compile+' && "${compiler[@]}" "${common[@]}" -define:NATURAL -optimize+ '+libraries+' -out:'+build+'/LegacyGeneratorDigest.exe tools/LegacyGeneratorDigest.cs'
 subprocess.run(['bash','-c',script],cwd=ROOT,check=True);actual=digests(ROOT/build);wrong=[k for k,v in contract['digests'].items() if actual.get(k)!=v]
 # Still a failure. The second run only shows whether the landscape changed or one calculation went wrong.
 for k in wrong:
  again=digest_line(subprocess.run(['mono',str(ROOT/build/'LegacyGeneratorDigest.exe'),*k.split('/')],capture_output=True,text=True).stdout)
  print('DIFFERENT '+k+' expected='+contract['digests'][k]+' actual='+repr(actual.get(k))+' repeated='+repr(again)+(' NOT REPRODUCIBLE' if again!=actual.get(k) else ''),flush=True)
 if wrong or set(actual)!=set(contract['digests']):raise SystemExit('FAIL release landscapes changed: '+', '.join(wrong or sorted(set(actual)^set(contract['digests']))))
 if sys.argv[1]=='review':contract['reviewedAdvanced'],contract['reviewedTerrain']=sources();contract['reviewedNatural']=natural_source(*sources());CONTRACT.write_text(json.dumps(contract,indent=1)+'\n')
 a,t=sources();reviewed=contract['reviewedAdvanced']==a and contract['reviewedTerrain']==t and contract['reviewedNatural']==natural_source(a,t)
 # A stale generated file would declare existing worlds foreign. After a review it has to be generated again.
 if sys.argv[1]=='verify' and reviewed:
  generated=(ROOT/'InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text();stale=[k for k in ('releaseAdvanced','releaseTerrain','recordedNatural') if '"'+contract[k]+'"' not in generated]
  if stale:raise SystemExit('FAIL BuildIdentity.Generated.cs is stale ('+', '.join(stale)+'); run tools/generate-build-identity.py')
 print('PASS landscapes identical in '+str(sum('natural' not in k for k in actual))+' release and '+str(sum('natural' in k for k in actual))+' natural-v1 digests; reviewed sources='+str(reviewed).lower())
 return 0 if reviewed else 1
if __name__=='__main__':sys.exit(main())
