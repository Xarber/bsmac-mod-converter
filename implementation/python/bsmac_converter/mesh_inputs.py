# SPDX-License-Identifier: AGPL-3.0-only
"""Decode exact sources for geometry expansion before Unity discards CPU data."""
from __future__ import annotations

from hashlib import sha256
import math
import os
from pathlib import Path
import struct

from .geometry_dxbc import require

# These are original serialized Mesh digests, including references into the
# streamed data. We also compare the streams and verify packet reconstruction.
MESH_HASHES = {
    "quad4": {"a51a1b666cb4ff9e944035d6601e1c3679336d78e8e518655333800a3160855e"},
    "blade3": {
        "da839346150584d6af6c024f3d9a9aa9f6ba3af80ec8e22f4153c57afd24ed34",
        "efe004fbd25bbce8d3b85544ec92c05bbc9e5771801757da0ba0e7ba79da106b",
    },
    "blade7": {"addb812bf142237448be34fae580710f93f7a8a517d66f1f6d50be54b5e84178"},
    "cut12": {
        "bf28940a5e545f0e637bbef5bc6f74d7505299b3b3b82f4b037b9c727e92cede",
        "ecac2c46528fdab4db72806e2d46aea9cfa6be2b0cddcf2228702e34703fa363",
    },
    "outline12": {"ab89d40ae1f77e84240c85b6f34b88f9c3020d8af50f1cf1ebe05fdd4b599373"},
    "light8": {
        "a481070686b280200e11b42df9b8ff64f24f1f89fc65e5990816f8bc8a11c0b9",
        "f719ae7928c8d96cd4a61b4e373300c5d11785ef3d95e9b66c3930568bcc3b74",
    },
}


# References to the installed Unity 2022.3.33f1 default resources. These
# primitives are decoded locally too. The repository contains no mesh data.
BUILTINS = {
    "blade3": {10209: "2f4a5ee17d263469e0db65a691f17623ec514c5d69a4ecf4bd4daaba7e9ecf1b"},
    "light8": {
        10202: "d8f0b9cf294e3ec49acb73d4a738a70b282c4e06890f354bb2ffe09c9be47b19",
        10207: "c4495d82afd6189fb73b70b42a2835b00fbbe16e14a19feab2bdde7ece7f15e6",
        10210: "a011b7668060df09340e550322f72f1ea635e5c8461ea3fbfb2a6f4071fff82a",
    },
}

LIMIT = 16 * 1024 * 1024
FILENAME = "geometry.bin"
VERTEX = struct.Struct("<12f")


def resources_for(source):
    for parent in Path(source).resolve().parents:
        if parent.name == "CustomLevels":
            root = parent.parent / "Resources"
            if (root / "Beat Saber_Data/Resources/unity default resources").is_file():
                return root
    return Path(os.environ.get("BSMAC_GAME_RESOURCES", Path.home() /
                "Library/Application Support/bsmac/instances/1.40.8/Beat Saber.app/Contents/Resources"))


def finite(values):
    require(all(math.isfinite(x) and abs(x) <= 1e6 for x in values), "invalid mesh component")
    return values


def encode_record(kind, obj, mesh):
    name = obj.m_Name.encode("ascii")
    positions = mesh.m_Vertices
    count = len(positions)
    indices = mesh.m_IndexBuffer
    require(0 < len(name) <= 128 and 0 < count <= 100000 and
            0 < len(obj.m_SubMeshes) <= 8 and 0 < len(indices) <= 525000, "mesh size")
    record = bytearray(struct.pack("<B", len(kind)) + kind.encode("ascii") + bytes([len(name)]) + name)
    bound = obj.m_LocalAABB
    floats = finite([getattr(v, axis) for v in (bound.m_Center, bound.m_Extent) for axis in "xyz"])
    require(min(floats[3:]) >= 0, "negative extent")
    record.extend(struct.pack("<II6f", count, len(obj.m_SubMeshes), *floats))
    normals, tangents, uv = mesh.m_Normals, mesh.m_Tangents, mesh.m_UV0
    for channel in (normals, tangents, uv):
        require(not channel or len(channel) == count, "short vertex channel")
    for i, p in enumerate(positions):
        n = normals[i][:3] if normals else (0, 1, 0)
        t = tangents[i][:4] if tangents else (1, 0, 0, 1)
        tex = uv[i][:2] if uv else (0, 0)
        record.extend(VERTEX.pack(*finite((*p[:3], *n, *t, *tex))))
    start = 0
    for sub in obj.m_SubMeshes:
        size = sub.indexCount
        require(0 < size <= len(indices) - start and sub.baseVertex == 0 and
                sub.firstByte == start * (2 if mesh.m_Use16BitIndices else 4), "submesh span")
        part = indices[start:start + size]
        if kind == "quad4":
            require(count == 1 and sub.topology == 5 and size <= 420000 and not any(part), "particle topology")
        else:
            require(sub.topology == 0 and size % 3 == 0 and min(part) >= 0 and max(part) < count,
                    "invalid surface topology")
        record.extend(struct.pack("<I", size))
        # The point profile has one vertex repeated for every particle.
        if kind != "quad4":
            record.extend(struct.pack(f"<{size}I", *part))
        start += size
    require(start == len(indices), "unused mesh indices")
    return (kind, name), record


def build(env, kinds, source):
    import UnityPy
    from UnityPy.helpers.MeshHelper import MeshHandler

    records = {}

    def add(kind, reader):
        obj = reader.read()
        mesh = MeshHandler(obj)
        mesh.process()
        key, data = encode_record(kind, obj, mesh)
        require(key not in records, "ambiguous geometry inputs")
        records[key] = data

    needed = {h: kind for kind in kinds for h in MESH_HASHES[kind]}
    for reader in env.objects:
        if reader.type.name == "Mesh":
            kind = needed.get(sha256(reader.get_raw_data()).hexdigest())
            if kind:
                add(kind, reader)
    require(kinds == {key[0] for key in records}, "missing verified source mesh")
    if kinds.intersection(BUILTINS):
        builtin = resources_for(source) / "Beat Saber_Data/Resources/unity default resources"
        unity = UnityPy.load(str(builtin))
        by_id = {reader.path_id: reader for reader in unity.objects if reader.type.name == "Mesh"}
        for kind in sorted(kinds):
            for ident, expected in BUILTINS.get(kind, {}).items():
                require(ident in by_id and sha256(by_id[ident].get_raw_data()).hexdigest() == expected,
                        "unrecognized Unity primitive")
                add(kind, by_id[ident])
    payload = b"BSMG" + struct.pack("<II", 1, len(records)) + b"".join(records[k] for k in sorted(records))
    require(1 <= len(records) <= 24 and len(payload) <= LIMIT, "geometry input budget exceeded")
    return payload


def checked_digest(folder, expected):
    packet = Path(folder) / FILENAME
    if not expected or packet.is_symlink() or not packet.is_file() or not 12 <= packet.stat().st_size <= LIMIT:
        raise ValueError("Missing or invalid geometry inputs")
    if sha256(packet.read_bytes()).hexdigest() != expected:
        raise ValueError("Geometry input digest mismatch")
    return expected
