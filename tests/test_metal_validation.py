# SPDX-License-Identifier: AGPL-3.0-only
"""Synthetic Unity pass tables. No local translator or game files required."""
from copy import deepcopy
from hashlib import sha256
from itertools import product
import sys
from types import SimpleNamespace

import pytest

from bsmac_converter import metal_validation as metal


@pytest.fixture
def collect(monkeypatch, tmp_path):
    api = SimpleNamespace(D3D_VS=(1, 2), D3D_PS=(3, 4), METAL_VS=23, METAL_FS=24)
    monkeypatch.setitem(sys.modules, "bsmac.shaders", SimpleNamespace(ushader=api))
    rows = list(range(256))
    monkeypatch.setitem(sys.modules, "bsmac_converter.legacy",
                        SimpleNamespace(read_platform=lambda shader, platform: (rows,)))
    monkeypatch.setattr(metal, "decode_source", lambda row, modern, expected: str(row))

    def run(p, modern=False, platforms=(4, 14)):
        shader = {"platforms": platforms, "m_ParsedForm": {
            "m_Name": "unrelated", "m_SubShaders": [{"m_Passes": [p]}]}}
        if modern:
            shader["stageCounts"] = []
        pairs = {}
        metal.collect(shader, tmp_path, pairs)
        lookup = {sha256(str(i).encode()).hexdigest(): i for i in rows}
        return {(lookup[v], lookup[f]) for v, f in pairs}
    return run


def make_pass(vertices, fragments, modern=False):
    def stage(keys, start, d3d, target):
        field = "m_KeywordIndices" if modern else "m_GlobalKeywordIndices"
        original = [{"m_GpuProgramType": d3d, "m_BlobIndex": start + i,
                     "m_ShaderHardwareTier": 3, field: sorted(key)} for i, key in enumerate(keys)]
        converted = deepcopy(original)
        for entry in converted:
            entry["m_GpuProgramType"] = target
            if modern:
                entry["m_BlobIndex"] += 110  # Modern code and parameter blobs are interned.
        if modern:
            return {"m_PlayerSubPrograms": [original + converted]}
        return {"m_SubPrograms": original + converted}

    return {"m_ProgramMask": 6, "progVertex": stage(vertices, 0, 1, 23),
            "progFragment": stage(fragments, 50, 3, 24)}


@pytest.mark.parametrize("modern", [False, True])
def test_source_has_two_vertex_options_for_combined_fragment(collect, modern):
    # Three independent shared switches must stay aligned. No names or fixed indices.
    vertices, fragments, wanted = [], [], set()
    offset = 110 if modern else 0
    for i, bits in enumerate(product((False, True), repeat=3)):
        common = {61} | {k for k, on in zip((6, 12, 43), bits) if on}
        variants = [common, common | {4, 19}, common | {7}]
        vertices.extend(k | {88} for k in variants)
        fragments.extend(k | {98} for k in variants + [common | {4, 19, 7}])
        v, f = offset + 3 * i, offset + 50 + 4 * i
        wanted.update([(v, f), (v + 1, f + 1), (v + 2, f + 2),
                       (v + 1, f + 3), (v + 2, f + 3)])
    p = make_pass(vertices, fragments, modern)
    before = deepcopy(p)
    assert collect(p, modern) == wanted
    assert p == before


def test_exact_combination_wins_and_duplicate_programs_are_preserved(collect):
    keys = [set(), {11}, {42}, {11, 42}]
    assert collect(make_pass(keys, keys)) == {(i, i + 50) for i in range(4)}
    assert collect(make_pass(keys[:3] + [{11}], keys + [{11, 42}])) == {
        (0, 50), (1, 51), (2, 52), (3, 51), (1, 53), (2, 53), (3, 53),
        (1, 54), (2, 54), (3, 54)}


@pytest.mark.parametrize("fault", ["lost-vertex", "lost-fragment", "wrong-blob", "tier",
                                    "no-original", "local", "moved-group", "missing-program"])
def test_damage_still_stops_conversion(collect, fault):
    keys = [set(), {2}, {9}, {2, 9}]
    modern = fault == "moved-group"
    p = make_pass(keys[:-1], keys, modern)
    slot = p["progVertex"]
    if modern:
        groups = slot["m_PlayerSubPrograms"]
        groups.append([groups[0].pop()])
    else:
        entries = slot["m_SubPrograms"]
        if fault == "lost-vertex":
            entries.insert(3, dict(entries[0], m_GlobalKeywordIndices=[2, 9], m_BlobIndex=3))
        elif fault == "lost-fragment":
            p["progFragment"]["m_SubPrograms"].pop(4)
        elif fault == "wrong-blob":
            entries[-1]["m_BlobIndex"] = 17
        elif fault == "tier":
            entries[-1]["m_ShaderHardwareTier"] = 1
        elif fault == "local":
            entries[-1]["m_LocalKeywordIndices"] = [9]
        elif fault == "missing-program":
            for i in (3, 7):
                p["progFragment"]["m_SubPrograms"][i]["m_BlobIndex"] = 999
    with pytest.raises(ValueError, match="missing Metal program|no matching vertex|fragment variant"):
        collect(p, modern, (14,) if fault == "no-original" else (4, 14))


@pytest.mark.parametrize("vertices, extra", [
    ([{1}, {2}], {1, 2}),  # No common base.
    ([set(), {1}, {1, 2, 3}], {1, 2}),  # A single partial match is insufficient.
    ([set(), {1}, {2}, {3}], {1, 2, 3}),  # Three competing choices.
    ([set(), {1}, {2}, {1, 2, 3, 4}], {1, 2, 3}),  # Extra keyword is unexplained.
])
def test_other_gaps_remain_errors(collect, vertices, extra):
    with pytest.raises(ValueError, match="no matching vertex"):
        collect(make_pass(vertices, vertices + [extra]))
