# SPDX-License-Identifier: AGPL-3.0-only
from copy import deepcopy
from hashlib import sha256
import json
import struct
import sys
from types import SimpleNamespace
import pytest

from bsmac_converter import effects, geometry, geometry_dxbc as dx, metal_validation as metal
from bsmac_converter.msl import repair_rounded_rect
from bsmac_converter.transaction import rollback


def test_desktop_effects_preserve_controls_and_backup(tmp_path, monkeypatch):
    from bsmac_converter import mod_installer
    raw = b"\xef\xbb\xbf[User]\r\nscale=1.5\r\n" + "\r\n".join(k + "=off" for k in effects.DESKTOP).encode()
    file = tmp_path / "settings.ini"
    file.write_bytes(raw)
    result = effects.pc_effects(file, tmp_path)
    assert not result["applied"] and file.read_bytes() == raw
    monkeypatch.setattr(mod_installer, "require_closed", lambda: (_ for _ in ()).throw(RuntimeError("open")))
    with pytest.raises(RuntimeError, match="open"):
        effects.pc_effects(file, tmp_path, True)
    assert file.read_bytes() == raw
    monkeypatch.setattr(mod_installer, "require_closed", lambda: None)
    deployed = effects.pc_effects(file, tmp_path, True)
    assert deployed["applied"] and set(deployed["changes"]) == effects.DESKTOP.keys()
    expected = raw.split(b"quality.", 1)[0] + "\r\n".join(f"{k}={v}" for k, v in effects.DESKTOP.items()).encode()
    assert file.read_bytes() == expected
    assert effects.pc_effects(file, tmp_path, True) == {"applied": False, "changes": {}}
    rollback(deployed["receipt"])
    assert file.read_bytes() == raw
    with pytest.raises(ValueError):
        effects.desktop_settings(raw + b"\r\nquality.depth_texture=false")
    with pytest.raises(ValueError):
        effects.desktop_settings(b"quality.bloom=game")
    with pytest.raises(ValueError):
        effects.pc_effects(tmp_path, tmp_path)


def test_keyword_permutation_and_manifest(tmp_path):
    vertices = [({"stereo", "skin"}, 1), (set(), 2)]
    fragments = [({"stereo", "lit"}, 3), ({"stereo"}, 4), (set(), 5)]
    assert list(metal.compatible_pairs(vertices, fragments)) == [(1, 3), (1, 4), (2, 5)]
    with pytest.raises(ValueError, match="fragment variant"):
        list(metal.compatible_pairs(vertices, fragments[:1]))
    with pytest.raises(ValueError, match="no matching vertex"):
        list(metal.compatible_pairs(vertices[:1], fragments))
    v, f = "a" * 64, "b" * 64
    report = metal.manifest({(v, f): "sample"}, tmp_path)
    assert json.loads(report.read_text()) == [{"label": "sample", "vertex": v, "fragment": f}]
    with pytest.raises(ValueError, match="key"):
        metal.manifest({("../test", f): "bad"}, tmp_path)
    with pytest.raises(ValueError, match="No complete"):
        metal.manifest({}, tmp_path)
    entry = {"m_GpuProgramType": 33, "m_KeywordIndices": [1], "m_LocalKeywordIndices": [1], "m_BlobIndex": 42}
    assert list(metal.metal_entries({"m_PlayerSubPrograms": [[entry]]}, 33)) == [
        ({("m_KeywordIndices", 1), ("m_LocalKeywordIndices", 1)}, 42)]
    assert not list(metal.metal_entries({"m_SubPrograms": [entry]}, 34))


def words(*numbers):
    return struct.pack(f"<{len(numbers)}I", *numbers)


def fake_stage():
    def sig(name):
        return words(1, 8, 32, 0, 0, 3, 0, 15) + name + b"\0"
    instructions = [
        92 | (5 << 11) | 1 << 24, 93 | (1 << 11) | 1 << 24,
        94 | 2 << 24, 3, 104 | 2 << 24, 2,
        54 | 5 << 24, 2 | (15 << 4) | (2 << 12) | (1 << 20), 0, (4 << 12) | 1, 0,
        19 | 1 << 24, 62 | 1 << 24,
    ]
    content = [(b"ISGN", sig(b"POSITION")), (b"OSGN", sig(b"SV_Position")),
               (b"SHDR", words(2 << 16, len(instructions) + 2, *instructions))]
    data, offsets = b"", []
    for key, blob in content:
        offsets.append(32 + 4 * len(content) + len(data))
        data += key + words(len(blob)) + blob
    return b"DXBC" + bytes(20) + words(32 + 4 * len(content) + len(data), len(content), *offsets) + data


