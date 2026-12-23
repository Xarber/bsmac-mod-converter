# SPDX-License-Identifier: AGPL-3.0-only
from copy import deepcopy
import struct

import pytest

from bsmac_converter.material_layout import encoded_string, isolate_vectors, material_vectors


def field(name, dim, offset):
    return name, 0, 1, dim, 0, 0, offset


def block(size, rows):
    return b"head" + b"\x08\0\0\0$Globals" + struct.pack("<ii", size, len(rows)) + b"".join(
        encoded_string(key) + struct.pack("<6i", *meta) for key, *meta in rows
    ) + b"trailing texture, sampler and buffer records"


def relocate(rows, keys, size=48):
    raw = block(size, rows)
    return isolate_vectors(raw, [("$Globals", size, rows, [])], keys)


def pass_data(rows):
    names = [("$Globals", 12)] + [(row[0], i) for i, row in enumerate(rows)]
    fields = [{"m_NameIndex": i, "m_Dim": dim, "m_Index": offset, "m_Type": 0, "m_ArraySize": 0}
              for i, (_, _, _, dim, _, _, offset) in enumerate(rows)]
    return {"m_ConstantBuffers": [{"m_NameIndex": 12, "m_Size": 48, "m_VectorParams": fields}]}, names


def simulate_write(program, vectors_last):
    cb, = program["m_ConstantBuffers"]
    data = bytearray(cb["m_Size"])
    # The player can set the whole RGBA / XYZW value, regardless of shader read width.
    values = [(0.1, 0.3, 0.8, 1), (0,), (172,), (9, 8, 7, 0), (0.25,)]
    for p in sorted(cb["m_VectorParams"], key=lambda f: (f["m_Dim"] > 1) == vectors_last):
        v = values[p["m_NameIndex"]]
        struct.pack_into("<" + "f" * len(v), data, p["m_Index"], *v)
    return data


def test_color_and_vector_writes_do_not_overwrite_scalars():
    props = [{"m_Type": t, "m_Name": key}
             for t, key in enumerate(["_Tint", "_Origin", "_Power", "_Radius", "_Map"])]
    keys = material_vectors({"m_PropInfo": {"m_Props": props}})
    assert keys == {"_Tint", "_Origin"}
    rows = [field("_Tint", 3, 0), field("_Power", 1, 12), field("_Radius", 1, 16),
            field("_Origin", 3, 20), field("_Strength", 1, 32)]
    original, indices = pass_data(rows)
    assert simulate_write(original, False) != simulate_write(original, True)
    new_raw, layout = relocate(rows, keys)
    expected = [rows[1], rows[2], rows[4], field("_Tint", 4, 48), field("_Origin", 4, 64)]
    assert new_raw == block(80, expected)
    converted = deepcopy(original)
    layout.update_table(converted, indices)
    assert converted["m_ConstantBuffers"][0]["m_Size"] == 80
    result = simulate_write(converted, True)
    assert result == simulate_write(converted, False)
    assert struct.unpack_from("<ff", result, 12) == (0, 172)
    assert struct.unpack_from("<f", result, 32) == (0.25,)
    assert struct.unpack_from("<4f", result, 64) == (9, 8, 7, 0)
    assert original == pass_data(rows)[0]
    assert relocate(expected, keys, 80) == (new_raw, None)


@pytest.mark.parametrize("vertex", [True, False])
def test_narrow_reads_keep_their_types_and_neighbors(vertex):
    rows = [field("_Pan", 2, 0), field("_Speed", 1, 8), field("_Map", 3, 16), field("_Bias", 1, 28)]
    _, layout = relocate(rows, {"_Pan", "_Map"})
    prefix = "VGlobals" if vertex else "FGlobals"
    src = (f"struct {prefix}_Type {{\n    float2 _Pan;\n    float _Speed;\n    float hlslccPad_12;\n"
           "    packed_float3 _Map;\n    float _Bias;\n    float4 hlslccPad_32;\n};\n"
           f"x = {prefix}._Pan + {prefix}._Map.xy; z = other._Map.x + {prefix}._MapScale;")
    updated = layout.update_source(src, vertex)
    assert f"x = ({prefix}._Pan.xy) + ({prefix}._Map.xyz).xy;" in updated
    assert f"z = other._Map.x + {prefix}._MapScale;" in updated
    assert "float2 hlslccPad_0;" in updated and "packed_float3 hlslccPad_16;" in updated
    assert "float4 _Pan;\n    float4 _Map;\n};" in updated
    for bad in [src + src, src.replace("float2 _Pan", "half2 _Pan"), src.replace("_Speed", "hlslccPad_0")]:
        with pytest.raises(ValueError):
            layout.update_source(bad, vertex)


def test_preserves_unrelated_and_already_safe_layouts():
    rows = [field("_Safe", 3, 0), field("_Other", 2, 16), field("_Switch", 1, 24),
            ("_Flags", 2, 1, 2, 0, 0, 32), field("_Count", 1, 40)]
    assert material_vectors({}) == set()
    assert relocate(rows, {"_Safe", "_Flags"}) == (block(48, rows), None)
    others = [("UnityPerCamera", 48, rows, []), ("$Globals", 48, rows, ["nested"])]
    assert isolate_vectors(b"original", others, {"_Other"}) == (b"original", None)


def test_inconsistent_or_unrepresentable_records_fail_closed():
    rows = [field("_A", 3, 0), field("_B", 1, 12)]
    _, layout = relocate(rows, {"_A"})
    for malformed in [[field("_A", 3, 4), rows[1]], rows + [field("_A", 1, 20)]]:
        with pytest.raises(ValueError):
            relocate(malformed, {"_A"})
    for size in (65536, 47):
        with pytest.raises(ValueError):
            relocate(rows, {"_A"}, size)
    with pytest.raises(ValueError, match="bytes"):
        isolate_vectors(b"invalid", [("$Globals", 48, rows, [])], {"_A"})
    for bad_rows in [rows[1:], [field("_A", 2, 0), rows[1]]]:
        with pytest.raises(ValueError):
            layout.update_table(*pass_data(bad_rows))
    with pytest.raises(ValueError, match="size"):
        layout.update_table({"m_ConstantBuffers": []}, [])
