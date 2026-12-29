"""Compiled shader programs of the installed game: read them, change single instructions, write them back.

Only a tool of the build on the machine that has the game. It holds no program of the game.
SMOL-V is the public domain packing of SPIR-V by Aras Pranckevicius that Unity uses for Vulkan.
Every program is packed again without a change first: only if that gives the very same bytes is it touched at all.
"""
import hashlib
import re
import struct


class Unexpected(Exception):
    """The program is not built as this tool knows it. The caller keeps the unchanged program."""


def need(condition, text):
    if not condition:
        raise Unexpected(text)


# Two digits per SPIR-V operation: flags (1 has a result, 2 has a type, 4 the rest is packed), operands relative to the result.
OPS = (
 '003000400000000040300010707240404040305050505050505050505050505050505050505050403030303039703030303030393030703000393070'
 '307142000070303030303040401000003071727239717231303030727273737272737372737372433131313231323131303131313131313131313131'
 '313131713130313132323232323232323232323232323232323232323232323232303131313131313132323232323232313332323232323232323232'
 '323232323232323232323232303032323232323231343333313130303030303030303030303000000000303003023030003030303030303030303030'
 '303030303030424110014300000000000000303000303030303030303030303030303030303030300000303030303000003030303030303030000030'
 '300000303072727373727273737273733100300030303030303030307042304040717171717171717171717171717171717171717171717171717171'
 '71717171717171')
SWAP = {}
for _a, _b in ((71, 0), (61, 1), (62, 2), (65, 3), (79, 4), (72, 7), (248, 8), (59, 9), (133, 10), (129, 11), (32, 14), (127, 15)):
    SWAP[_a] = _b
    SWAP[_b] = _a
SHUFFLE, COMPACT, DECORATE, MEMBER = 79, 13, 71, 72
SHORTER = {SHUFFLE: 5, COMPACT: 5, DECORATE: 3, 61: 4, 65: 4}
MASK = 0xffffffff


def _kind(op):
    if 2 * op >= len(OPS):
        return 0, 0
    return int(OPS[2 * op]), int(OPS[2 * op + 1])


def _extra(decoration):
    return 0 if decoration == 0 or 2 <= decoration <= 5 else 1 if 29 <= decoration <= 37 else -1


def _varint(out, value):
    value &= MASK
    while value > 127:
        out.append(value & 127 | 128)
        value >>= 7
    out.append(value)


def _zig(value):
    value &= MASK
    if value >> 31:
        value -= 1 << 32
    return (value << 1 ^ value >> 31) & MASK


def _zag(value):
    return (value >> 1 ^ -(value & 1)) & MASK


def smolv_decode(data):
    """SPIR-V as a header of five words and a list of instructions, each a list of words without its length."""
    need(data[:4] == b'LOMS', 'not SMOL-V')
    version, generator, bound, schema, size = struct.unpack_from('<5I', data, 4)
    need(version >> 24 == 1, 'SMOL-V version')
    at, last, decorated, code = 24, 0, 0, []

    def read():
        nonlocal at
        value = shift = 0
        while True:
            byte = data[at]
            at += 1
            value |= (byte & 127) << shift
            shift += 7
            if byte < 128:
                return value & MASK

    while at < len(data):
        packed = read()
        length = (packed >> 20) << 4 | packed >> 4 & 15
        op = packed >> 4 & 0xfff0 | packed & 15
        op = SWAP.get(op, op)
        length += SHORTER.get(op, 1)
        compact = op == COMPACT
        if compact:
            op = SHUFFLE
        flags, relative = _kind(op)
        row = [op]
        if flags & 2:
            row.append(read())
        if flags & 1:
            last = last + _zag(read()) & MASK
            row.append(last)
        if op in (DECORATE, MEMBER):
            decorated = decorated + _zag(read()) & MASK
            row.append(decorated)
        if op == MEMBER:
            count = data[at]
            at += 1
            index = offset = 0
            for _ in range(count):
                index = index + read() & MASK
                decoration = read()
                extra = _extra(decoration)
                if extra < 0:
                    extra = read()
                values = [read() for _ in range(extra)]
                if decoration == 35:
                    offset = values[0] = offset + values[0] & MASK
                code.append([MEMBER, decorated, index, decoration] + values)
            continue
        while relative and len(row) < length:
            row.append(last - _zag(read()) & MASK)
            relative -= 1
        if compact:
            swizzle = data[at]
            at += 1
            for shift in (6, 4, 2, 0)[:length - 5]:
                row.append(swizzle >> shift & 3)
        elif flags & 4:
            while len(row) < length:
                row.append(read())
        else:
            while len(row) < length:
                row.append(struct.unpack_from('<I', data, at)[0])
                at += 4
        code.append(row)
    need(4 * (5 + sum(map(len, code))) == size, 'SMOL-V size')
    return [version & 0xffffff, generator, bound, schema], code


