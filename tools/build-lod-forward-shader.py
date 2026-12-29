#!/usr/bin/env python3
"""Private copies of installed b10 shaders for the distant view, built on the machine that has the game.

1. Forward-only variants of the diffuse terrain shaders and a two-sided variant of the cutout vertex-lit shader for
   distant trees. Their compiled GL/Vulkan programs stay verbatim: only the deferred pass leaves the ShaderLab metadata,
   so that Unity selects opaque forward rendering, including depth.
2. The same shaders, distant water and the fog of the finished picture once more under the name IWE/Radial/..., with fog
   that depends on the distance to the camera instead of the depth (radial_fog.py). A shader that is not built as
   expected is left out with a note; the client then uses the unchanged one.

Usage: build-lod-forward-shader.py GAME OUTPUT [--keep PICKLE]   (the pickle is only for test-radial-fog.py)
"""
import copy
import hashlib
import pathlib
import pickle
import sys
import UnityPy
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import radial_fog  # noqa: E402
from shader_programs import Unexpected  # noqa: E402

AUDITED = {'7f1af45f39f930f8d65ec39c15b3b779e5f2892ce465571b6584874f164c6479': 'client',
           '6a8a9ad91494690572c63a3f36739c23fdf2170d035b9519a9d7ee0d756dd874': 'dedicated server'}
NAMES = {'Nature/Terrain/Diffuse': 'IWE/Terrain/DiffuseForward',
         'Hidden/TerrainEngine/Splatmap/Diffuse-AddPass': 'IWE/Terrain/DiffuseAddForward',
         'Legacy Shaders/Transparent/Cutout/VertexLit': 'IWE/Vegetation/CutoutTwoSided'}
RADIAL = {'Nature/Terrain/Diffuse': ('IWE/Radial/Ground', 'ground'),
          'Hidden/TerrainEngine/Splatmap/Diffuse-AddPass': ('IWE/Radial/GroundAdd', 'ground'),
          'Legacy Shaders/VertexLit': ('IWE/Radial/Object', 'object'),
          'Legacy Shaders/Transparent/Cutout/VertexLit': ('IWE/Radial/Cutout', 'object'),
          'Game/Water Distant Surface': ('IWE/Radial/Water', 'water'),
          'Hidden/PostProcessing/DeferredFog': ('IWE/Radial/Picture', 'screen')}


def places(game):
    """Files of the game that hold shaders, the likely ones first."""
    folder = game / 'Data/Addressables/Standalone'
    yield from folder.glob('shaders_assets_all*.bundle')
    for data in sorted(game.glob('*_Data')):
        for name in ('data.unity3d', 'globalgamemanagers.assets', 'resources.assets', 'Resources/unity_builtin_extra'):
            if (data / name).is_file():
                yield data / name
        yield from sorted(data.glob('sharedassets*.assets'), key=lambda f: f.stat().st_size)
    yield from sorted(f for f in folder.glob('*.bundle') if 'shader' in f.name and 'unitybuiltin' not in f.name and 'shaders_assets_all' not in f.name)


def collect(environment, found):
    for obj in environment.objects:
        if obj.type.name == 'Shader':
            data = obj.read_typetree()
            if data['m_ParsedForm']['m_Name'] in RADIAL:
                found.setdefault(data['m_ParsedForm']['m_Name'], data)


def prepare(data, name):
    form = data['m_ParsedForm']
    form['m_Name'] = name
    form['m_FallbackName'] = ''
    form['m_Dependencies'] = []  # DrawMesh explicitly submits each splat pass.
    data['m_Dependencies'] = []
    if name.startswith(('IWE/Terrain/', 'IWE/Vegetation/', 'IWE/Radial/Ground', 'IWE/Radial/Cutout')):
        for sub in form['m_SubShaders']:
            sub['m_Passes'] = [p for p in sub['m_Passes'] if p['m_State']['m_Name'].upper() != 'DEFERRED']
            # One plane shows a tree from both sides: culling is fixed-function state, not program code.
            if name in ('IWE/Vegetation/CutoutTwoSided', 'IWE/Radial/Cutout'):
                for p in sub['m_Passes']:
                    assert p['m_State']['culling']['val'] == 2.0
                    p['m_State']['culling']['val'] = 0.0
    return data


def main():
    game, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    source = next((game / 'Data/Addressables/Standalone').glob('*unitybuiltinshaders.bundle'))
    digest = hashlib.sha256(source.read_bytes()).hexdigest()
    assert digest in AUDITED, 'Unaudited b10 builtin shaders'
    env, found = UnityPy.load(str(source)), {}
    collect(env, found)
    for file in places(game):
        if len(found) == len(RADIAL):
            break
        collect(UnityPy.load(str(file)), found)
    # The terrain pair is required. Without the tree variant the client uses the unchanged installed shader and doubled planes.
    assert {'Nature/Terrain/Diffuse', 'Hidden/TerrainEngine/Splatmap/Diffuse-AddPass'} <= set(found), 'Terrain shaders missing'
    built = {name: prepare(copy.deepcopy(found[original]), name) for original, name in NAMES.items() if original in found}
    kept, radial = {}, 0
    for original, (name, kind) in RADIAL.items():
        if original not in found:
            print('NOTE not in the installed game: ' + original)
            continue
        data = prepare(copy.deepcopy(found[original]), name)
        before = copy.deepcopy(data)
        try:
            radial_fog.patch(data, kind)
        except Unexpected as error:
            print('NOTE fog of %s stays as it is: %s' % (original, error))
            continue
        built[name] = data
        kept[original] = (kind, before, data)
        radial += 1
    if '--keep' in sys.argv:
        pathlib.Path(sys.argv[sys.argv.index('--keep') + 1]).write_bytes(pickle.dumps(kept))
    template = next(o for o in env.objects if o.type.name == 'Shader')
    manifest = next(o for o in env.objects if o.type.name == 'AssetBundle')
    objects, free = {}, 1
    for name, data in sorted(built.items()):
        obj = copy.copy(template)
        while free == manifest.path_id:
            free += 1
        obj.path_id, free = free, free + 1
        obj.save_typetree(data)
        objects[name] = obj
    data = manifest.read_typetree()
    data['m_Name'] = 'iwe-lod-forward'
    data['m_PreloadTable'] = [{'m_FileID': 0, 'm_PathID': o.path_id} for o in objects.values()]
    data['m_Container'] = [(name.lower(), {'preloadIndex': i, 'preloadSize': 1, 'asset': {'m_FileID': 0, 'm_PathID': o.path_id}})
                           for i, (name, o) in enumerate(objects.items())]
    data['m_Dependencies'] = []
    manifest.save_typetree(data)
    bundle = next(iter(env.files.values()))
    for key, serialized in list(bundle.files.items()):
        bundle.files.pop(key)
        if hasattr(serialized, 'objects'):
            serialized.objects = {o.path_id: o for o in list(objects.values()) + [manifest]}
            bundle.files['CAB-iwe-lod-forward'] = serialized
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(bundle.save(packer='lz4'))
    print('LOD_FORWARD_SHADER_BUILD shaders=%d radialFog=%d/%d originalProgramsUnchanged=true' % (len(built), radial, len(RADIAL)))


if __name__ == '__main__':
    main()
