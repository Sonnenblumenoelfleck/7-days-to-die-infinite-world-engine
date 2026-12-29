"""Lets the fog of installed shaders depend on the distance to the camera.

The game measures fog along the viewing direction. In the middle of the picture that is the distance; at its side a place
is up to twice as far away as its depth says. Turning the camera therefore brought land into view that was hidden before.
Changed are only the number that goes into the fog and an end of all light at the chosen distance:

  light = game's formula(distance) * clamp(8 - 8 * distance / chosen distance, 0, 1)

Lighting, textures, colour and strength of the fog stay those of the game. If a program is not built as expected the
shader is not offered, and the game keeps showing the unchanged one.
"""
import re
from shader_programs import (Module, Unexpected, need, parameter, read_shader, rename, variants, write_shader,
                             FRAGMENT, GL, VERTEX, VULKAN)

# Uniforms of the game that are fed by the mod in the copies. Equal length, so nothing moves in the programs.
FOG = ('unity_FogParams', '_IweDistantFog_')       # -, density / ln 2, 8 / chosen distance, -
WATER = ('_FogParams', '_IweWatFog')               # density, -, 8 / chosen distance, -
SCREEN = ('unity_OrthoParams', '_IweFogProjection')  # tan of half the view across and up, 8 / chosen distance, 0
VARYING = 'vs_IWEDISTANCE0'


class Rule:
    def __init__(self, source, uniform, component, distance, fade, keyword):
        self.source, self.uniform, self.component = source, uniform, component
        self.distance, self.fade, self.keyword = distance, fade, keyword


RULES = {
    'ground': Rule(FOG, FOG, 1, 'varying', FOG, 'FOG_EXP'),
    'object': Rule(FOG, FOG, 1, 'kept', FOG, 'FOG_EXP'),
    'water': Rule(WATER, WATER, 0, 'varying', WATER, None),
    'screen': Rule(WATER, None, 0, 'screen', SCREEN, None),
}


# --- OpenGL: text ---------------------------------------------------------------------------------------------------

GL_DISTANCE = '''    {
        vec3 iweAcross = vec3(hlslcc_mtx4x4unity_MatrixVP[0].x, hlslcc_mtx4x4unity_MatrixVP[1].x, hlslcc_mtx4x4unity_MatrixVP[2].x);
        vec3 iweUp = vec3(hlslcc_mtx4x4unity_MatrixVP[0].y, hlslcc_mtx4x4unity_MatrixVP[1].y, hlslcc_mtx4x4unity_MatrixVP[2].y);
        VARYING = sqrt(gl_Position.w * gl_Position.w + gl_Position.x * gl_Position.x / dot(iweAcross, iweAcross) + gl_Position.y * gl_Position.y / dot(iweUp, iweUp));
    }
'''.replace('VARYING', VARYING)


def _one(pattern, text, what):
    found = list(re.finditer(pattern, text))
    need(len(found) == 1, 'GL ' + what)
    return found[0]


