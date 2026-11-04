#!/usr/bin/env python3
"""Inventory installed files only. Never runs game code or authorizes patches."""
import json
import pathlib
import struct
import sys
from assembly_inventory import Assembly

KNOWN_GAME_HASH = '9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb'

def inspect(root):
    root = pathlib.Path(root)
    managed = root / '7DaysToDie_Data/Managed'
    game = Assembly(str(managed / 'Assembly-CSharp.dll'))
    names = ['Constants', 'VersionInformation', 'IModApi', 'ModEvents', 'World', 'Chunk', 'Region', 'Origin', 'NetPackageManager', 'NetPackagePlayerLogin', 'NetPackageWorldInfo', 'VersionAuthorizer', 'ConnectionManager']
    inventory = game.report(names)
    selected = set("Constants VersionInformation IModApi ModEvents World WorldBase WorldConstants WorldCreationData WorldStaticData WorldState WorldInfo Origin ChunkKey Chunk ChunkCluster ChunkManager ChunkManager/ChunkObserver ChunkProviderDisc ChunkProviderGenerateWorldFromRaw IChunkProvider IChunkProviderIndicator ChunkProviderAbstract RegionFile RegionFileManager RegionFileAccessAbstract RegionFileSectorBased RegionFileRaw NetPackagePlayerLogin NetPackageWorldInfo NetPackageChunk NetPackageEntityPosAndRot ConnectionManager NetPackageManager NetPackage NetPackageWorldInitInfo VersionAuthorizer WorldGenerationEngineFinal.WorldBuilder WorldGenerationEngineFinal.WorldBuilderConstants WorldGenerationEngineFinal.WorldBuilderStatic".split())
    inventory['types'] = {k: v for k, v in inventory['types'].items() if k in selected}
    constants = inventory['types']['Constants']
    version = {}
    for field in constants['fields']:
        if field['name'] in ('cVersionMajor', 'cVersionMinor', 'cVersionBuild'):
            version[field['name']] = struct.unpack('<i', bytes.fromhex(field['constant']))[0]
    cctor = next(m for m in constants['methods'] if m['name'] == '.cctor')
    extra = {}
    for label, path in [
        ('harmony', root / 'Mods/0_TFP_Harmony/0Harmony.dll'),
        ('tfp_harmony', root / 'Mods/0_TFP_Harmony/TfpHarmony.dll'),
        ('mscorlib', managed / 'mscorlib.dll'),
        ('netstandard', managed / 'netstandard.dll')]:
        extra[label] = Assembly(str(path)).report(['__no_type__'])
    header = (root / '7DaysToDie_Data/data.unity3d').read_bytes()[:128]
    header_strings = header.split(b'\x00')[:3]
    evidence = {
        'target': '7 Days to Die V3.4.0',
        'game_sha256': inventory['sha256'],
        'version_constants': version,
        'constants_initializer_il': cctor['il'],
        'version_constructor_il': next(m['il'] for m in inventory['types']['VersionInformation']['methods'] if m['name'] == '.ctor'),
        'unity_bundle_header': [s.decode('ascii', errors='replace') for s in header_strings],
        'runtime_file_present': (root / '7DaysToDie_Data/MonoBleedingEdge/x86_64/libmonobdwgc-2.0.so').is_file(),
        'additional_assemblies': extra,
        'managed_assembly_count': len(list(managed.glob('*.dll'))),
        'runtime_tested': False,
        'dedicated_server_verified': False,
        'patches_authorized': False,
    }
    manifest = root.parent.parent / 'appmanifest_251570.acf'
    if manifest.is_file():
        evidence['steam_manifest'] = manifest.read_text()
    evidence['known_client_profile_matches'] = (
        version == {'cVersionMajor': 3, 'cVersionMinor': 40, 'cVersionBuild': 9}
        and inventory['sha256'] == KNOWN_GAME_HASH)
    # Keep identity and selected IL evidence; do not distribute game binaries or entire method bodies.
    for item in inventory['types'].values():
        for method in item['methods']:
            method.pop('il', None)
    return inventory, evidence

if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit('Usage: python3 tools/inspect_game.py <game installation>')
    try:
        inventory, evidence = inspect(sys.argv[1])
        output = pathlib.Path('Documentation')
        output.mkdir(exist_ok=True)
        (output / 'assembly-inventory.json').write_text(json.dumps(inventory, indent=2) + '\n')
        (output / 'version-evidence.json').write_text(json.dumps(evidence, indent=2) + '\n')
        if not evidence['known_client_profile_matches']:
            sys.exit('Unknown/incompatible client profile. Integration remains blocked; supply V3.4.0 assemblies.')
        print('Verified known local V3.4.0 b9 client metadata. Server/runtime/patch compatibility remains untested.')
    except (OSError, ValueError, KeyError, struct.error) as error:
        sys.exit('Cannot verify required game files: ' + str(error))
