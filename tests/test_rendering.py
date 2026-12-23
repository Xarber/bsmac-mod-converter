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
    with pytest.raises(ValueError, match="dimension layout"):
        geometry.vertex_setup("blade3", 0, stage)
    stage.globals = {"_BladeHeight": 80, "_BladeHeightRandom": 84, "_BladeWidth": 88, "_BladeWidthRandom": 92}
    stage.body += ["o[1] = VGlobals[5].xxxx + VGlobals[6].xxxx;"]
    msl, channels = geometry.vertex_setup("blade3", 0, stage)
    assert "vid % 3u" not in msl and "finish(o)" in msl and "mtl_Position" in msl
    assert struct.unpack_from("<II", channels) == (55, 5)
    assert "input.TEXCOORD0.x != -3.0f" in msl and "wanted = uint(input.TEXCOORD0.y)" in msl
    assert "input.TEXCOORD1.xxxx" in msl and "VGlobals[5].xxxx" not in msl
    assert "firstInstance" not in msl
    stage.cbs[2] = "UnityInstancing_PerDraw0"
    stage.globals = {name: offset + 16 for name, offset in stage.globals.items()}
    instanced, _ = geometry.vertex_setup("blade3", 0, stage)
    assert "firstInstance >= 2u" in instanced and "VGlobals[5].xxxx" in instanced
    assert "VGlobals[6].xxxx" not in instanced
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


def test_streamed_data_verification():
    from bsmac_converter.pipeline import _verify_streams

    def bundle(payload):
        return SimpleNamespace(file=SimpleNamespace(files=payload))

    for stream in ("map.resS", "audio.resource"):
        raw = bundle({"CAB": object(), stream: SimpleNamespace(bytes=b"vertices")})
        _verify_streams(raw, bundle({"CAB": object(), stream: SimpleNamespace(bytes=b"vertices")}))
        with pytest.raises(ValueError, match="resource"):
            _verify_streams(raw, bundle({"CAB": object(), stream: SimpleNamespace(bytes=b"v")}))
        with pytest.raises(ValueError, match="identities"):
            _verify_streams(raw, bundle({"CAB": object()}))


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


def test_checked_geometry_packets_and_crash_boundary(tmp_path):
    from pathlib import Path
    from bsmac_converter import mesh_inputs as inputs
    from bsmac_converter.pipeline import convert_locked
    from bsmac_converter.index import sha256 as digest

    v = SimpleNamespace(x=0.0, y=0.0, z=0.0)
    part = SimpleNamespace(indexCount=3, topology=0, firstByte=0, baseVertex=0)
    obj = SimpleNamespace(m_Name="Plane", m_LocalAABB=SimpleNamespace(m_Center=v, m_Extent=v),
                          m_SubMeshes=[part])
    mesh = SimpleNamespace(m_Vertices=[(0, 0, 0), (1, 0, 0), (0, 1, 0)], m_Use16BitIndices=True,
                           m_IndexBuffer=[0, 1, 2], m_Normals=[], m_Tangents=[], m_UV0=[])
    key, record = inputs.encode_record("blade3", obj, mesh)
    assert key == ("blade3", b"Plane") and record.endswith(struct.pack("<4I", 3, 0, 1, 2))
    mesh.m_IndexBuffer[2] = 3
    with pytest.raises(ValueError, match="topology"):
        inputs.encode_record("blade3", obj, mesh)
    mesh.m_IndexBuffer[:] = [0, 0, 0]
    part.topology = 5
    mesh.m_Vertices[:] = [(0, 0, 0)]
    _, point = inputs.encode_record("quad4", obj, mesh)
    assert point.endswith(struct.pack("<I", 3))
    mesh.m_IndexBuffer[1] = 1
    with pytest.raises(ValueError, match="particle"):
        inputs.encode_record("quad4", obj, mesh)
    mesh.m_Vertices[0] = (float("nan"), 0, 0)
    with pytest.raises(ValueError, match="component"):
        inputs.encode_record("quad4", obj, mesh)
    source = tmp_path / "bundleWindows2021.vivify"
    source.write_bytes(b"fixture")
    out = tmp_path / "Converted" / "asset.bundle"
    out.parent.mkdir()
    out.write_bytes(b"reopened")
    packet = out.with_name(inputs.FILENAME)
    payload = b"BSMG" + struct.pack("<II", 1, 1) + record
    info = {"sourceSha256": digest(source), "outputSha256": digest(out), "cacheKey": "fixture",
            "geometryProfiles": ["blade3"], "geometryInputSha256": sha256(payload).hexdigest(),
            "linkedMetalPipelines": 1}
    (tmp_path / "receipt.json").write_text(json.dumps(info))

    def reopen():
        return convert_locked(source, tmp_path, tmp_path, "fixture", digest(source), False, 1)

    with pytest.raises(ValueError, match="inputs"):
        reopen()
    packet.write_bytes(payload)
    assert reopen() == out
    packet.write_bytes(payload + b"bad")
    with pytest.raises(ValueError, match="digest"):
        reopen()
    if sys.platform != "win32":
        from bsmac_converter.engine import _current_inputs
        with pytest.raises(ValueError, match="digest"):
            _current_inputs(out, digest(out))
        del info["geometryInputSha256"]
        (tmp_path / "receipt.json").write_text(json.dumps(info))
        assert not _current_inputs(out, digest(out))

    runtime = Path(__file__).parents[1] / "implementation/tools/VivifyMetalBridge/GeometryPreparation.cs"
    body = runtime.read_text() + runtime.with_name("GeometryExpansion.cs").read_text()
    for member in ("GetTriangles(", "GetIndices(", "source.vertices", "original.vertices", ".isReadable",
                   "GetVertices(", "GetNormals(", "GetUVs(", "GetTangents(", "GetIndexBuffer("):
        assert member not in body
    assert "BsmacMeshSHA256" in body and "GeometryInputs.Read" in body