def _gl(text, rule):
    if re.search(r'uniform\s+vec[34] ' + rule.source[0] + ';', text) is None:
        return None
    need(text.count('#ifdef FRAGMENT') == 1, 'GL stages')
    vertex, fragment = text.split('#ifdef FRAGMENT')
    if rule.distance == 'varying':
        need('hlslcc_mtx4x4unity_MatrixVP[4];' in vertex and vertex.count('    return;\n}') == 1 and vertex.count('void main()') == 1, 'GL vertex program')
        vertex = vertex.replace('    return;\n}', GL_DISTANCE + '    return;\n}').replace('void main()', 'out float ' + VARYING + ';\nvoid main()')
    part = vertex if rule.distance == 'kept' else fragment
    component = 'xy'[rule.component]
    product = _one(r'\n( *)(u_xlat\d+(?:\.[xyzw])?) = ([\w.]+) \* (\(-)?' + rule.source[0] + r'\.' + component + r'\)?;', part, 'fog product')
    target, depth = product.group(2), product.group(3)
    rest = part[product.end():]
    power = re.search(r'\n *' + re.escape(target) + r' = exp2\((?:\(-)?' + re.escape(target) + r'\)?\);', rest)
    need(power is not None and power.start() < 90, 'GL fog power')
    square = rest[:power.start()]
    need(square == '' or square.strip() == '%s = %s * (-%s);' % (target, target, target), 'GL fog formula')
    if rule.distance == 'varying':
        need(re.fullmatch(r'vs_TEXCOORD\d(\.z)?', depth) is not None, 'GL fog depth')
        distance, before = VARYING, ''
    elif rule.distance == 'kept':
        need(depth == target and part[:product.start()].rstrip().endswith('%s = sqrt(%s);' % (target, _root(part[:product.start()], target))), 'GL distance')
        distance, before = depth, ''
    else:
        need(depth == target and re.search(r'in  vec2 vs_TEXCOORD1;', part) is not None, 'GL screen fog')
        distance = depth + ' * sqrt(1.0 + dot((vs_TEXCOORD1.xy * 2.0 - 1.0) * SCREEN.xy, (vs_TEXCOORD1.xy * 2.0 - 1.0) * SCREEN.xy))'.replace('SCREEN', SCREEN[0])
        before = ''
    indent = product.group(1)
    start = '\n%sfloat iweDistance = %s;' % (indent, distance)
    line = product.group(0).replace('= ' + depth + ' *', '= iweDistance *')
    need(line != product.group(0), 'GL fog line')
    end = '\n%s%s = %s * clamp(8.0 - iweDistance * %s.z, 0.0, 1.0);' % (indent, target, target, rule.fade[0])
    part = part[:product.start()] + start + before + line + rest[:power.end()] + end + rest[power.end():]
    if rule.distance == 'varying':
        need(part.count('void main()') == 1, 'GL fragment program')
        part = part.replace('void main()', 'in float ' + VARYING + ';\nvoid main()')
    if rule.distance == 'kept':
        vertex = part
    else:
        fragment = part
    if rule.source is WATER and rule.distance == 'screen':
        need(re.search(r'uniform\s+vec4 ' + SCREEN[0] + ';', fragment) is not None, 'GL projection')
    text = vertex + '#ifdef FRAGMENT' + fragment
    return text.replace(*rule.fade)


def _root(before, target):
    found = re.search(re.escape(target) + r' = sqrt\(([\w.]+)\);\s*$', before)
    return found.group(1) if found else '?'


# --- Vulkan: SPIR-V -------------------------------------------------------------------------------------------------

def _distance(module, offset, location):
    """Writes the distance of the vertex to the camera into an output of its own."""
    block, matrix = module.member(offset)
    number, three, four = module.float(), module.float(3), module.float(4)
    position = [r[1:3] for r in module.rows(72) if r[3:] == [11, 0]]
    need(len(position) == 1 and position[0][1] == 0, 'position')
    pointer = {r[1] for r in module.rows(32) if r[2] == module.OUTPUT and r[3] == position[0][0]}
    place = [r[2] for r in module.rows(59) if r[1] in pointer]
    returns = [r for r in module.code if r[0] == 253]
    need(len(place) == 1 and len(returns) == 1, 'end of the vertex program')
    target = module.varying(module.OUTPUT, location, VARYING)
    rows = []
    at = module.load(rows, module.OUTPUT, four, place[0], 0)
    columns = [module.load(rows, module.UNIFORM, four, block, matrix, c) for c in range(3)]
    total = None
    for axis in (3, 0, 1):
        value = module.emit(rows, 81, number, at, axis)
        square = module.emit(rows, 133, number, value, value)
        if axis != 3:
            row = module.emit(rows, 80, three, *[module.emit(rows, 81, number, c, axis) for c in columns])
            square = module.emit(rows, 136, number, square, module.emit(rows, 148, number, row, row))
        total = square if total is None else module.emit(rows, 129, number, total, square)
    rows.append([62, target, module.emit(rows, 12, number, module.extended(), 31, total)])
    end = next(i for i, r in enumerate(module.code) if r[0] == 253)
    module.code[end:end] = rows


