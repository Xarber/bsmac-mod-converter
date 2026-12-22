# SPDX-License-Identifier: AGPL-3.0-only
"""Targeted repairs for known HLSLcc Metal output."""
import re


_UNSIGNED_LITERAL_OFFSET = re.compile(
    r"(\bu_xlatu\d+\.[xyzw]{2}\s*\+\s*)ivec2"
    r"(\(\s*\d+\s*,\s*\d+\s*\))"
)


def repair_unsigned_offsets(source):
    """Repair unsigned swizzle offsets while preserving signed expressions."""
    return _UNSIGNED_LITERAL_OFFSET.sub(r"\g<1>uint2\g<2>", source)


def repair_rounded_rect(source, buffers):
    """Match the inspected 320-byte Unity GUI layout, including its reused tail."""
    names = ("_CornerRadiuses", "_BorderWidths", "_Rect")
    expected = [(name, 0, 1, 1, 0, 4, offset) for name, offset in zip(names, (128, 192, 256))]
    expected.append(("_SmoothCorners", 2, 1, 1, 0, 0, 308))
    if not any(name == "$Globals" and size == 320 and list(members[-4:]) == expected
               for name, size, members, _ in buffers):
        return source
    pattern = r"\s+".join(
        rf"float\s+{name}\[4\];\s+float\s+hlslccPadArr{name}\[12\];" for name in names
    ) + r"(?=\s+int\s+_SmoothCorners;)"
    block = re.search(r"\bstruct\s+FGlobals_Type\s*\{[^}]*\}", source)
    if not block or not re.search(pattern, block[0]):
        return source
    # D3D scalars occupy a register each. _Rect[3] begins at byte 304
    # and the very next scalar is _SmoothCorners at byte 308.
    declared = "float _CornerRadiuses[16];\n    float _BorderWidths[16];\n    float _Rect[13];"
    result = source[:block.start()] + re.sub(pattern, declared, block[0]) + source[block.end():]
    for name in names:
        access = r"(\bFGlobals\." + name + r")\[([a-zA-Z_]\w*|[0-3])\]"
        result = re.sub(access, r"\1[4 * (\2)]", result)
        if re.search(r"\bFGlobals\." + name + r"\[(?!4 \* \()", result):
            raise ValueError("Unexpected rounded-rectangle index")
    return result