def smolv_encode(header, code):
    size = 4 * (5 + sum(map(len, code)))
    out = bytearray(b'LOMS' + struct.pack('<5I', header[0] | 1 << 24, header[1], header[2], header[3], size))
    last = decorated = position = 0
    while position < len(code):
        row = code[position]
        op, length = row[0], len(row)
        swizzle = None
        if op == SHUFFLE and length <= 9 and all(v < 4 for v in row[5:]):
            op = COMPACT
            swizzle = sum(v << shift for v, shift in zip(row[5:], (6, 4, 2, 0)))
        short = length - SHORTER.get(op, 1)
        mapped = SWAP.get(op, op)
        _varint(out, short >> 4 << 20 | mapped >> 4 << 8 | (short & 15) << 4 | mapped & 15)
        flags, relative = _kind(op)
        at = 1
        if flags & 2:
            _varint(out, row[at])
            at += 1
        if flags & 1:
            _varint(out, _zig(row[at] - last))
            last = row[at]
            at += 1
        if op in (DECORATE, MEMBER):
            _varint(out, _zig(row[at] - decorated))
            decorated = row[at]
            at += 1
        if op == MEMBER:
            place, count, index, offset = len(out), 0, 0, 0
            out.append(0)
            while position < len(code) and count < 255 and code[position][0] == MEMBER and code[position][1] == decorated:
                member = code[position]
                _varint(out, member[2] - index)
                index = member[2]
                _varint(out, member[3])
                if _extra(member[3]) < 0:
                    _varint(out, len(member) - 4)
                values = list(member[4:])
                if member[3] == 35:
                    values[0], offset = values[0] - offset, values[0]
                for value in values:
                    _varint(out, value)
                position += 1
                count += 1
            out[place] = count
            continue
        while relative and at < length:
            _varint(out, _zig(last - row[at]))
            at += 1
            relative -= 1
        if swizzle is not None:
            out.append(swizzle)
        else:
            for value in row[at:]:
                if flags & 4:
                    _varint(out, value)
                else:
                    out += struct.pack('<I', value)
        position += 1
    return bytes(out)


def spirv_words(header, code):
    words = [0x07230203] + header
    for row in code:
        words.append(len(row) << 16 | row[0])
        words += row[1:]
    return struct.pack('<%dI' % len(words), *words)


GL, VULKAN = 15, 18  # GPU platforms of the installed Linux game
GL_PROGRAM, VULKAN_PROGRAM = 6, 25
VERTEX, FRAGMENT = 0, 1


def _u32(data, at):
    return struct.unpack_from('<I', data, at)[0]


class Program:
    """One entry of a program blob: a compiled program or the description of its parameters."""

    def __init__(self, data):
        self.data = data
        self.kind = _u32(data, 4)
        self.keywords = []
        self.code = None
        if self.kind < GL_PROGRAM:
            return
        at = 28
        for _ in range(_u32(data, 24)):
            size = _u32(data, at)
            self.keywords.append(data[at + 4:at + 4 + size].decode())
            at += 4 + (size + 3 & ~3)
        size = _u32(data, at)
        need(at + 4 + size <= len(data), 'program length')
        self.head, self.code, self.tail = data[:at], data[at + 4:at + 4 + size], data[at + 4 + (size + 3 & ~3):]

    def pack(self):
        if self.code is None:
            return self.data
        return self.head + struct.pack('<I', len(self.code)) + self.code + bytes(-len(self.code) % 4) + self.tail

    def stages(self):
        """Vulkan modules: stage -> SMOL-V."""
        words = struct.unpack_from('<11I', self.code)
        return {s: self.code[words[1 + 2 * s]:words[1 + 2 * s] + words[2 + 2 * s]] for s in range(5) if words[2 + 2 * s]}

    def replace_stages(self, modules):
        """Sets new modules in the order the old ones lie in the file. A new module needs a new identity as well."""
        words = list(struct.unpack_from('<11I', self.code))
        order = sorted(self.stages(), key=lambda s: words[1 + 2 * s])
        at = start = words[1 + 2 * order[0]]
        need(start == 176, 'Vulkan program header')
        head, body = bytearray(self.code[:start]), b''
        old = self.stages()
        for s in order:
            data = modules.get(s, old[s])
            need(words[1 + 2 * s] >= start, 'Vulkan program order')
            struct.pack_into('<2I', head, 4 + 8 * s, at, len(data))
            if data != old[s]:
                head[80 + 16 * s:96 + 16 * s] = hashlib.md5(data).digest()
            body += data
            at += len(data)
        need(start + sum(map(len, old.values())) == len(self.code), 'Vulkan program size')
        self.code = bytes(head) + body


