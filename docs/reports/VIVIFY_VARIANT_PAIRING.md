# Vivify shader pairing and Hush conversion

T84 · 31 December 2026 · testing · engine change `ebe276c`

## What failed

On macOS, the automatic worker rejected Hush (5617f, MadChase) with `Metal fragment has no matching vertex variant`. Translation had completed. The failure occurred while constructing the pipeline validation list, before the worker could register the output. The original bundle called `bundleWindows2021.vivify` contains Unity 2019.4.28f1 shader data.

Eight of 31 passes had 24 vertex variants and 32 fragment variants each. In the retained Direct3D tables, each affected ForwardBase pass had eight additional fragment combinations with lightmapping and vertex lighting selected together. Its vertex stage exposed those options separately. The Metal tables preserved that asymmetry. Requiring an identical vertex combination for every fragment incorrectly rejected the bundle.

## How the check works

[The shared Metal validator](../../implementation/python/bsmac_converter/metal_validation.py) still requires a fragment match for every vertex key. Extra fragment combinations require matching source and Metal layouts, two unambiguous vertex alternatives that explain every switch, and an exact common base. Both alternatives must link. The [pairing rules](../metal-rendering.md) apply to legacy and modern layouts independently of song, shader, or keyword names.

The validator changes only the list of GPU checks. It does not rewrite the variants, replace shaders, select a runtime pass, or skip integrity checks. The rejected conversion's temporary asset and the newly verified asset matched byte for byte.

## Evidence

Tests used Python 3.12.16, UnityPy 1.25.4, Apple M4 Metal, Beat Saber 1.40.8 and Vivify 1.0.5.

| Check | Observed result |
| --- | --- |
| [Synthetic variants](../../tests/test_metal_validation.py) | Three valid layouts reproduced the previous rejection. Twelve negative cases were retained. All 27 focused rendering and variant tests passed after the change. |
| Local Python suite | 76 passed. Seven Windows-only tests skipped on macOS. Coverage.py 7.18.0 measured 44 of 44 changed executable lines and 34 of 34 branches originating on changed lines in `metal_validation.py` relative to `a6fdb64`. |
| Previously registered maps | Compared both collectors on all 23 pre-install registrations. Identical manifest entries across 453 shaders and 3,688 pipeline pairs. All 23 index rows remained intact. |
| Isolated conversion | 14 shaders and 930 translated programs. No failed, unsupported or skipped programs. Preserved Direct3D, stream and non-shader data. Audited 450 vertex and 514 fragment references. |
| Native linkage | 578 pair checks before deduplication, 314 distinct sources and 376 distinct pipelines. All 376 linked at both 1× and 4× sampling with zero failures. |
| Installed worker | Converted through the regular worker, linked 376 pipelines at 4×, and produced the same bundle as the isolated trial. Verified original CRC 2677086493 and derivative CRC 1871084627. Both existing-file and download preparation returned `registered`. An incorrect CRC left an isolated index unchanged. |
| Live load | The running game logged successful preparation at 01:49:59 local time, checked both assets and loaded Metal at 01:50:00. Standard Expert+ instantiated its scene. The short local replay recorded 18 good cuts before exit. No game restart was needed. |

## Installation, recovery and limits

Only the external worker's validation module changed. The normal cache registered Hush alongside the existing entries. Retained the original failure log, verified the previous module backup and rehearsed recovery on a separate copy. The private local receipt is `Compatibility-Rollback/20261231T004131671248Z/receipt.json`. Restore the module only after verifying the installed and backup hashes. Preserve newer map registrations when recovering the index. The adjacent pre-install snapshot predates subsequent automatic conversions.

Rechecked 11 source chart and bundle files plus the game executable, signature resource file, compiler, Vivify and its bridge. All hashes matched their pre-install values. A strict signature check before this work had already reported changed resources in writable game folders, including logs, levels, settings and replays. The worker update left the app untouched. No launch, signing, release or binary distribution was part of T84.

The native check confirms loading and initial gameplay. It does not establish visual accuracy across a full run, every difficulty, or other GPUs. The later issue affecting [note timing](NOODLE_JUMP_TIMING.md) is in Noodle Extensions and occurs after successful asset loading. The separate [desktop mod installation](DESKTOP_MOD_UPDATE.md) later signed the app and passed strict verification.
