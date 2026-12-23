# SPDX-License-Identifier: AGPL-3.0-only
"""Separate four-component material writes from packed D3D constants on Metal."""
from dataclasses import dataclass
import re
import struct


def encoded_string(name):
    raw = name.encode()
    return struct.pack("<I", len(raw)) + raw + bytes(-len(raw) % 4)


def _records(size, members):
    return (encoded_string("$Globals") + struct.pack("<ii", size, len(members))
            + b"".join(encoded_string(name) + struct.pack("<6i", *meta) for name, *meta in members))


def material_vectors(form):
    return {p["m_Name"] for p in form.get("m_PropInfo", {}).get("m_Props", [])
            if p["m_Type"] in (0, 1)}  # ShaderLab Color and Vector


@dataclass(frozen=True)
class MaterialLayout:
    size: int
    # (name, original dimension, original byte offset, Metal byte offset)
    slots: tuple[tuple[str, int, int, int], ...]

    @property
    def metal_size(self):
        return self.size + 16 * len(self.slots)

    def update_source(self, source, vertex):
        prefix = "VGlobals" if vertex else "FGlobals"
        blocks = list(re.finditer(r"\bstruct\s+" + prefix + r"_Type\s*\{([^}]*)\}", source))
        if len(blocks) != 1:
            raise ValueError(f"Expected one {prefix} declaration")
        block, = blocks
        body = block[1]
        additions = []
        for name, dim, offset, _ in self.slots:
            # Leave a same-type hole so every unrelated byte address stays fixed.
            pad = f"hlslccPad_{offset}"
            pattern = rf"\b((?:packed_)?float{dim}\s+){re.escape(name)}(?=\s*;)"
            if re.search(rf"\b{pad}\b", body) or len(re.findall(pattern, body)) != 1:
                raise ValueError(f"Unexpected Metal declaration for {name}")
            body = re.sub(pattern, rf"\g<1>{pad}", body)
            additions.append(f"    float4 {name};\n")
        source = source[:block.start(1)] + body.rstrip() + "\n" + "".join(additions) + source[block.end(1):]
        # Preserve the HLSL expression type, including bare vector arithmetic.
        swizzles = {name: "xyzw"[:dim] for name, dim, _, _ in self.slots}
        def narrow(match):
            swizzle = swizzles.get(match[1])
            return f"({match[0]}.{swizzle})" if swizzle else match[0]
        return re.sub(r"\b" + prefix + r"\s*\.\s*(\w+)", narrow, source)

    def update_table(self, program, indices):
        """Apply the same byte addresses to a new Metal pass, never its D3D sibling."""
        names = {i: name for name, i in indices}
        buffers = [cb for cb in program["m_ConstantBuffers"] if names[cb["m_NameIndex"]] == "$Globals"]
        if len(buffers) != 1 or buffers[0]["m_Size"] != self.size:
            raise ValueError("Material buffer size mismatch")
        cb, = buffers
        pending = {name: (dim, offset, dest) for name, dim, offset, dest in self.slots}
        for field in cb["m_VectorParams"]:
            name = names[field["m_NameIndex"]]
            if name in pending:
                dim, offset, dest = pending.pop(name)
                if (field["m_Dim"], field["m_Index"], field["m_Type"], field["m_ArraySize"]) != (dim, offset, 0, 0):
                    raise ValueError(f"Material field mismatch for {name}")
                field.update(m_Index=dest, m_Dim=4)
        if pending:
            raise ValueError("Missing material fields in Metal pass")
        cb["m_VectorParams"].sort(key=lambda field: field["m_Index"])
        cb["m_Size"] = self.metal_size


def isolate_vectors(raw, buffers, properties):
    """Update only vulnerable float2/3 material fields in flat legacy globals."""
    for name, size, members, structs in buffers:
        if name != "$Globals" or structs:
            continue
        ordered = sorted(members, key=lambda row: row[-1])
        moves = []
        for i, (key, kind, rows, dim, matrix, array, offset) in enumerate(ordered):
            if key not in properties or dim not in (2, 3) or (kind, rows, matrix, array) != (0, 1, 0, 0):
                continue
            end = ordered[i + 1][-1] if i + 1 < len(ordered) else size
            if offset % 16 == 0 and offset + 16 <= end:
                continue
            if not re.fullmatch(r"[A-Za-z_]\w*", key) or offset < 0 or offset + 4 * dim > end:
                raise ValueError("Invalid packed material field")
            moves.append((key, dim, offset, size + 16 * len(moves)))
        if not moves:
            continue
        layout = MaterialLayout(size, tuple(moves))
        moved = {key for key, *_ in moves}
        if (size % 16 or layout.metal_size > 65536 or len({row[0] for row in members}) != len(members)
                or len([cb for cb in buffers if cb[0] == name]) != 1):
            raise ValueError("Unsupported or ambiguous material buffer")
        updated = [row for row in members if row[0] not in moved]
        updated.extend((key, 0, 1, 4, 0, 0, dest) for key, _, _, dest in moves)
        before = _records(size, members)
        if raw.count(before) != 1:
            raise ValueError("Material parameter bytes disagree with reflection")
        return raw.replace(before, _records(layout.metal_size, updated), 1), layout
    return raw, None
