#!/usr/bin/env python3
"""Private forward-only variants of the installed b10 diffuse terrain shaders,
and a two-sided variant of the cutout vertex-lit shader for distant trees.

Preserve compiled GL/Vulkan programs verbatim. Remove the deferred pass from
ShaderLab metadata so Unity selects opaque forward rendering, including depth,
rather than forcing an opaque surface into the transparent render queue.
"""
import hashlib
import pathlib
import sys
import UnityPy

source = next((pathlib.Path(sys.argv[1]) / 'Data/Addressables/Standalone').glob('*unitybuiltinshaders.bundle'))
assert hashlib.sha256(source.read_bytes()).hexdigest() == '7f1af45f39f930f8d65ec39c15b3b779e5f2892ce465571b6584874f164c6479', 'Unaudited b10 builtin shaders'
env = UnityPy.load(str(source))
names = {'Nature/Terrain/Diffuse': 'IWE/Terrain/DiffuseForward',
         'Hidden/TerrainEngine/Splatmap/Diffuse-AddPass': 'IWE/Terrain/DiffuseAddForward',
         'Legacy Shaders/Transparent/Cutout/VertexLit': 'IWE/Vegetation/CutoutTwoSided'}
kept = []
built = set()
for obj in env.objects:
    if obj.type.name != 'Shader':
        continue
    data = obj.read_typetree()
    form = data['m_ParsedForm']
    if form['m_Name'] not in names:
        continue
    form['m_Name'] = names[form['m_Name']]
    form['m_FallbackName'] = ''
    form['m_Dependencies'] = []  # DrawMesh explicitly submits each splat pass.
    data['m_Dependencies'] = []
    for sub in form['m_SubShaders']:
        sub['m_Passes'] = [p for p in sub['m_Passes'] if p['m_State']['m_Name'].upper() != 'DEFERRED']
        # One plane shows a tree from both sides: culling is fixed-function state, not program code.
        if form['m_Name'] == 'IWE/Vegetation/CutoutTwoSided':
            for p in sub['m_Passes']:
                assert p['m_State']['culling']['val'] == 2.0
                p['m_State']['culling']['val'] = 0.0
    obj.save_typetree(data)
    built.add(form['m_Name'])
    kept.append(obj)
# The terrain pair is required. Without the tree variant the client uses the unchanged installed shader and doubled planes.
assert {'IWE/Terrain/DiffuseForward', 'IWE/Terrain/DiffuseAddForward'} <= built, 'Terrain shaders missing'
if len(built) != len(names):
    print('NOTE not in the installed game: ' + ', '.join(sorted(set(names.values()) - built)))
for obj in env.objects:
    if obj.type.name == 'AssetBundle':
        data = obj.read_typetree()
        data['m_Name'] = 'iwe-lod-forward'
        data['m_PreloadTable'] = [{'m_FileID': 0, 'm_PathID': o.path_id} for o in kept]
        data['m_Container'] = [(o.read_typetree()['m_ParsedForm']['m_Name'].lower(),
                              {'preloadIndex': i, 'preloadSize': 1, 'asset': {'m_FileID': 0, 'm_PathID': o.path_id}})
                             for i, o in enumerate(kept)]
        data['m_Dependencies'] = []
        obj.save_typetree(data)
        kept.append(obj)
        break
bundle = next(iter(env.files.values()))
for key, serialized in list(bundle.files.items()):
    bundle.files.pop(key)
    if hasattr(serialized, 'objects'):
        serialized.objects = {o.path_id: o for o in kept}
        bundle.files['CAB-iwe-lod-forward'] = serialized
out = pathlib.Path(sys.argv[2])
out.parent.mkdir(parents=True, exist_ok=True)
out.write_bytes(bundle.save(packer='lz4'))
print(f'LOD_FORWARD_SHADER_BUILD shaders={len(built)} originalProgramsUnchanged=true')
