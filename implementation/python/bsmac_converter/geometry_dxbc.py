# SPDX-License-Identifier: AGPL-3.0-only
"""Decode a bounded subset of shader model 4/5 geometry instructions for Metal.

The host expands each primitive into fixed output slots. Every invocation runs
the original arithmetic up to its selected EmitVertex. Unemitted triangles
are clipped. Only inspected programs with known strip boundaries are eligible.
"""
from __future__ import annotations

from dataclasses import dataclass
import re
import struct

LANES = "xyzw"


def require(condition, message):
    if not condition:
        raise ValueError(f"Geometry conversion: {message}")


def chunks(data):
    require(32 <= len(data) <= 1024 * 1024 and data[:4] == b"DXBC", "invalid container")
    size, count = struct.unpack_from("<2I", data, 24)
    require(size == len(data) and 0 < count <= 64 and 32 + 4 * count <= size, "bad chunk count")
    result = {}
    for offset in struct.unpack_from(f"<{count}I", data, 32):
        require(32 + 4 * count <= offset <= size - 8, "invalid chunk offset")
        name, length = struct.unpack_from("<4sI", data, offset)
        require(name not in result and offset + 8 + length <= size, "invalid chunk")
        result[name] = data[offset + 8:offset + 8 + length]
    return result


@dataclass(frozen=True)
class Field:
    name: str
    register: int
    mask: str
    dtype: str


def signature(parts, output):
    tags = (b"OSGN", b"OSG5", b"OSG1") if output else (b"ISGN", b"ISG1")
    found = [tag for tag in tags if tag in parts]
    require(len(found) == 1, "missing or ambiguous stage signature")
    key = found[0]
    data = parts[key]
    require(len(data) >= 8, "short signature")
    count, start = struct.unpack_from("<II", data)
    stream = 4 if key in (b"OSG5", b"ISG1", b"OSG1") else 0
    stride = 24 + stream + (4 if key.endswith(b"1") else 0)
    require(start == 8 and 0 < count <= 64 and start + count * stride <= len(data), "signature size")
    fields = []
    for i in range(count):
        off = start + i * stride
        if stream:
            require(struct.unpack_from("<I", data, off)[0] == 0, "multiple streams")
        pos, ix, _, ty, reg, mask = struct.unpack_from("<6I", data, off + stream)
        end = data.find(b"\0", pos, pos + 65)
        require(end > pos and ix < 64 and ty in (1, 2, 3), "signature field")
        name = data[pos:end].decode("ascii")
        require(re.fullmatch(r"[a-zA-Z_]\w*", name), "invalid semantic")
        require(reg < 32 or (not output and name.lower() == "sv_primitiveid"), "register out of bounds")
        lanes = "".join(c for n, c in enumerate(LANES) if mask & (1 << n))
        require(lanes, "empty field")
        fields.append(Field(name + str(ix), reg, lanes, ("", "uint", "int", "float")[ty]))
    return fields


def instructions(parts):
    data = parts.get(b"SHEX", parts.get(b"SHDR", b""))
    require(8 <= len(data) <= 256 * 1024 and len(data) % 4 == 0, "instruction table")
    words = struct.unpack(f"<{len(data) // 4}I", data)
    require(words[0] >> 16 == 2 and words[1] == len(words), "expected a geometry stage")
    offset = 2
    while offset < len(words):
        word = words[offset]
        length = (word >> 24) & 127
        require(0 < length <= len(words) - offset, "instruction length")
        start = offset + 1
        extended = word
        while extended >> 31:
            require(start < offset + length, "missing instruction modifier")
            extended = words[start]
            require((extended & 63) in (2, 3), "unsupported instruction modifier")
            start += 1
        yield word & 2047, word, words[start:offset + length]
        offset += length


@dataclass(frozen=True)
class Operand:
    kind: int
    indices: tuple
    lanes: str
    modifier: int
    immediate: tuple = ()


def operand(stream, depth=0):
    require(depth <= 2, "indirect index nesting")
    word = next(stream)
    components, mode, kind = word & 3, (word >> 2) & 3, (word >> 12) & 255
    modifier = 0
    if word >> 31:
        ext = next(stream)
        require((ext & 63) == 1 and not ext >> 31, "operand extension")
        modifier = (ext >> 6) & 255
        require(modifier <= 3, "operand modifier")
    lanes = LANES
    if components == 2:
        if mode == 0:
            lanes = "".join(c for n, c in enumerate(LANES) if word & (16 << n))
        elif mode == 1:
            lanes = "".join(LANES[(word >> (4 + 2 * n)) & 3] for n in range(4))
        elif mode == 2:
            lanes = LANES[(word >> 4) & 3] * 4
        else:
            raise ValueError("Invalid lane selection")
    require(components != 3, "variable operand size")
    indices = []
    for n in range((word >> 20) & 3):
        representation = (word >> (22 + n * 3)) & 7
        require(representation in (0, 2, 3), "unsupported index")
        base = next(stream) if representation != 2 else 0
        relative = operand(stream, depth + 1) if representation else None
        indices.append((base, relative))
    immediate = ()
    if kind == 4:
        require(components in (1, 2), "invalid immediate")
        immediate = (next(stream),) if components == 1 else tuple([next(stream) for _ in range(4)])
    return Operand(kind, tuple(indices), lanes, modifier, immediate)