def parameter(data, name, stage):
    """Offset of a uniform in the block of a Vulkan stage ('V' or 'P'), or None."""
    at = 24
    while True:
        size = _u32(data, at)
        block = data[at + 4:at + 4 + size]
        if size > 64 or not re.fullmatch(rb'[VP]Globals\d+', block):
            return None
        at += 4 + (size + 3 & ~3)
        count = _u32(data, at + 4)
        at += 8
        for _ in range(count):
            size = _u32(data, at)
            entry = data[at + 4:at + 4 + size]
            at += 4 + (size + 3 & ~3) + 24
            if entry == name.encode() and block[:1] == stage.encode():
                return _u32(data, at - 4)
        need(_u32(data, at) == 0, 'structures in the uniforms')
        at += 4


def rename(data, old, new):
    need(len(old) == len(new), 'names of equal length')
    return data.replace(struct.pack('<I', len(old)) + old.encode(), struct.pack('<I', len(new)) + new.encode())


class Blob:
    """All programs of a shader for one platform."""

    def __init__(self, segments):
        first = segments[0]
        self.rows = [struct.unpack_from('<3I', first, 4 + 12 * i) for i in range(_u32(first, 0))]
        self.count = len(segments)
        self.programs = [Program(segments[s][a:a + b]) for a, b, s in self.rows]
        need(self.pack() == segments, 'program blob layout')

    def pack(self):
        out = [bytearray() for _ in range(self.count)]
        out[0] = bytearray(4 + 12 * len(self.rows))
        struct.pack_into('<I', out[0], 0, len(self.rows))
        for i, (program, row) in enumerate(zip(self.programs, self.rows)):
            data = program.pack()
            struct.pack_into('<3I', out[0], 4 + 12 * i, len(out[row[2]]), len(data), row[2])
            out[row[2]] += data
        return [bytes(s) for s in out]


def read_shader(data):
    """Shader object as UnityPy reads it -> {platform: Blob}."""
    import lz4.block
    raw = bytes(data['compressedBlob'])
    return {p: Blob([lz4.block.decompress(raw[a:a + b], uncompressed_size=c) for a, b, c in
                     zip(data['offsets'][i], data['compressedLengths'][i], data['decompressedLengths'][i])])
            for i, p in enumerate(data['platforms'])}


def write_shader(data, blobs):
    import lz4.block
    raw, offsets, packed, plain = b'', [], [], []
    for platform in data['platforms']:
        rows = ([], [], [])
        for segment in blobs[platform].pack():
            block = lz4.block.compress(segment, mode='high_compression', store_size=False)
            for row, value in zip(rows, (len(raw), len(block), len(segment))):
                row.append(value)
            raw += block
        offsets.append(rows[0])
        packed.append(rows[1])
        plain.append(rows[2])
    data['offsets'], data['compressedLengths'], data['decompressedLengths'] = offsets, packed, plain
    data['compressedBlob'] = type(data['compressedBlob'])(raw)


def variants(form):
    """(platform, program index, parameter index) of every variant of the subshader that is used on this hardware.

    The others behind it come from fallback shaders for hardware without its features and stay as they are.
    """
    for sub in form['m_SubShaders'][:1]:
        for one in sub['m_Passes']:
            for programs, parameters in zip(one['progVertex']['m_PlayerSubPrograms'], one['progVertex']['m_ParameterBlobIndices']):
                need(len(programs) == len(parameters), 'parameters of the variants')
                for program, index in zip(programs, parameters):
                    kind = program['m_GpuProgramType']
                    if kind in (GL_PROGRAM, VULKAN_PROGRAM):
                        yield GL if kind == GL_PROGRAM else VULKAN, program['m_BlobIndex'], index