def _fog(module, rule, offset, fade, location):
    block, member = module.member(offset)
    number = module.float()
    found = []
    for power in [r for r in module.rows(12) if r[3] == module.extended() and r[4] == 29]:
        at = module.origin(power[5])
        if module.code[at][0] == 127:  # exp2(-x)
            at = module.origin(module.code[at][3])
        row = module.code[at]
        if row[0] != 133:
            continue
        sides = [module.origin(v) for v in row[3:5]]
        # exp2(-x * x) of the same x
        other = [module.origin(module.code[s][3]) if module.code[s][0] == 127 else s for s in sides]
        if other[0] == other[1] and module.code[other[0]][0] == 133:
            row = module.code[other[0]]
            sides = [module.origin(v) for v in row[3:5]]
        for side in (0, 1):
            factor = module.code[sides[side]]
            if factor[0] == 127:
                factor = module.code[module.origin(factor[3])]
            if factor[0] != 61:
                continue
            chain = module.code[module.result(factor[3])]
            if chain[0] == 65 and chain[3] == block and [module.value(v) for v in chain[4:]] == [member, rule.component]:
                found.append((power, row, side))
    need(len(found) == 1, 'fog formula')
    power, product, side = found[0]
    rows, depth = [], product[4 - side]
    if rule.distance == 'varying':
        distance = module.emit(rows, 61, number, module.varying(module.INPUT, location, VARYING))
    elif rule.distance == 'kept':
        root = module.code[module.origin(depth)]
        need(root[0] == 12 and root[4] == 31, 'distance of the vertex')
        distance = depth
    else:
        two = module.float(2)
        kinds = [r[1] for r in module.rows(32) if r[2:] == [module.INPUT, two]]
        inputs = [r[2] for r in module.rows(59) if r[1] in kinds]
        need(len(inputs) == 1, 'place in the picture')
        place = module.emit(rows, 61, two, inputs[0])
        both = lambda v: module.emit(rows, 80, two, module.number(v), module.number(v))
        place = module.emit(rows, 129, two, module.emit(rows, 133, two, place, both(2.0)), both(-1.0))
        projection = module.load(rows, module.UNIFORM, module.float(4), *module.member(fade))
        place = module.emit(rows, 133, two, place, module.emit(rows, 79, two, projection, projection, 0, 1))
        longer = module.emit(rows, 129, number, module.emit(rows, 148, number, place, place), module.number(1.0))
        distance = module.emit(rows, 133, number, depth, module.emit(rows, 12, number, module.extended(), 31, longer))
    end_block, end_member = module.member(fade)
    end = module.load(rows, module.UNIFORM, number, end_block, end_member, 2)
    end = module.emit(rows, 133, number, distance, end)
    end = module.emit(rows, 131, number, module.number(8.0), end)
    end = module.emit(rows, 12, number, module.extended(), 43, end, module.number(0.0), module.number(1.0))
    at = next(i for i, r in enumerate(module.code) if r is product)
    module.code[at:at] = rows
    product[4 - side] = distance
    at = next(i for i, r in enumerate(module.code) if r is power)
    whole, power[2] = power[2], module.new()
    module.code.insert(at + 1, [133, number, whole, power[2], end])


def _vulkan(program, parameters, rule):
    stage = 'V' if rule.distance == 'kept' else 'P'
    offset = parameter(parameters, rule.source[0], stage)
    if offset is None:
        return False
    fade = parameter(parameters, rule.fade[0], stage)
    need(fade is not None, 'projection')
    stages = {s: Module(data) for s, data in program.stages().items()}
    need(set(stages) == {VERTEX, FRAGMENT}, 'stages')
    location = 1 + max(stages[VERTEX].locations() + stages[FRAGMENT].locations())
    need(location < 16, 'free output')
    if rule.distance == 'varying':
        matrix = parameter(parameters, 'unity_MatrixVP', 'V')
        need(matrix is not None, 'camera matrix')
        _distance(stages[VERTEX], matrix, location)
    _fog(stages[VERTEX if rule.distance == 'kept' else FRAGMENT], rule, offset, fade, location)
    program.replace_stages({s: m.pack() for s, m in stages.items()})
    return True


def patch(data, kind):
    """Changes a shader object as UnityPy reads it. Returns the number of changed programs per platform."""
    rule, blobs, changed = RULES[kind], read_shader(data), {GL: 0, VULKAN: 0}
    done, fogged = set(), {}
    for platform, program, parameters in list(variants(data['m_ParsedForm'])):
        if platform not in blobs or (platform, program) in done:
            continue
        done.add((platform, program))
        entry, description = blobs[platform].programs[program], blobs[platform].programs[parameters]
        need(description.code is None, 'parameters')
        if platform == GL:
            text = _gl(entry.code.decode(), rule)
            if text is not None:
                entry.code = text.encode()
        else:
            text = _vulkan(entry, description.data, rule) or None
        if text is not None:
            changed[platform] += 1
            fogged[id(description)] = description
        need(text is not None or rule.keyword not in entry.keywords, 'fog program without fog')
    need(blobs.keys() <= {GL, VULKAN} and all(changed[p] for p in blobs), 'no fog found')
    for description in fogged.values():
        description.data = rename(description.data, *rule.fade)
    write_shader(data, blobs)
    return changed
