#!/usr/bin/env python3
"""Common source identity for both roles; generated source excludes itself."""
import hashlib,pathlib,os,runpy,sys
identities=runpy.run_path(str(pathlib.Path(__file__).with_name('legacy-generator-contract.py')))['identities']
root=pathlib.Path(__file__).resolve().parent.parent
files=sorted(p for pattern in ('tools/build-preview5-shader.py','InfiniteWorld.*/*.cs','Compatibility/game-profiles.json','Compatibility/*-methods.json','Packaging/**/*') for p in root.glob(pattern) if p.is_file() and p.name!='BuildIdentity.Generated.cs' and '__pycache__' not in p.parts and p.suffix not in ('.pyc','.pyo'))
files+=sorted(p for name in ('tools/pp15-generator-contract.py','tools/legacy-generator-contract.py','tools/legacy-generator-contract.json','tools/production_sources.py','tools/release_policy.py','tools/build-terrain-experiment.sh','tools/build-mods.sh') for p in root.glob(name) if p.is_file())
flavor='release' if os.environ.get('IWE_RELEASE_BUILD')=='1' else 'development'
def identity_of(flavor):
    h=hashlib.sha256();h.update(('build-flavor:'+flavor+'\0').encode())
    for p in files:h.update(p.relative_to(root).as_posix().encode()+b'\0'+p.read_bytes()+b'\0')
    return h.hexdigest()[:24]
if sys.argv[1:]==['--print']:
    # What a build of the present sources would be called; writes nothing.
    print(identity_of('release'),identity_of('development'));sys.exit()
identity=identity_of(flavor)
# Release worlds keep their identity only while their generator is proven unchanged.
advanced_id,terrain_id,natural_id=identities()
# Peers with different builds may play together only while these sources are identical. When in doubt a file belongs in the list.
T='InfiniteWorld.Terrain.Experiment/';C='InfiniteWorld.Core/'
NETWORK=['InfiniteWorld.Protocol/HandshakeCodec.cs','InfiniteWorld.Protocol/GeneratorIdentityRegistry.cs','InfiniteWorld.Protocol/NativeCoordinateCodec.cs','InfiniteWorld.Bridge/IweHelloPackage.cs','InfiniteWorld.Bridge/IwePlayablePackage.cs','InfiniteWorld.Bridge/IwePoiPackage.cs','InfiniteWorld.Bridge/IweStaticBlocksPackage.cs','InfiniteWorld.Bridge/IweSeasonPackage.cs','InfiniteWorld.Bridge/IweFarmPackage.cs','InfiniteWorld.Bridge/IweClimatePackage.cs','InfiniteWorld.Bridge/IweSeedPackage.cs','InfiniteWorld.Bridge/IweViewDistancePackage.cs',C+'Seasons.cs',C+'FarmController.cs',C+'BodyClimate.cs',C+'Contracts.cs',C+'PlayableControlFrame.cs',C+'PoiMetadataFrame.cs','InfiniteWorld.Generation/StaticBlockSnapshot.cs']
RULES=[T+n+'.cs' for n in ('CoherentTerrainMod','AdvancedWorldAdapter','InfiniteNativeWorldAdapter','PlayableCorridorAdapter','NativeBiomeConsistency','NativeHydrology','NativeFeatureDecorator','NativeVanillaPoi','NativePoiSync','CityPoiRegistry','NativePrefabs','NativeTraders','MultiplayerClientContext')]+[C+n+'.cs' for n in ('Coordinates','IweInfiniteWorld','IweWorldDefinition','InfiniteTerrainSource','InfiniteClientLease','PlayableAreaAuthority','PlayableClientLease','GameCapabilities','TraderActivation')]+['Packaging/TerrainShared/Config/blocks.xml','Packaging/Shared/Config/blocks.xml','Packaging/Shared/Config/recipes.xml']
def contract(names):
    h=hashlib.sha256()
    for name in names:h.update(name.encode()+b'\0'+(root/name).read_bytes().replace(b'\r\n',b'\n')+b'\0')
    return h.hexdigest()[:24]
(root/'InfiniteWorld.Core/BuildIdentity.Generated.cs').write_text('namespace InfiniteWorld.Core { public static class BuildIdentity { public const string Id="'+identity+'"; public const string AdvancedGenerationId="'+advanced_id+'"; public const string NaturalGenerationId="'+natural_id+'"; public const string TerrainAlgorithmId="'+terrain_id+'"; public const string NetworkContractId="'+contract(NETWORK)+'"; public const string WorldRulesId="'+contract(RULES)+'"; } }\n')
print('IWE source build '+identity)