def test_guarded_map_programs(monkeypatch):
    from bsmac_converter import map_repairs as fixes

    dot = "u_xlat3.x = log2(u_xlat3.x); u_xlat3.x = u_xlat3.x * 50.0;"
    note = dot + " u_xlat2.x = u_xlat2.x / u_xlat4;"
    assert fixes.repair_math(note, b"other") == note
    monkeypatch.setitem(fixes.PROGRAMS, sha256(b"test").hexdigest(), fixes._note)
    safe = fixes.repair_math(note, b"test")
    assert "log2(clamp(u_xlat3.x, " in safe and " / max(u_xlat4," in safe
    for changed in (note + note, dot, note.replace("50.0", "51.0")):
        with pytest.raises(ValueError):
            fixes.repair_math(changed, b"test")
    curve = "u_xlat2.x = rsqrt(u_xlat2.x); u_xlat2.x = float(1.0) / u_xlat2.x;"
    assert fixes._veins(curve) == "u_xlat2.x = sqrt(max(u_xlat2.x, 0.0f));"
    shaded = fixes._mountains("rsqrt(u_xlat1.x); log2(u_xlat2.x); u_xlat2.x = u_xlat2.x * FGlobals._ShadowHarshness; "
                              "output.SV_Target0.w = 0.0;")
    assert "pow(max(output.SV_Target0.xyz, 0.0f)" in shaded and shaded.endswith("output.SV_Target0.w = 0.0;")
    assert "rsqrt(max(u_xlat1.x," in shaded and "log2(clamp(u_xlat2.x," in shaded
    edge = ("u_xlati7 = 0 - FGlobals._BlurSteps; FGlobals._BlurSteps + FGlobals._BlurSteps;"
            "float(u_xlatu4); u_xlat2.xyz = u_xlat5.xyz / denom;")
    bounded = fixes._edge(edge)
    assert "float(max(u_xlatu4, 1u))" in bounded and bounded.count("FGlobals._BlurSteps") == 1
    assert "as_type<float>(bsmacRaw)" in bounded and "bsmacRaw > 64" in bounded
    with pytest.raises(ValueError):
        fixes._edge(edge + "FGlobals._BlurSteps")
    panel = fixes._panel("Mtl_FragmentOut output;")
    assert "_Opacity < 0.1f" in panel and "float4(0.0f)" in panel


def test_upgrade_matches_exact_map_keys_before_preparation(tmp_path):
    import runpy
    from pathlib import Path

    script = Path(__file__).resolve().parents[1] / "scripts" / "upgrade-metal.py"
    select = runpy.run_path(str(script))["refresh_selection"]
    files = [tmp_path / name / "bundleWindows2021.vivify" for name in ("abc (one)", "abcd (two)", "bcd")]
    assert select(files, None) == set(files)
    assert select(files, ["ABC", "bcd"]) == {files[0], files[2]}
    assert select(files, ["abcd", "ABCD"]) == {files[1]}
    for missing in ("", "bc", "ab", "../abc"):
        with pytest.raises(ValueError):
            select(files, [missing])
    with pytest.raises(ValueError):
        select(files + [tmp_path / "AbC (other)" / "bundleWindows2021.vivify"], ["abc"])