def test_geometry_decoder_and_bounds():
    raw = fake_stage()
    stage = dx.Emitter(raw, {"binds": [], "textures": []})
    assert stage.width == 3 and stage.vertices == 1
    msl, channels = geometry.vertex_setup("blade3", 0, stage)
    assert "vid % 3u" in msl and "finish(o)" in msl and "mtl_Position" in msl
    assert struct.unpack_from("<II", channels) == (7, 3)
    with pytest.raises(ValueError, match="count"):
        geometry.vertex_setup("blade7", 0, stage)
    with pytest.raises(ValueError, match="count"):
        dx.chunks(raw[:-1])
    with pytest.raises(ValueError, match="ambiguous"):
        dx.signature({}, True)
    with pytest.raises(ValueError, match="length"):
        list(dx.instructions({b"SHDR": words(2 << 16, 3, 0)}))
    with pytest.raises(ValueError, match="Truncated"):
        dx.operands(((4 << 12) | 1,))
    with pytest.raises(ValueError, match="outside loop"):
        stage.emit(3, 0, [dx.Operand(4, (), "xyzw", 0, (1,))])
    with pytest.raises(ValueError, match="index out of range"):
        stage.read(dx.Operand(0, ((2, None),), "xyzw", 0))
    with pytest.raises(ValueError, match="opcode"):
        stage.emit(999, 0, [dx.Operand(0, ((0, None),), "xyzw", 0)])
    with pytest.raises(ValueError, match="resource name"):
        dx.Emitter(raw, {"binds": [("not a name", 1, 0, 0)], "textures": []})
    dest = dx.Operand(0, ((0, None),), "xy", 0)
    src = dx.Operand(0, ((1, None),), "yyyy", 3)
    stage.emit(68, 0x2000, [dest, src])
    assert "stillWind" in stage.body[-2] and "rsqrt(max(" in stage.body[-1]
    assert "saturate" in stage.body[-1] and "abs(" in stage.body[-1]


def test_fusion_requires_hash_and_preserves_ordinary_passes(monkeypatch):
    original = b"fixture"
    reader = SimpleNamespace(get_raw_data=lambda: original)
    shader = {"m_ParsedForm": {"m_Name": "Roystan/Grass"}}
    assert geometry.profile(reader, shader) is None
    monkeypatch.setitem(geometry.PROFILES, "Roystan/Grass", ("blade3", sha256(original).hexdigest()))
    assert geometry.profile(reader, shader) == "blade3"
    monkeypatch.setitem(sys.modules, "bsmac.shaders", SimpleNamespace(ushader=SimpleNamespace(METAL_VS=33, METAL_FS=34)))
    def slot(kind, fused):
        return {"m_SubPrograms": [] if kind is None else [
            {"m_GpuProgramType": kind, "m_ShaderRequirements": 4 if fused else 4 | geometry.REPLACED_FEATURES,
             "m_KeywordIndices": [3]}]}
    def sub(fused):
        p = {"m_State": {"depth": True}, "m_ProgramMask": 6 if fused else 14,
             "progVertex": slot(33 if fused else 1, fused), "progFragment": slot(34 if fused else 2, fused),
             "progGeometry": slot(None if fused else 3, fused), "progHull": slot(None, fused),
             "progDomain": slot(None, fused)}
        return {"m_Tags": {"tags": [("BsmacGeometry", "blade3")] if fused else []}, "m_Passes": [p]}
    source = {"m_ParsedForm": {"m_SubShaders": [sub(False)]}}
    output = {"m_ParsedForm": {"m_SubShaders": [sub(True), sub(False)]}}
    geometry.verify_fusion(source, output, "blade3")
    invalid = deepcopy(output)
    invalid["m_ParsedForm"]["m_SubShaders"][0]["m_Passes"][0]["progVertex"]["m_SubPrograms"][0]["m_KeywordIndices"] = []
    with pytest.raises(ValueError, match="keywords"):
        geometry.verify_fusion(source, invalid, "blade3")
    output["m_ParsedForm"]["m_SubShaders"][1]["m_Passes"][0]["m_State"] = {}
    with pytest.raises(ValueError, match="metadata"):
        geometry.verify_fusion(source, output, "blade3")


def test_only_readability_may_change(monkeypatch):
    raw = bytes([0, 42, 0])
    mesh = SimpleNamespace(type=SimpleNamespace(name="Mesh"), get_raw_data=lambda: raw,
                           read_typetree=lambda: {"m_IsReadable": False})
    monkeypatch.setitem(geometry.READABLE, "blade3", {sha256(raw).hexdigest()})
    assert geometry.readable_bytes(mesh, {"blade7"}) is None
    mesh.save_typetree = lambda tree: setattr(mesh, "data", bytes([tree["m_IsReadable"], 42, 0]))
    assert geometry.readable_bytes(mesh, {"blade3"}) == bytes([1, 42, 0])
    mesh.save_typetree = lambda tree: setattr(mesh, "data", bytes([1, 42, 1]))
    with pytest.raises(ValueError, match="mesh data"):
        geometry.readable_bytes(mesh, {"blade3"})


def test_round_rect_scalar_stride_and_tail():
    names = ("_CornerRadiuses", "_BorderWidths", "_Rect")
    fields = [(name, 0, 1, 1, 0, 4, offset) for name, offset in zip(names, (128, 192, 256))]
    fields.append(("_SmoothCorners", 2, 1, 1, 0, 0, 308))
    buffers = [("$Globals", 320, fields, [])]
    source = "struct FGlobals_Type {\n" + "\n".join(
        f"float {name}[4]; float hlslccPadArr{name}[12];" for name in names
    ) + " int _SmoothCorners; };\nfloat v=FGlobals._Rect[3]+FGlobals._BorderWidths[i];"
    fixed = repair_rounded_rect(source, buffers)
    assert "_Rect[13]" in fixed and "_Rect[4 * (3)]" in fixed and "_BorderWidths[4 * (i)]" in fixed
    assert repair_rounded_rect(fixed, buffers) == fixed
    assert repair_rounded_rect(source, []) == source
    with pytest.raises(ValueError, match="index"):
        repair_rounded_rect(source.replace("[i]", "[5]"), buffers)
