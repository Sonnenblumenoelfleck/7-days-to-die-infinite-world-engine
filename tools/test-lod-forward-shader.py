"""Audit the shader bundle: names, passes and exact native programs; where fog was changed, exactly the fog programs."""
import pathlib
import sys
import UnityPy
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from shader_programs import VULKAN, Module, read_shader, variants  # noqa: E402

game, built = pathlib.Path(sys.argv[1]), sys.argv[2]
sys.argv = [sys.argv[0]]
import importlib.util  # noqa: E402
spec = importlib.util.spec_from_file_location('build', pathlib.Path(__file__).with_name('build-lod-forward-shader.py'))
build = importlib.util.module_from_spec(spec)
spec.loader.exec_module(build)
originals = {}
build.collect(UnityPy.load(str(next((game / 'Data/Addressables/Standalone').glob('*unitybuiltinshaders.bundle')))), originals)
for file in build.places(game):
    if len(originals) == len(build.RADIAL):
        break
    build.collect(UnityPy.load(str(file)), originals)
copies = {}
for obj in UnityPy.load(built).objects:
    if obj.type.name == 'Shader':
        data = obj.read_typetree()
        copies[data['m_ParsedForm']['m_Name']] = data
    elif obj.type.name == 'AssetBundle':
        entries = obj.read_typetree()['m_Container']

pairs = [(o, n, False) for o, n in build.NAMES.items()] + [(o, n, True) for o, (n, _) in build.RADIAL.items()]
assert {'IWE/Terrain/DiffuseForward', 'IWE/Terrain/DiffuseAddForward'} <= set(copies)
for original, name, radial in pairs:
    if name not in copies:
        print('SKIP', name, 'not built')
        continue
    x, y = originals[original], copies[name]
    if not radial:
        for key in ['platforms', 'offsets', 'compressedLengths', 'decompressedLengths', 'compressedBlob', 'stageCounts']:
            assert x[key] == y[key], key
    for before, after in zip(x['m_ParsedForm']['m_SubShaders'], y['m_ParsedForm']['m_SubShaders']):
        if name in ('IWE/Vegetation/CutoutTwoSided', 'IWE/Radial/Cutout'):
            # The only difference of the state: both sides are drawn.
            assert all(q['m_State']['culling']['val'] == 0 for q in after['m_Passes'])
            for q in after['m_Passes']:
                q['m_State']['culling']['val'] = 2.0
        removed = [p for p in before['m_Passes'] if p['m_State']['m_Name'].upper() != 'DEFERRED'] if name.startswith(('IWE/Terrain', 'IWE/Veg', 'IWE/Radial/Ground', 'IWE/Radial/Cut')) else before['m_Passes']
        assert after['m_Passes'] == removed
    if not radial:
        print('PASS', name, 'compiledProgramsIdentical=true forwardPassMetadataIdentical=true deferredPassAbsent=true')
        continue
    a, b, changed, same = read_shader(x), read_shader(y), 0, 0
    for platform in a:
        fogged = {p for q, p, _ in variants(y['m_ParsedForm']) if q == platform}
        for i, (old, new) in enumerate(zip(a[platform].programs, b[platform].programs)):
            if old.pack() == new.pack():
                same += 1
                continue
            if new.code is None:
                assert len(old.data) == len(new.data)
                continue
            assert i in fogged and old.keywords == new.keywords
            changed += 1
            if platform == VULKAN:
                for packed in new.stages().values():
                    Module(packed)
    assert changed
    print('PASS', name, 'fogPrograms=%d unchangedPrograms=%d passMetadataIdentical=true' % (changed, same))
assert len(entries) == len(copies) and all(key == key.lower() for key, value in entries), 'Asset paths must be canonical lowercase'
print('PASS canonical shader asset paths')
