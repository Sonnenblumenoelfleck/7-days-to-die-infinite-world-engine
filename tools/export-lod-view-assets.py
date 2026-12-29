#!/usr/bin/env python3
"""Local input for tools/headless-lod.sh: the tree pictures of an installed game.

Usage: tools/export-lod-view-assets.py GAME_DIR OUT_FILE

The running client reads the same data itself (TreeImpostors.cs). This tool exists so that
the distant forest can be looked at without a GPU. The output contains game textures: it
stays on this machine and must never be committed or packaged.
"""
import pathlib
import re
import struct
import sys
import xml.etree.ElementTree as ET

import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

game, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
repo = pathlib.Path(__file__).resolve().parent.parent
assert repo not in out.resolve().parents or 'artifacts' in out.resolve().parts, 'Game data must stay out of the repository'
env = UnityPy.load(str(game / 'Data/Bundles/Standalone/Entities/trees'))
prefabs = {k.lower(): v for k, v in env.container.items() if k.endswith('.prefab')}
blocks = {b.get('name'): {p.get('name'): p.get('value') for p in b.findall('property') if p.get('name')}
          for b in ET.parse(game / 'Data/Config/blocks.xml').getroot().iter('block')}


def prop(name, key):
    for _ in range(12):
        if name not in blocks:
            return None
        if key in blocks[name]:
            return blocks[name][key]
        name = blocks[name].get('Extends')
    return None


def billboard(root):
    """Mesh, material and height factor of the last LOD, if it is a billboard."""
    for ref in children(root):
        go = ref.read().m_GameObject.read()
        if go.m_Name.endswith('_LOD3'):
            mesh = material = None
            for c in components(go):
                if c.type.name == 'MeshFilter':
                    mesh = c.read().m_Mesh
                elif c.type.name == 'MeshRenderer':
                    material = c.read().m_Materials[0]
            return mesh, material
    return None


def components(go):
    return [c.component if hasattr(c, 'component') else c[1] for c in go.m_Component]


def children(go):
    return next(c for c in components(go) if c.type.name == 'Transform').read().m_Children


def scale(go):
    return next(c for c in components(go) if c.type.name == 'Transform').read().m_LocalScale


names = sorted(set(re.findall(r'"(tree\w+)"', (repo / 'InfiniteWorld.Generation/VanillaVegetationCatalog.Generated.cs').read_text() + (repo / 'InfiniteWorld.Generation/LodForest.cs').read_text())))
sources, index, species = [], {}, []
for name in names:
    model = (prop(name, 'Model') or '').split('?')[-1].lower()
    key = next((k for k in prefabs if model and k.endswith(model)), None)
    if not key:
        continue
    root = prefabs[key].read()
    found = billboard(root)
    if not found or not found[0] or not found[1]:
        continue
    material = found[1].read()
    texture = dict(material.m_SavedProperties.m_TexEnvs)['_MainTex'].m_Texture
    pair = (found[0].path_id, texture.path_id)
    if pair not in index:
        index[pair] = len(sources)
        handler = MeshHandler(found[0].read())
        handler.process()
        image = texture.read().image.convert('RGBA').resize((1024, 1024)).transpose(1)
        count = len(handler.m_Vertices) // 6 * 6
        positions = [float(c) for v in handler.m_Vertices[:count] for c in v[:3]]
        # Unity meshes are left handed; UnityPy keeps the stored values.
        uv = [float(c) for v in handler.m_UV0[:count] for c in v[:2]]
        sources.append((image.tobytes(), positions, uv))
    s = scale(root)
    species.append((name, index[pair], s.y if hasattr(s, 'y') else s.Y))

out.parent.mkdir(parents=True, exist_ok=True)
with open(out, 'wb') as f:
    f.write(struct.pack('<i', len(sources)))
    for rgba, positions, uv in sources:
        f.write(struct.pack('<iii', 1024, 1024, len(positions)))
        f.write(rgba)
        f.write(struct.pack('<%df' % len(positions), *positions))
        f.write(struct.pack('<%df' % len(uv), *uv))
    f.write(struct.pack('<i', len(species)))
    for name, source, size in species:
        raw = name.encode()
        f.write(struct.pack('<i', len(raw)) + raw + struct.pack('<if', source, size))
print('LOD_VIEW_ASSETS models=%d species=%d file=%s' % (len(sources), len(species), out))
