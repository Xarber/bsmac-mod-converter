# SPDX-License-Identifier: AGPL-3.0-only
"""Collect actually referenced Metal shader pairs from a serialized Unity bundle."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import re
import struct


def _keywords(entry):
    return frozenset((field, value) for field in ("m_KeywordIndices", "m_GlobalKeywordIndices",
                                                 "m_LocalKeywordIndices") for value in entry.get(field, ()))


def _mirrors_d3d(shader_pass, modern):
    """Prove that the uneven variant tables already exist in the retained source pass."""
    from bsmac.shaders import ushader

    def layout(entries, kinds):
        # Modern blobs are interned again. The legacy adapter preserves their indices.
        return [(_keywords(e), e.get("m_ShaderHardwareTier"), None if modern else e["m_BlobIndex"])
                for e in entries if e["m_GpuProgramType"] in kinds]

    for stage, source, target in (("progVertex", ushader.D3D_VS, ushader.METAL_VS),
                                  ("progFragment", ushader.D3D_PS, ushader.METAL_FS)):
        slot = shader_pass[stage]
        for group in (slot.get("m_SubPrograms", []), *slot.get("m_PlayerSubPrograms", [])):
            if layout(group, source) != layout(group, (target,)):
                return False
    return True


def _combined_options(key, exact):
    """Find two independent options with a common base and no unexplained keyword."""
    options = []
    for candidate in sorted((k for k in exact if k < key), key=len, reverse=True):
        if any(candidate < other for other in options):
            continue
        options.append(candidate)
        if len(options) > 2:
            return ()
    if len(options) == 2:
        left, right = options
        if left | right == key and left & right in exact:
            return options
    return ()


def compatible_pairs(vertices, fragments, *, source_pass=None, modern=False):
    """Link exact shared-key matches first. Never edit Unity's runtime variant tables."""
    shared = set().union(*(v[0] for v in vertices)) & set().union(*(f[0] for f in fragments))
    by_key = {}
    for keywords, program in fragments:
        by_key.setdefault(frozenset(keywords & shared), set()).add(program)
    exact = {}
    for keywords, program in vertices:
        key = frozenset(keywords & shared)
        if key not in by_key:
            raise ValueError(f"No matching Metal fragment variant for {sorted(key)}")
        exact.setdefault(key, set()).add(program)
        for fragment in sorted(by_key[key]):
            yield program, fragment
    if len(exact) == len(by_key):
        return
    if source_pass is None or not _mirrors_d3d(source_pass, modern):
        raise ValueError("Metal fragment has no matching vertex variant")
    # A pass may combine options in its fragment stage that only occur separately
    # in the vertex stage. Check BOTH alternatives on Metal, never guess one.
    for key, programs in by_key.items():
        if key in exact:
            continue
        options = _combined_options(key, exact)
        if not options:
            raise ValueError(f"Metal fragment has no matching vertex variant for {sorted(key)}")
        for option in options:
            for vertex in sorted(exact[option]):
                for fragment in sorted(programs):
                    yield vertex, fragment


def decode_source(blob, modern, expected):
    from bsmac.shaders import ushader
    from .legacy import parse_program
    program = ushader.SubProgram(blob) if modern else parse_program(blob)[0]
    if program.type != expected or len(program.code) < 16 or program.code[:4] != b"\xfe\xca\x0d\xf0":
        raise ValueError("Missing or incorrect Metal subprogram")
    start = struct.unpack_from("<I", program.code, 12)[0]
    if not 16 <= start < len(program.code):
        raise ValueError("Metal source offset outside program")
    source = program.code[start:].rstrip(b"\0").decode("utf-8")
    if "xlatMtlMain" not in source:
        raise ValueError("Metal entry point not found")
    return source


def metal_entries(slot, kind):
    for entry in slot.get("m_SubPrograms", []) + sum(slot.get("m_PlayerSubPrograms", []), []):
        if entry["m_GpuProgramType"] == kind:
            yield _keywords(entry), entry["m_BlobIndex"]


def collect(shader, folder, pairs):
    """Use only the derivative's GPU table. Never guess a program by filename."""
    from bsmac.shaders import ushader
    from .legacy import read_platform
    if 14 not in shader["platforms"]:
        return
    rows = read_platform(shader, 14)[0]
    modern = "stageCounts" in shader
    form = shader["m_ParsedForm"]
    name = form["m_Name"]
    sources = {}

    def materialize(index, expected):
        if (index, expected) not in sources:
            if not 0 <= index < len(rows):
                raise ValueError(f"{name} has a missing Metal program")
            source = decode_source(rows[index], modern, expected)
            digest = hashlib.sha256(source.encode()).hexdigest()
            path = folder / (digest + ".metal")
            if not path.exists() or path.read_text() != source:
                path.write_text(source)
            sources[index, expected] = digest
        return sources[index, expected]

    for sub_index, sub in enumerate(form["m_SubShaders"]):
        for pass_index, p in enumerate(sub["m_Passes"]):
            vertices = list(metal_entries(p["progVertex"], ushader.METAL_VS))
            fragments = list(metal_entries(p["progFragment"], ushader.METAL_FS))
            if not (vertices or fragments):
                continue  # Imported pass or an original D3D-only subshader.
            if not vertices or not fragments or p["m_ProgramMask"] & (8 | 16 | 32):
                raise ValueError(f"{name} has an incomplete Metal pipeline")
            source_pass = p if 4 in shader["platforms"] else None
            for v, f in compatible_pairs(vertices, fragments, source_pass=source_pass, modern=modern):
                vs = materialize(v, ushader.METAL_VS)
                fs = materialize(f, ushader.METAL_FS)
                pairs.setdefault((vs, fs), f"{name[:128]} s{sub_index} p{pass_index} v{v} f{f}")


def manifest(pairs, folder):
    if not pairs:
        raise ValueError("No complete Metal shader pairs")
    path = folder / "pipelines.json"
    records = []
    for (v, f), label in sorted(pairs.items()):
        if not all(re.fullmatch(r"[a-f0-9]{64}", s) for s in (v, f)):
            raise ValueError("Invalid source key")
        records.append(dict(vertex=v, fragment=f, label=label))
    path.write_text(json.dumps(records))
    return path


def from_bundles(files, folder):
    import UnityPy
    folder = Path(folder)
    folder.mkdir(exist_ok=True, parents=True)
    pairs = {}
    for source in files:
        env = UnityPy.load(str(source))
        for obj in env.objects:
            if obj.type.name == "Shader":
                collect(obj.read_typetree(), folder, pairs)
    return manifest(pairs, folder)
