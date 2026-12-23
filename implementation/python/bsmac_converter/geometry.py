# SPDX-License-Identifier: AGPL-3.0-only
"""Unity stage fusion for geometry programs with verified input/strip layouts.

A new Metal-only subshader precedes the original. The serialized D3D
subshaders, bytecode, keywords and material property names remain available.
"""
from __future__ import annotations

from copy import deepcopy
from hashlib import sha256
import struct

from .geometry_dxbc import Emitter, require

# Hashes of the whole unmodified serialized Shader, including VS, GS, HS, DS,
# render states, layouts and uniforms. A name match alone is insufficient.
PROFILES = {
    "Roystan/Grass": ("blade3", "e051385391e1f7b4d3f9aa82d35fd5e2c4b4a58ab5c08bc40f19954179b0344f"),
    "Bytesized/Grass": ("blade7", "67368f9597be768b7ad9d6c92614addc6f4caee1f8acb24126756d386ccee55e"),
    "AreaLit/LightMesh": ("light8", "a070189ff9c60bc7619a2eebcd59c5df869e2be59fb5bfec22444adb234e93d8"),
    "AshleyScarlet/ParticleScreen/Visualizer": ("quad4", "09323dd727087b25ac029bb05d6fcebd97f9f772a458b5dd7dc717ba3171ec8a"),
    "Vilar/GeometryDissolve": ("cut12", "eab445abb587238b827b61866640b6410fef3735d638750da308655e77122322"),
    "Vilar/GeometryDissolveOutline": ("outline12", "cd6ad914ab5eeb27d3b39f729479f184c8f84619a5d61c20ce8433ab1f3c8e7e"),
}
WIDTH = {"blade3": 3, "blade7": 7, "light8": 8, "quad4": 4, "cut12": 12, "outline12": 12}
REPLACED_FEATURES = (1 << 12) | (1 << 16) | (1 << 17)  # Unity ShaderRequirements


def profile(obj, shader):
    record = PROFILES.get(shader["m_ParsedForm"]["m_Name"])
    if record and sha256(obj.get_raw_data()).hexdigest() == record[1]:
        return record[0]
    return None