def test_dark_sky_and_two_pass_blur():
    from bsmac_converter import map_repairs as fixes

    vertex = "output.mtl_Position = projected; return output;"
    assert fixes.repair_math(vertex, b"unrelated") == vertex
    shell = fixes._backdrop(vertex)
    assert "dot(u_xlat0.xyz, u_xlat0.xyz)" in shell and "max(output.mtl_Position.z, 0.0f)" in shell
    assert "1.0e-7f * output.mtl_Position.w" in fixes._sky(vertex)
    mirrors = fixes._mirrors("n = float(FGlobals._Mirrors);")
    assert "floor(as_type<float>(FGlobals._Mirrors))" in mirrors and "clamp(FGlobals._Mirrors" in mirrors
    drop = ("u_xlati7 = 0 - FGlobals._BlurSteps; offset = float(FGlobals._BlurSteps); "
            "FGlobals._BlurSteps < i; n = FGlobals._BlurSteps << 0x1;")
    bounded = fixes._drop(drop)
    assert "float(max(bsmacSteps, 1))" in bounded and "n = bsmacSteps << 0x1;" in bounded
    for repair, changed in [(fixes._backdrop, vertex * 2), (fixes._sky, ""), (fixes._mirrors, ""),
                            (fixes._drop, drop.replace("float(", "half(")), (fixes._drop, drop + drop)]:
        with pytest.raises(ValueError):
            repair(changed)


def test_catalog_alias_only_for_known_input_and_exact_output(monkeypatch):
    from bsmac_converter import map_repairs as fixes

    data = {"m_Container": [(fixes.DEBRIS, 4)]}
    encoded = lambda obj: json.dumps(obj).encode()
    original = encoded(data)
    updated = encoded({"m_Container": [(fixes.ALIAS, 4), (fixes.DEBRIS, 4)]})
    reader = SimpleNamespace(get_raw_data=lambda: original, read_typetree=lambda: data, save_typetree=encoded)
    fixes.alias_debris(reader)
    assert encoded(data) == original and fixes.verify_catalog(original, original)
    assert not fixes.verify_catalog(original, updated)
    monkeypatch.setattr(fixes, "ORIGINAL", sha256(original).hexdigest())
    monkeypatch.setattr(fixes, "ALIASED", sha256(updated).hexdigest())
    fixes.alias_debris(reader)
    assert encoded(data) == updated and fixes.verify_catalog(original, updated)
    assert not fixes.verify_catalog(original, original)
    with pytest.raises(ValueError, match="catalog"):
        fixes.alias_debris(reader)
    data["m_Container"] = [(fixes.DEBRIS, 7)]
    with pytest.raises(ValueError, match="serialized"):
        fixes.alias_debris(reader)


@pytest.mark.skipif(sys.platform == "win32", reason="macOS application storage uses POSIX locking")
def test_store_retains_verified_geometry(tmp_path, monkeypatch):
    import runpy
    from pathlib import Path
    from bsmac_converter import crc, index, mod_installer

    app = tmp_path / "Test.app"
    (app / "Contents/Resources").mkdir(parents=True)
    source = tmp_path / "maps/Converted/asset.bundle"
    source.parent.mkdir(parents=True)
    source.write_bytes(b"synthetic bundle")
    packet = source.parent / "geometry.bin"
    packet.write_bytes(b"BSMG" + bytes(12))
    monkeypatch.setattr(crc, "bundle_crc", lambda _: 220)
    monkeypatch.setattr(mod_installer, "require_closed", lambda: None)
    signs = []
    monkeypatch.setattr(mod_installer, "sign", signs.append)
    key = "a" * 64, 150
    row = index.derivative_row(key, source)
    table = tmp_path / "maps.tsv"
    index.publish_rows(table, [row])
    original = table.read_bytes()
    receipt = source.parent.parent / "receipt.json"
    info = {"schemaVersion": 3, "compatibility": "translated", "sourceSha256": key[0],
            "outputSha256": row[3], "geometryProfiles": ["blade3"], "linkedMetalPipelines": 1,
            "geometryInputSha256": index.sha256(packet)}
    receipt.write_text(json.dumps(info))
    script = Path(__file__).parents[1] / "scripts/store-registered-bundles.py"
    monkeypatch.setattr(sys, "argv", [str(script), str(app), str(table)])
    runpy.run_path(str(script))
    stored = Path(index.read_index(table)[key][4])
    assert stored.is_relative_to(app) and stored.name == "asset.bundle"
    assert (stored.parent.parent / "receipt.json").read_bytes() == receipt.read_bytes()
    copied = stored.parent / packet.name
    assert copied.read_bytes() == packet.read_bytes()
    assert next(tmp_path.glob("*.previous.tsv")).read_bytes() == original
    runpy.run_path(str(script))
    assert signs == [app, app]
    prior = table.read_bytes()
    copied.write_bytes(b"altered" + bytes(24))
    with pytest.raises(ValueError, match="digest"):
        runpy.run_path(str(script))
    assert table.read_bytes() == prior and len(signs) == 2
