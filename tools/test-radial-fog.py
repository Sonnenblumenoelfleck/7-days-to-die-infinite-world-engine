"""Runs the installed fog programs, unchanged and changed, on real pixels and compares them with the true distance.

Usage: test-radial-fog.py SHADERS.pickle [--angles] [--log FILE]
The pickle is written by build-lod-forward-shader.py --keep and never leaves this machine. OpenGL programs run as they
are; Vulkan programs run after spirv-cross has turned the same SPIR-V into GLSL. A software renderer is enough. This shows
what the programs compute, not a picture of the game.
"""
import math
import pathlib
import pickle
import re
import struct
import subprocess
import sys
import tempfile
import moderngl
import numpy as np
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from shader_programs import FRAGMENT, GL, VERTEX, VULKAN, Module, parameter, read_shader, variants  # noqa: E402

FOV, WIDTH, HEIGHT = 75.0, 1138, 640  # Upright field of view; to the side it reaches 53.7 degrees.
TAN_Y = math.tan(math.radians(FOV / 2))
TAN_X = TAN_Y * WIDTH / HEIGHT
NEAR = 0.05
ANGLES = (-50, -40, -30, -20, -10, 0, 10, 20, 30, 40, 50)
SHARES = (.25, .5, .75, .9, .97, 1.03, 1.12)  # of the chosen distance
KEYWORDS = {'ground': ({'DIRECTIONAL', 'FOG_EXP', 'LIGHTPROBE_SH'}, {'DIRECTIONAL', 'FOG_EXP'}), 'object': ({'FOG_EXP'},),
            'water': ({'DIRECTIONAL', 'LIGHTPROBE_SH'}, {'DIRECTIONAL'}), 'screen': ({'FOG_EXP'}, set())}


def view(yaw):
    """World to camera; the camera stands at the origin of a world far from zero, as in the game."""
    c, s = math.cos(yaw), math.sin(yaw)
    return np.array([[c, 0, -s, 0], [0, 1, 0, 0], [s, 0, c, 0], [0, 0, 0, 1]], float)


def projection(far, reversed_depth):
    m = np.zeros((4, 4))
    m[0, 0], m[1, 1], m[3, 2] = 1 / TAN_X, 1 / TAN_Y, 1
    if reversed_depth:
        m[2, 2], m[2, 3] = -NEAR / (far - NEAR), far * NEAR / (far - NEAR)
    else:
        m[2, 2], m[2, 3] = (far + NEAR) / (far - NEAR), -2 * far * NEAR / (far - NEAR)
    return m


class Uniforms:
    def __init__(self, radius, density, far, yaw, reversed_depth):
        r = 8.0 / radius
        ln2 = math.log(2)
        self.values = {
            'unity_FogParams': (density / math.sqrt(ln2), density / ln2, 0, 0), '_IweDistantFog_': (0, density / ln2, r, 0),
            '_FogParams': (density, 0, 0, 0), '_IweWatFog': (density, 0, r, 0), 'unity_OrthoParams': (0, 0, 0, 0),
            '_IweFogProjection': (TAN_X, TAN_Y, r, 0), '_ProjectionParams': (1, NEAR, far, 1 / far),
            '_ZBufferParams': (far / NEAR - 1, 1, 0, 1 / far) if reversed_depth else (1 - far / NEAR, far / NEAR, 0, 1 / NEAR),
            '_MainTex_ST': (1, 1, 0, 0), '_RenderViewportScaleFactor': (1,), '_WorldSpaceLightPos0': (0, 1, 0, 0),
            '_ScreenParams': (WIDTH, HEIGHT, 1, 1), '_Color': (1, 1, 1, 1), '_LightColor0': (.5, .5, .5, 1),
            'unity_OcclusionMaskSelector': (1, 0, 0, 0)}
        v = view(yaw)
        for name, matrix in (('unity_ObjectToWorld', np.eye(4)), ('unity_WorldToObject', np.eye(4)), ('unity_MatrixV', v),
                             ('unity_MatrixInvV', np.linalg.inv(v)), ('unity_MatrixVP', projection(far, reversed_depth) @ v)):
            self.values[name] = tuple(matrix.T.flatten())  # columns
        self.fog = 0.0

    def get(self, name):
        if name in ('unity_FogColor', '_FogColor'):
            return (self.fog,) * 4
        return self.values.get(name.replace('hlslcc_mtx4x4', ''))