def vertex_setup(kind, pass_index, program):
    """Match the inspected vertex/domain outputs, including packed semantics."""
    require(program.width == WIDTH[kind], "unexpected output count")
    inputs = [("float4", "POSITION0")]
    channels = [0]
    lines = []
    if kind == "quad4":
        lines += ["v[0][0] = input.POSITION0;",
                  "v[0][1].y = as_type<float>(mtl_InstanceID & 1u);"]
    elif kind in ("blade3", "blade7"):
        # No source grass domain consumes UV0. Mark the prepared roots
        # with (-width, corner) so a missed prefab never draws an original
        # terrain triangle as three unrelated, animated blade vertices.
        inputs += [("float3", "NORMAL0"), ("float4", "TANGENT0"), ("float2", "TEXCOORD0")]
        channels += [1, 2, 4]
        if kind == "blade3":
            # Use the corner stored with the root. Base vertex offsets and
            # reordered indices must not turn a single corner into a clip ray.
            inputs.append(("float4", "TEXCOORD1"))
            channels.append(5)
            lines += ["if (input.TEXCOORD0.x != -3.0f || !(input.TEXCOORD0.y >= 0.0f && "
                      "input.TEXCOORD0.y <= 2.0f && floor(input.TEXCOORD0.y) == input.TEXCOORD0.y)) return clipped;",
                      "wanted = uint(input.TEXCOORD0.y);"]
            if "UnityInstancing_PerDraw0" in program.cbs.values():
                # Even if the host requests instancing, never clamp four
                # columns onto the last translation in the two-entry buffer.
                eye = any(f.name.lower() == "sv_rendertargetarrayindex0" for f in program.outputs)
                instance = "(mtl_InstanceID >> 1u)" if eye else "mtl_InstanceID"
                lines += ["uint firstInstance = as_type<uint>(UnityDrawCallInfo[0].x);",
                          f"if (firstInstance >= 2u || {instance} >= 2u - firstInstance) return clipped;"]
        else:
            lines += [f"if (any(input.TEXCOORD0 != float2(-{program.width}.0f, float(wanted)))) return clipped;"]
        lines += ["v[0][0] = input.POSITION0;", "v[0][1].xyz = input.NORMAL0;",
                  "v[0][2] = input.TANGENT0;", "v[0][3].x = as_type<float>(mtl_InstanceID);"]
    else:
        require(program.vertices == 3, "expected triangle")
        inputs += [("float3", "NORMAL0"), ("float4", "TANGENT0"), ("float2", "TEXCOORD0")]
        channels += [1, 2, 4]
        inputs += [("float4", f"TEXCOORD{i}") for i in range(1, 7)]
        channels += list(range(5, 11))
        # Two extra corners are stored in six float4 UV attributes. The
        # first corner is rotated for the ordinary forward light mesh pass.
        lines += ["float3 P[3], N[3]; float4 T[3]; float2 UV[3];",
                  "P[0] = input.POSITION0.xyz; N[0] = input.NORMAL0;",
                  "T[0] = input.TANGENT0; UV[0] = input.TEXCOORD0;"]
        for i, j in ((1, 1), (2, 4)):
            lines += [f"P[{i}] = input.TEXCOORD{j}.xyz;",
                      f"N[{i}] = float3(input.TEXCOORD{j}.w, input.TEXCOORD{j+1}.xy);",
                      f"T[{i}] = float4(input.TEXCOORD{j+1}.zw, input.TEXCOORD{j+2}.xy);",
                      f"UV[{i}] = input.TEXCOORD{j+2}.zw;"]
        if kind == "light8":
            if "UnityInstancing_PerDraw0" in program.cbs.values():
                slot = next(n for n, name in program.cbs.items() if name == "UnityInstancing_PerDraw0")
                instance = "(mtl_InstanceID >> 1u)" if any(
                    f.name.lower() == "sv_rendertargetarrayindex0" for f in program.outputs) else "mtl_InstanceID"
                lines += [f"uint base = min(({instance} + as_type<uint>(UnityDrawCallInfo[0].x)) * 8u, "
                          f"{program.sizes[slot] - 3}u);",
                          "constant float4* world = UnityInstancing_PerDraw0 + base;"]
            else:
                lines += ["constant float4* world = UnityPerDraw;"]
            lines += ["uint shift = wanted == 2u ? 2u : (wanted == 1u || wanted == 3u ? 1u : 0u);",
                      "for (uint i = 0u; i < 3u; ++i) {",
                      "    uint j = (i + 3u - shift) % 3u;",
                      "    float2 uv = VGlobals[12].x == 0.0f ? UV[j] : float2(0.0f);",
                      "    v[i][0].xy = fma(uv, VGlobals[13].xy, VGlobals[13].zw);",
                      "    v[i][1].xyz = world[0].xyz * P[j].x + world[1].xyz * P[j].y + world[2].xyz * P[j].z;",
                      "    v[i][2].x = as_type<float>(mtl_InstanceID);", "}"]
        else:
            main = kind == "cut12" and pass_index == 1
            inset = " + N[i] * 0.01f" if kind == "cut12" and pass_index == 0 else ""
            normal = 3 if main else 2
            lines += ["for (uint i = 0u; i < 3u; ++i) {",
                      f"    v[i][0] = float4(P[i]{inset}, 1.0f);",
                      "    v[i][1].xy = UV[i];",
                      f"    v[i][{normal}].xyz = N[i];",
                      f"    v[i][{normal + 1}] = T[i];",
                      f"    v[i][{normal + 2}].x = as_type<float>(mtl_InstanceID);", "}"]
    # Unity's D3D vertex channels are converted to sequential Metal attributes
    # (13 + attribute index) by metal_subprogram.
    channel_data = struct.pack("<II", sum(1 << x for x in channels), len(channels))
    channel_data += b"".join(struct.pack("<II", x, x + (x >= 4)) for x in channels)
    source = program.source(inputs, lines, marked_corner=kind == "blade3")
    if kind == "blade3":
        # The fog keyword shifts this quartet by one register. The packet
        # carries a full-precision copy of the static material dimensions.
        names = ("_BladeHeight", "_BladeHeightRandom", "_BladeWidth", "_BladeWidthRandom")
        offsets = [program.globals.get(name) for name in names]
        require(offsets in ([80, 84, 88, 92], [96, 100, 104, 108]), "grass dimension layout")
        source = source.replace(f"VGlobals[{offsets[0] // 16}].", "input.TEXCOORD1.")
    return source, channel_data