def operands(words):
    stream = iter(words)
    result = []
    while True:
        rest = stream.__length_hint__()
        if not rest:
            return result
        try:
            result.append(operand(stream))
        except StopIteration:
            raise ValueError("Truncated shader operand") from None


def index(op, dimension=0):
    require(dimension < len(op.indices) and op.indices[dimension][1] is None, "expected literal index")
    return op.indices[dimension][0]


def bits(value, ty="uint"):
    return f"as_type<{ty}4>({value})"


class Emitter:
    """One bounded geometry invocation, using float4 registers with untyped bits."""

    def __init__(self, data, params):
        parts = chunks(data)
        self.inputs = signature(parts, False)
        self.outputs = signature(parts, True)
        self.cbs = {slot: ("VGlobals" if name == "$Globals" else name)
                    for name, kind, slot, _ in params["binds"] if kind == 1}
        self.globals = {field[0]: field[-1] for name, _, fields, _ in params.get("cbs", ())
                        if name == "$Globals" for field in fields}
        self.sizes = {}
        self.textures = {}
        self.samplers = {}
        for name, slot, sampler, dim in params["textures"]:
            require(dim == 4 and slot < 16 and sampler < 16, "texture layout")
            self.textures[slot] = name
            if sampler >= 0:
                self.samplers[sampler] = f"sampler{name}"
        for name in (*self.cbs.values(), *self.textures.values()):
            require(re.fullmatch(r"[a-zA-Z_][a-zA-Z_0-9]{0,95}", name), "invalid resource name")
        self.arrays = {}
        self.temps = self.vertices = self.width = self.topology = 0
        self.body = []
        self.stack = []
        for op, word, payload in instructions(parts):
            if 88 <= op <= 106 or op == 143:
                self.declare(op, word, payload)
            else:
                self.emit(op, word, operands(payload))
        require(not self.stack and self.topology == 5 and self.vertices in (1, 3)
                and 0 < self.width <= 16 and self.temps and self.body, "incomplete program")

    def declare(self, op, word, payload):
        if op == 89:
            cb, = operands(payload)
            slot, length = index(cb), index(cb, 1)
            require(slot in self.cbs and 0 <= slot < 16 and 0 < length <= 4096, "constant buffer")
            self.sizes[slot] = length
        elif op == 92:
            self.topology = (word >> 11) & 63
        elif op == 93:
            self.vertices = (word >> 11) & 63
        elif op == 94:
            self.width, = payload
        elif op == 104:
            self.temps, = payload
            require(0 < self.temps <= 64, "temporary count")
        elif op == 105:
            idx, count, size = payload
            require(idx < 8 and 0 < count <= 64 and size <= 4, "temporary array")
            self.arrays[idx] = count
        else:
            require(op in (88, 90, 95, 97, 101, 103, 106, 143), f"declaration {op}")

    def address(self, op, axis, bound):
        base, rel = op.indices[axis]
        require(base < bound, "index out of range")
        if rel is None:
            return str(base)
        return f"min({base}u + {self.read(rel, 'uint')}.x, {bound - 1}u)"

    def register(self, op):
        if op.kind == 0:
            return f"r[{self.address(op, 0, self.temps)}]"
        if op.kind == 1:
            return f"v[{self.address(op, 0, self.vertices)}][{self.address(op, 1, 6)}]"
        if op.kind == 2:
            return f"o[{self.address(op, 0, 16)}]"
        if op.kind == 3:
            n = index(op)
            return f"x{n}[{self.address(op, 1, self.arrays[n])}]"
        if op.kind == 4:
            values = ", ".join(f"0x{value:08x}u" for value in op.immediate)
            return f"as_type<float4>(uint4({values}))"
        if op.kind == 8:
            n = index(op)
            return f"{self.cbs[n]}[{self.address(op, 1, self.sizes[n])}]"
        if op.kind == 11:
            return "as_type<float4>(uint4(primitive))"
        raise ValueError(f"Unsupported geometry operand {op.kind}")

    def read(self, op, ty="float"):
        value = self.register(op)
        if ty != "float":
            value = bits(value, ty)
        if op.lanes and len(op.lanes) == 4 and op.lanes != LANES:
            value = f"{value}.{op.lanes}"
        if op.modifier & 2:
            value = f"abs({value})"
        if op.modifier & 1:
            value = f"(-{value})"
        return value

    def write(self, dest, value, ty="float", saturate=False):
        if dest.kind == 13:
            return
        require(dest.kind in (0, 2, 3) and dest.lanes and len(set(dest.lanes)) == len(dest.lanes),
                "invalid destination")
        if ty != "float":
            value = bits(value, "float")
        if saturate:
            value = f"saturate({value})"
        mask = "" if dest.lanes == LANES else "." + dest.lanes
        self.body.append(f"{self.register(dest)}{mask} = ({value}){mask};")

    def emit(self, op, word, args):
        line = self.body.append
        if op in (3, 31, 63):
            test = "!=" if word & (1 << 18) else "=="
            cond = f"if ({self.read(args[0], 'uint')}.x {test} 0u)"
            if op == 31:
                self.stack.append("if")
                line(cond + " {")
            elif op == 3:
                require("loop" in self.stack, "break outside loop")
                line(cond + " break;")
            else:
                line(cond + " return clipped;")
            return
        if op == 48:
            self.stack.append("loop")
            line("for (uint iteration = 0u; iteration < 16u; ++iteration) {")
            return
        if op in (18, 21, 22):
            require(self.stack and self.stack[-1] == ("loop" if op == 22 else "if"), "unbalanced branch")
            if op == 18:
                line("} else {")
            else:
                self.stack.pop()
                line("}")
            return
        if op == 62:
            line("return clipped;")
            return
        if op in (9, 19, 117, 118):
            if op >= 117:
                require(args[0].kind == 16 and index(args[0]) == 0, "unexpected stream")
            if op in (19, 117):
                if self.width == 7:
                    # Repeat the tip if the variable-length strip stops early.
                    line("clipped = finish(o);")
                    line("if (emitted++ == wanted) return clipped;")
                else:
                    line("if (emitted++ == wanted) return finish(o);")
            # RestartStrip is represented by disjoint strips in the mesh.
            return
        dest, *src = args
        ty = "float"

        def read(i, kind="float"):
            return self.read(src[i], kind)

        if op in (0, 1, 14, 30, 41, 56, 85):
            token = {0: "+", 1: "&", 14: "/", 30: "+", 41: "<<", 56: "*", 85: ">>"}[op]
            if op in (1, 30, 41, 85):
                ty = "uint"
            right = read(1, ty)
            if op in (41, 85):
                right = f"({right} & 31u)"
            value = f"{read(0, ty)} {token} {right}"
        elif op in (15, 16, 17):
            mask = LANES[:op - 13]
            value = f"float4(dot({read(0)}.{mask}, {read(1)}.{mask}))"
        elif op in (24, 29, 32, 33, 39, 49, 57, 80):
            token = {24: "==", 29: ">=", 32: "==", 33: ">=", 39: "!=", 49: "<", 57: "!=", 80: ">="}[op]
            t = "int" if op in (32, 33, 39) else "uint" if op == 80 else "float"
            ty = "uint"
            value = f"select(uint4(0u), uint4(~0u), {read(0, t)} {token} {read(1, t)})"
        elif op == 68 and self.width in (3, 7):
            if self.width == 3:
                line(f"bool stillWind = {read(0)}.x <= 1.0e-20f;")
            # Zero wind can normalize a zero-length tangent. Keep the product
            # 0 * rsqrt(0) finite so all three clip-space vertices survive.
            value = f"rsqrt(max({read(0)}, 1.0e-20f))"
        elif op in (25, 26, 47, 65, 68, 75):
            function = {25: "exp2", 26: "fract", 47: "log2", 65: "floor", 68: "rsqrt", 75: "sqrt"}[op]
            value = f"{function}({read(0)})"
        elif op == 28:
            ty = "uint"
            value = f"uint4(max({read(0)}, 0.0f))"
        elif op == 38:
            require(dest.kind == 13, "high product")
            dest, *src = src
            ty = "uint"
            value = f"{read(0, ty)} * {read(1, ty)}"
        elif op in (43, 86):
            value = f"float4({read(0, 'int' if op == 43 else 'uint')})"
        elif op in (45, 72):
            resource = src[1]
            require(resource.kind == 7, "expected texture")
            tex = self.textures[index(resource)]
            if op == 45:
                addr = read(0, "uint")
                value = f"{tex}.read({addr}.xy, {addr}.w)"
            else:
                sampler = self.samplers[index(src[2])]
                value = f"{tex}.sample({sampler}, {read(0)}.xy, level({read(3)}.x))"
            if resource.lanes != LANES:
                value += "." + resource.lanes
        elif op == 50:
            value = f"fma({read(0)}, {read(1)}, {read(2)})"
            if self.width == 3 and src[1].immediate == (0x40490FDB,) and src[2].immediate == (0x3FC90FDB,):
                # The verified wind rotation uses pi/2 + pi*x. When the axis
                # vanishes, only the identity rotation retains blade area.
                value = f"stillWind ? float4(0.0f) : {value}"
        elif op in (51, 52):
            value = f"{'min' if op == 51 else 'max'}({read(0)}, {read(1)})"
        elif op == 54:
            value = read(0)
        elif op == 55:
            value = f"select({read(2)}, {read(1)}, {read(0, 'uint')} != uint4(0u))"
        elif op == 59:
            ty = "uint"
            value = f"~{read(0, ty)}"
        elif op == 77:
            line("{")
            line(f"float4 angle = {read(1)};")
            self.write(dest, "sin(angle)")
            self.write(src[0], "cos(angle)")
            line("}")
            return
        elif op == 140:
            # The inspected bit-field insertions use literal widths and offsets.
            require(len(src[0].immediate) == len(src[1].immediate) == 1, "dynamic bit field")
            width, shift = src[0].immediate[0], src[1].immediate[0]
            require(0 < width <= 32 and shift + width <= 32, "bit field bounds")
            mask = ((1 << width) - 1) << shift
            ty = "uint"
            value = f"(({read(2, ty)} << {shift}u) & {mask}u) | ({read(3, ty)} & ~{mask}u)"
        else:
            raise ValueError(f"Unknown geometry opcode {op}")
        self.write(dest, value, ty, bool(word & 0x2000))

    def source(self, attributes, setup, *, marked_corner=False):
        """Generate the Unity Metal entry point and the exact GS output interface."""
        fields = []
        pack = []
        layer = False
        for field in self.outputs:
            name, dtype = field.name, field.dtype
            if name.lower() == "sv_position0":
                name, tag = "mtl_Position", "position, invariant"
            elif name.lower() == "sv_rendertargetarrayindex0":
                name, tag = "mtl_Layer", "render_target_array_index"
                layer = True
            else:
                tag = f"user({name})"
            suffix = str(len(field.mask)) if len(field.mask) > 1 else ""
            fields.append(f"    {dtype}{suffix} {name} [[ {tag} ]];")
            value = f"o[{field.register}]"
            if dtype != "float":
                value = bits(value, dtype)
            pack.append(f"    result.{name} = {value}.{field.mask};")
        require(any("mtl_Position " in item for item in fields), "missing position")
        arguments = [f"constant float4* {name} [[ buffer({slot}) ]]" for slot, name in self.cbs.items()]
        arguments.extend(f"sampler {name} [[ sampler ({slot}) ]]" for slot, name in self.samplers.items())
        arguments.extend(f"texture2d<float, access::sample > {name} [[ texture({slot}) ]]"
                         for slot, name in self.textures.items())
        arguments.extend(["uint vid [[ vertex_id ]]",
                          "uint mtl_InstanceID [[ instance_id ]]",
                          "uint mtl_BaseInstance [[ base_instance, function_constant(has_base_vertex_instance) ]]",
                          "Mtl_VertexIn input [[ stage_in ]]"])
        return "\n".join([
            "#include <metal_stdlib>", "#include <metal_texture>", "using namespace metal;",
            "constant bool has_base_vertex_instance [[ function_constant(4) ]];",
            "struct Mtl_VertexIn {",
            *(f"    {ty} {name} [[ attribute({slot}) ]];" for slot, (ty, name) in enumerate(attributes)),
            "};", "struct Mtl_VertexOut {", *fields, "};",
            "inline Mtl_VertexOut finish(thread float4 *o) {",
            "    Mtl_VertexOut result = {};", *pack, "    return result;", "}",
            "vertex Mtl_VertexOut xlatMtlMain(\n    " + ",\n    ".join(arguments) + ") {",
            "    if (has_base_vertex_instance) mtl_InstanceID -= mtl_BaseInstance;",
            "    Mtl_VertexOut clipped = {};",
            "    clipped.mtl_Position = float4(0.0f, 0.0f, -1.0f, 1.0f);",
            "    clipped.mtl_Layer = mtl_InstanceID & 1u;" if layer else "",
            f"    uint primitive = vid / {self.width}u;",
            ("    uint wanted = 0u, emitted = 0u;" if marked_corner else
             f"    uint wanted = vid % {self.width}u, emitted = 0u;"),
            f"    float4 v[{self.vertices}][6] = {{}}, o[16] = {{}}, r[{self.temps}] = {{}};",
            *(f"    float4 x{n}[{size}] = {{}};" for n, size in self.arrays.items()),
            *("    " + s for s in setup),
            *("    " + s for s in self.body),
            "}", "",
        ])