def points(radius, yaw):
    """Small squares at known directions and distances, seen from the middle of the picture upwards and downwards."""
    out = []
    for row, share in enumerate(SHARES):
        up = math.radians((row - len(SHARES) // 2) * 8)
        for angle in ANGLES:
            side = math.radians(angle)
            line = np.array([math.sin(side), math.tan(up) * math.cos(side), math.cos(side)])
            line /= np.linalg.norm(line)
            out.append((angle, share, share * radius, line))
    return out


def mesh(marks, yaw):
    back = np.linalg.inv(view(yaw))[:3, :3]
    corners = []
    for _, _, distance, line in marks:
        middle, size = line * distance, distance * .012
        for x, y in ((-1, -1), (1, -1), (1, 1), (-1, -1), (1, 1), (-1, 1)):
            corners.append(back @ (middle + np.array([x * size, y * size, 0])))
    return np.array(corners)


def pixel(line, flipped):
    x, y = line[0] / line[2] / TAN_X, line[1] / line[2] / TAN_Y
    x, y = (x + 1) / 2 * WIDTH, ((-y if flipped else y) + 1) / 2 * HEIGHT
    x, y = int(x), int(y)
    ray = np.array([((x + .5) / WIDTH * 2 - 1) * TAN_X, ((y + .5) / HEIGHT * 2 - 1) * TAN_Y, 1.0])
    return x, y, ray


class Runner:
    def __init__(self):
        try:
            self.context = moderngl.create_standalone_context(backend='egl')
        except Exception:
            self.context = moderngl.create_standalone_context()
        self.target = self.context.simple_framebuffer((WIDTH, HEIGHT), components=4, dtype='f4')
        self.compiled = {}

    def program(self, entry, description, platform):
        key = (platform, entry.code)
        if key in self.compiled:
            return self.compiled[key]
        blocks = {}
        if platform == GL:
            vertex, fragment = entry.code.decode().split('#ifdef FRAGMENT')
            cut = lambda s: '#version 430\n' + s[re.search(r'#version \d+', s).end():s.rindex('#endif')]
            texts = cut(vertex), cut(fragment)
        else:
            texts = []
            for stage, letter in ((VERTEX, 'V'), (FRAGMENT, 'P')):
                with tempfile.TemporaryDirectory() as folder:
                    path = pathlib.Path(folder, 'm.spv')
                    path.write_bytes(Module(entry.stages()[stage]).words())
                    subprocess.run(['spirv-val', str(path)], check=True, capture_output=True)
                    text = subprocess.run(['spirv-cross', str(path), '--version', '430', '--no-es', '--no-420pack-extension'],
                                          check=True, capture_output=True, text=True).stdout
                found = re.findall(r'uniform (\w+)\s*\{', text)
                for name in found:
                    text = re.sub(r'\b' + name + r'\b', 'Block' + letter, text)
                    blocks['Block' + letter] = letter
                # Two stages may use one number for different textures.
                text = re.sub(r'layout\(binding = \d+(, std140)?\)', lambda m: 'layout(std140)' if m.group(1) else '', text)
                text = re.sub(r'\b_(\d+)\b', lambda m: '_%s%s' % (letter, m.group(1)), text)
                texts.append(text)
        program = self.context.program(vertex_shader=texts[0], fragment_shader=texts[1])
        self.compiled[key] = program, blocks
        return self.compiled[key]

    def render(self, entry, description, platform, uniforms, corners, texel):
        program, blocks = self.program(entry, description, platform)
        keep, unit = [], 0
        for name in program:
            item = program[name]
            if isinstance(item, moderngl.Uniform):
                if item.gl_type in (0x8B5E, 0x8B5F, 0x8B60, 0x8B62):
                    kind = item.gl_type
                    data = struct.pack('4f', *texel)
                    texture = (self.context.texture_cube((1, 1), 4, data * 6, dtype='f4') if kind == 0x8B60 else
                               self.context.texture3d((1, 1, 1), 4, data, dtype='f4') if kind == 0x8B5F else
                               self.context.texture((1, 1), 4, data, dtype='f4'))
                    texture.use(unit)
                    item.value = unit
                    unit += 1
                    keep.append(texture)
                    continue
                value = uniforms.get(name.split('[')[0])
                size = item.array_length * item.dimension
                data = list(value or ()) + [0.0] * size
                item.write(struct.pack('%df' % size, *data[:size]) if item.gl_type in (0x1406, 0x8B50, 0x8B51, 0x8B52) else bytes(4 * size))
            elif isinstance(item, moderngl.UniformBlock):
                data = bytearray(item.size)
                letter = blocks[name]
                for known in list(uniforms.values) + ['unity_FogColor', '_FogColor']:
                    offset = parameter(description.data, known, letter)
                    if offset is not None:
                        value = struct.pack('%df' % len(uniforms.get(known)), *uniforms.get(known))[:len(data) - offset]
                        data[offset:offset + len(value)] = value
                buffer = self.context.buffer(bytes(data))
                item.binding = 0 if letter == 'V' else 1
                buffer.bind_to_uniform_block(item.binding)
                keep.append(buffer)
        content, first = [], True
        for name in program:
            item = program[name]
            if isinstance(item, moderngl.Attribute):
                place = 'POSITION' in name if platform == GL else item.location == 0
                values = np.tile(np.array([0, 1, 0, 1], 'f4'), (len(corners), 1))
                if place:
                    values[:, :3] = corners
                buffer = self.context.buffer(values[:, :item.dimension].astype('f4').tobytes())
                keep.append(buffer)
                content.append((buffer, '%df' % item.dimension, name))
        array = self.context.vertex_array(program, content)
        self.target.use()
        self.target.clear(0, 0, 0, 0)
        self.context.disable(moderngl.DEPTH_TEST | moderngl.CULL_FACE | moderngl.BLEND)
        array.render()
        image = np.frombuffer(self.target.read(components=4, dtype='f4'), 'f4').reshape(HEIGHT, WIDTH, 4).copy()
        array.release()
        for item in keep:
            item.release()
        return image

    def light(self, *args):
        """Light that passes the fog, for every pixel: difference between a white and a black fog.

        A pass that adds light has no fog colour: there it is the share of the light without any fog.
        """
        uniforms = args[3]
        if b'FogColor' not in args[1].data:
            image, fog = self.render(*args), dict(uniforms.values)
            for name in ('unity_FogParams', '_IweDistantFog_', '_FogParams', '_IweWatFog'):
                uniforms.values[name] = (0, 0, 0, 0)
            clear = self.render(*args)
            uniforms.values = fog
            return image[:, :, 0] / np.maximum(clear[:, :, 0], 1e-9)
        uniforms.fog = 0.0
        dark = self.render(*args)
        uniforms.fog = 1.0
        bright = self.render(*args)
        return 1 - (bright - dark)[:, :, 0]


def choose(data, kind, platform):
    blob = read_shader(data)[platform]
    for wanted in KEYWORDS[kind]:
        for p, program, index in variants(data['m_ParsedForm']):
            if p == platform and set(blob.programs[program].keywords) == wanted:
                yield blob.programs[program], blob.programs[index]
                break


def expected(kind, entry, density, radius, distance, depth, changed):
    way = distance if changed or kind == 'object' else depth
    if kind == 'water' or kind == 'screen' and 'FOG_EXP' not in entry.keywords:
        light = 2 ** -(density * way) ** 2
    elif kind == 'screen':
        light = 2 ** -(density * way)
    else:
        light = math.exp(-density * way)
    return light * (min(1, max(0, 8 - 8 * distance / radius)) if changed else 1)


def main():
    shaders = pickle.load(open(sys.argv[1], 'rb'))
    log = open(sys.argv[sys.argv.index('--log') + 1], 'w') if '--log' in sys.argv else None
    runner, failures, checks = Runner(), 0, 0
    if log:
        log.write('shader,platform,program,chosenDistance,farClip,cameraYaw,angle,worldX,worldY,worldZ,distance,cameraDepth,insideFrustum,'
                  'insideChosenDistance,lightOriginal,lightChanged,lightAtSameDistanceInTheMiddle\n')
    for name, (kind, before, after) in shaders.items():
        for platform, title in ((GL, 'OpenGL'), (VULKAN, 'Vulkan')):
            pairs = list(zip(choose(before, kind, platform), choose(after, kind, platform)))
            assert pairs, name + ' has no fog program for ' + title
            for number, (old, new) in enumerate(pairs):
                worst = [0.0, 0.0]
                spread = [0.0, 0.0]
                for radius in (4096, 8192, 16384):
                    density, far, yaw = 2.3 / radius, radius * 1.2 + 256, .7
                    marks = points(radius, yaw)
                    for version, (entry, description) in enumerate((old, new)):
                        uniforms = Uniforms(radius, density, far, yaw, platform == VULKAN)
                        flipped = platform == VULKAN
                        found = {}
                        if kind == 'screen':
                            # One depth for the whole picture: the depth of every place is the same, its distance is not.
                            corners = np.array([[-1, -1, 0], [3, -1, 0], [-1, 3, 0]], float)
                            for share in SHARES:
                                depth = share * radius * .75
                                raw = (far / depth - 1) / (far / NEAR - 1) if platform == VULKAN else (1 / (depth / far) - far / NEAR) / (1 - far / NEAR)
                                image = runner.light(entry, description, platform, uniforms, corners, (raw,) * 4)
                                for angle, _, _, line in marks:
                                    x, y, ray = pixel(line, flipped)
                                    distance = depth * np.linalg.norm(ray)
                                    found[angle, share, tuple(line)] = image[y, x], distance, depth, ray * depth
                        else:
                            image = runner.light(entry, description, platform, uniforms, mesh(marks, yaw),
                                                 (.5, .5, .5, 1) if kind == 'water' else (1, 1, 1, 1))  # Water is not drawn in front of sky.
                            for angle, share, distance, line in marks:
                                x, y, ray = pixel(line, flipped)
                                if flipped:
                                    ray = ray * np.array([1, -1, 1])
                                depth = distance * line[2]
                                found[angle, share, tuple(line)] = image[y, x], depth * np.linalg.norm(ray), depth, line * distance
                        for (angle, share, _), (light, distance, depth, place) in found.items():
                            wanted = expected(kind, entry, density, radius, distance, depth, version == 1)
                            worst[version] = max(worst[version], abs(light - wanted))
                            middle = expected(kind, entry, density, radius, distance, distance, version == 1)
                            spread[version] = max(spread[version], abs(light - middle))
                            if version == 0:
                                marks_light = main.lights = getattr(main, 'lights', {})
                                marks_light[angle, share] = light
                            elif log:
                                world = np.linalg.inv(view(yaw))[:3, :3] @ place
                                log.write('%s,%s,%d,%d,%.0f,%.1f,%d,%.1f,%.1f,%.1f,%.1f,%.1f,%s,%s,%.5f,%.5f,%.5f\n' % (
                                    name, title, number, radius, far, math.degrees(yaw), angle, *world, distance, depth,
                                    'true', str(distance <= radius).lower(), main.lights[angle, share], light, middle))
                checks += 2
                # Depth itself is only known to about a percent of 16 km in OpenGL, where most numbers lie close to the camera.
                limit = .025 if kind == 'screen' and platform == GL else .002
                good = worst[0] < limit and worst[1] < limit and spread[1] < limit
                failures += not good
                print('%s %s %s program %d %s: original differs from its formula by %.4f, from the same distance in the middle by %.3f; '
                      'changed differs from the true distance by %.4f' % ('PASS' if good else 'FAIL', name, title, number,
                                                                         '+'.join(old[0].keywords) or '-', worst[0], spread[0], worst[1]))
    print('RADIAL_FOG programs=%d failures=%d renderer=%s' % (checks, failures, runner.context.info['GL_RENDERER']))
    return failures != 0


if __name__ == '__main__':
    sys.exit(main())