def merge_light_uv(raw, target, vertex):
    from .legacy import encoded_string, pblob
    params = pblob.parse(raw)
    name, size, fields, _ = params["cbs"][0]
    require(name == "$Globals" and size == 320 and len(fields) == 3, "area light globals")
    prefix = encoded_string(name) + struct.pack("<II", size, len(fields))

    def serialize(row):
        return encoded_string(row[0]) + struct.pack("<6i", *row[1:])

    before = prefix + b"".join(map(serialize, fields))
    require(raw.count(before) == 1, "area light layout mismatch")
    fields.extend([("_LightUVSet", 0, 1, 1, 0, 0, 192), ("_LightTex_ST", 0, 1, 4, 0, 0, 208)])
    fields.sort(key=lambda f: f[-1])
    updated = raw.replace(before, prefix[:-4] + struct.pack("<I", len(fields)) + b"".join(map(serialize, fields)))
    require(pblob.parse(updated)["cbs"][0][2] == fields, "area light parameters changed")
    constants = target["m_ConstantBuffers"][0]["m_VectorParams"]
    constants.extend(deepcopy(vertex["m_ConstantBuffers"][0]["m_VectorParams"]))
    constants.sort(key=lambda v: v["m_Index"])
    return updated


def lowered_legacy(p, kind, pass_index, rows, store):
    from bsmac.shaders import ushader
    from . import legacy, structured
    mappings = {}
    geometry = p["progGeometry"]["m_SubPrograms"]
    for stage in ("progVertex", "progFragment"):
        output = []
        for entry in p[stage]["m_SubPrograms"]:
            if stage == "progVertex" and geometry:
                keys = set(entry["m_GlobalKeywordIndices"])
                if kind == "blade7" and pass_index == 0:
                    keys.discard(4)  # vertex-only variant of the same generator
                g, = [e for e in geometry if set(e["m_GlobalKeywordIndices"]) == keys
                      and e["m_LocalKeywordIndices"] == entry["m_LocalKeywordIndices"]]
                target = deepcopy(g)
                vs, local = legacy.parse_program(rows[entry["m_BlobIndex"]])
                gs, _ = legacy.parse_program(rows[g["m_BlobIndex"]])
                raw = struct.pack("<i", gs.ver) + ushader.bind_channels(gs.tail)[2]
                if kind == "light8":
                    raw = merge_light_uv(raw, target, entry)
                msl, channels = vertex_setup(kind, pass_index, Emitter(gs.dxbc(), legacy.pblob.parse(raw)))
                vs.tail = channels + raw[4:]
                for key in ("m_GlobalKeywordIndices", "m_LocalKeywordIndices", "m_GpuProgramType"):
                    target[key] = deepcopy(entry[key])
                built, mapping, msl = legacy.convert_2019(vs, local, msl, raw)
            else:
                target = deepcopy(entry)
                built, mapping, msl = structured.translate_entry(rows[entry["m_BlobIndex"]])
            idx = store(built, msl)
            target["m_BlobIndex"] = idx
            target["m_ShaderRequirements"] &= ~REPLACED_FEATURES
            mappings[idx] = mapping
            output.append(target)
        require(output, "empty legacy stage")
        p[stage]["m_SubPrograms"] = output
    legacy.add_programs({"m_ParsedForm": {"m_SubShaders": [{"m_Passes": [p]}]}}, mappings)
    for stage in ("progVertex", "progFragment"):
        programs = p[stage]["m_SubPrograms"]
        p[stage]["m_SubPrograms"] = [e for e in programs if e["m_GpuProgramType"] in
                                     (ushader.METAL_VS, ushader.METAL_FS)]
        require(len(p[stage]["m_SubPrograms"]) * 2 == len(programs), "incomplete Metal stage")
    for stage in ("progGeometry", "progHull", "progDomain"):
        p[stage]["m_SubPrograms"] = []