class Module:
    """SPIR-V that can be searched and extended."""
    INPUT, UNIFORM, OUTPUT = 1, 2, 3

    def __init__(self, packed):
        self.header, self.code = smolv_decode(packed)
        need(smolv_encode(self.header, self.code) == packed, 'repacking changes the program')

    def pack(self):
        return smolv_encode(self.header, self.code)

    def words(self):
        return spirv_words(self.header, self.code)

    def new(self):
        self.header[2] += 1
        return self.header[2] - 1

    def rows(self, op):
        return [r for r in self.code if r[0] == op]

    def _function(self):
        return next(i for i, r in enumerate(self.code) if r[0] == 54)

    def type(self, *row):
        """Type with these operands; SPIR-V forbids a second equal one."""
        for r in self.code:
            if r[0] == row[0] and r[2:] == list(row[1:]):
                return r[1]
        value = self.new()
        self.code.insert(self._function(), [row[0], value] + list(row[1:]))
        return value

    def float(self, count=1):
        base = self.type(22, 32)
        return base if count == 1 else self.type(23, base, count)

    def pointer(self, storage, kind):
        return self.type(32, storage, kind)

    def constant(self, kind, word):
        for r in self.code:
            if r[0] == 43 and r[1] == kind and r[3:] == [word]:
                return r[2]
        value = self.new()
        self.code.insert(self._function(), [43, kind, value, word])
        return value

    def number(self, value):
        return self.constant(self.float(), struct.unpack('<I', struct.pack('<f', value))[0])

    def index(self, value):
        return self.constant(self.type(21, 32, 1), value)

    def extended(self):
        rows = [r for r in self.rows(11) if struct.pack('<%dI' % (len(r) - 2), *r[2:]).startswith(b'GLSL.std.450')]
        need(len(rows) == 1, 'extended instructions')
        return rows[0][1]

    def uniforms(self):
        """The one block of uniforms: variable and its structure."""
        kinds = {r[1]: r[3] for r in self.rows(32) if r[2] == self.UNIFORM}
        found = [(r[2], kinds[r[1]]) for r in self.rows(59) if r[1] in kinds]
        need(len(found) == 1, 'one block of uniforms')
        return found[0]

    def member(self, offset):
        block = self.uniforms()
        found = [r[2] for r in self.rows(MEMBER) if r[1] == block[1] and r[3:] == [35, offset]]
        need(len(found) == 1, 'uniform at %d' % offset)
        return block[0], found[0]

    def value(self, ident):
        for r in self.code:
            if r[0] == 43 and r[2] == ident:
                return r[3]
        return None

    def locations(self):
        return [r[3] for r in self.rows(DECORATE) if r[2] == 30]

    def varying(self, storage, location, name):
        """Adds an input or output of one number and announces it at the entry point."""
        entry = self.rows(15)
        need(len(entry) == 1, 'one entry point')
        ident, kind = self.new(), self.pointer(storage, self.float())
        entry[0].append(ident)
        text = name.encode() + bytes(4 - len(name) % 4)
        first = next(i for i, r in enumerate(self.code) if r[0] in (DECORATE, MEMBER))
        self.code.insert(first, [DECORATE, ident, 30, location])
        named = [i for i, r in enumerate(self.code) if r[0] == 5]
        self.code.insert(named[-1] + 1 if named else first, [5, ident] + list(struct.unpack('<%dI' % (len(text) // 4), text)))
        self.code.insert(self._function(), [59, kind, ident, storage])
        return ident

    def emit(self, rows, op, kind, *operands):
        ident = self.new()
        rows.append([op, kind, ident] + list(operands))
        return ident

    def load(self, rows, storage, kind, base, *path):
        chain = self.emit(rows, 65, self.pointer(storage, kind), base, *[self.index(p) for p in path])
        return self.emit(rows, 61, kind, chain)

    def result(self, ident):
        for i, r in enumerate(self.code):
            flags = _kind(r[0])[0]
            if flags & 1 and r[2 if flags & 2 else 1] == ident:
                return i
        raise Unexpected('result missing')

    def _place(self, pointer):
        row = self.code[self.result(pointer)]
        return tuple(row[3:]) if row[0] == 65 else (pointer,)

    def origin(self, ident):
        """Instruction that made a value; follows it through temporary variables."""
        while True:
            at = self.result(ident)
            row = self.code[at]
            if row[0] != 61:
                return at
            place = self._place(row[3])
            for back in range(at - 1, -1, -1):
                if self.code[back][0] == 62 and self._place(self.code[back][1]) == place:
                    ident = self.code[back][2]
                    break
                if self.code[back][0] == 248:  # Only within one block.
                    return at
            else:
                return at