def lowered_modern(p, kind, pass_index, rows, store):
    from bsmac.shaders import metalgen, ushader
    from .modern import translate_program
    from .structured import parse_buffers
    names = {i: name for name, i in p["m_NameIndices"]}
    gs = p["progGeometry"]
    for stage in ("progVertex", "progFragment"):
        slot = p[stage]
        vertex = stage == "progVertex"
        if vertex:
            slot["m_CommonParameters"] = deepcopy(gs["m_CommonParameters"])
        common = slot["m_CommonParameters"]
        for group, (entries, indices) in enumerate(zip(
                slot["m_PlayerSubPrograms"], slot["m_ParameterBlobIndices"], strict=True)):
            if not entries:
                continue
            for i, (entry, param) in enumerate(zip(entries, indices, strict=True)):
                original = rows[entry["m_BlobIndex"]]
                if vertex:
                    generator, param = next((g, index) for g, index in zip(
                        gs["m_PlayerSubPrograms"][group], gs["m_ParameterBlobIndices"][group], strict=True)
                        if g["m_KeywordIndices"] == entry["m_KeywordIndices"])
                    raw = rows[param]
                    params, buffers = parse_buffers(raw)
                    require(not buffers, "unexpected GS structured buffer")
                    for binding in common["m_ConstantBufferBindings"]:
                        params["binds"].append((names[binding["m_NameIndex"]], 1, binding["m_Index"], 0))
                    program = Emitter(ushader.SubProgram(rows[generator["m_BlobIndex"]]).dxbc(), params)
                    vs = ushader.SubProgram(original)
                    msl, vs.tail = vertex_setup(kind, pass_index, program)
                    built = metalgen.metal_subprogram(vs, msl).build()
                else:
                    built, raw, msl = translate_program((original, rows[param], common, p["m_NameIndices"]))
                entry["m_GpuProgramType"] = ushader.METAL_VS if vertex else ushader.METAL_FS
                entry["m_ShaderRequirements"] &= ~REPLACED_FEATURES
                entry["m_BlobIndex"] = store(built, msl)
                indices[i] = store(raw)
    p["progGeometry"] = deepcopy(p["progHull"])
    p["m_Platforms"] = [14]


def lower_shader(d, kind, rows, nested, shader_dir, mesh_digest):
    from bsmac.shaders import ushader
    from .legacy import append_platform, build_table, read_platform
    modern = "stageCounts" in d
    blobs, unique, files = [], {}, set()

    def store(data, msl=None):
        data = bytes(data)
        if data not in unique:
            unique[data] = len(blobs)
            blobs.append(data)
        if msl is not None:
            path = shader_dir / (sha256(msl.encode()).hexdigest() + ".metal")
            path.write_text(msl)
            files.add(path)
        return unique[data]

    subshaders = d["m_ParsedForm"]["m_SubShaders"]
    sub = deepcopy(subshaders[0])
    tags = sub["m_Tags"]["tags"]
    if not any(k == "DisableBatching" for k, _ in tags):
        tags.append(("DisableBatching", "true"))
    tags.append(("BsmacGeometry", kind))
    tags.append(("BsmacMeshSHA256", mesh_digest))
    for i, p in enumerate(sub["m_Passes"]):
        (lowered_modern if modern else lowered_legacy)(p, kind, i, rows, store)
        p["m_ProgramMask"] = 6
    subshaders.insert(0, sub)
    if modern:
        d["stageCounts"].append(2)
    segments = ushader.build_segments(blobs) if nested else [build_table(blobs)]
    append_platform(d, segments, nested)
    require(read_platform(d, 14)[0] == blobs, "geometry table round trip")
    return sorted(files), {"translated": len(files), "stageFusion": kind, "unsupported": 0}


def verify_fusion(source, output, kind):
    from bsmac.shaders import ushader
    before = source["m_ParsedForm"]["m_SubShaders"]
    after = output["m_ParsedForm"]["m_SubShaders"]
    require(before == after[1:], "original shader metadata changed")
    require(("BsmacGeometry", kind) in after[0]["m_Tags"]["tags"], "missing geometry tag")
    for a, b in zip(before[0]["m_Passes"], after[0]["m_Passes"], strict=True):
        require(b["m_ProgramMask"] == 6 and a["m_State"] == b["m_State"], "pass state changed")
        for stage, expected in (("progVertex", ushader.METAL_VS), ("progFragment", ushader.METAL_FS),
                                ("progGeometry", None), ("progHull", None), ("progDomain", None)):
            def entries(p):
                slot = p[stage]
                return slot["m_SubPrograms"] + sum(slot.get("m_PlayerSubPrograms", []), [])
            metal = entries(b)
            if expected is None:
                require(not metal, "residual geometry dependency")
                continue
            require(metal and len(metal) == len(entries(a)), "variant count changed")
            for old, new in zip(entries(a), metal, strict=True):
                require(new["m_GpuProgramType"] == expected, "wrong target stage")
                require(old["m_ShaderRequirements"] & ~REPLACED_FEATURES == new["m_ShaderRequirements"],
                        "unsupported shader requirement change")
                for key in ("m_KeywordIndices", "m_GlobalKeywordIndices", "m_LocalKeywordIndices"):
                    require(old.get(key) == new.get(key), "variant keywords changed")
