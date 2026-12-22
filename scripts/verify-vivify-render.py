#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Reopen local Vivify pairs and draw real effects offscreen without launching the game."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
BS = Path.home() / "Library/Application Support/bsmac"
BACKEND = BS / "mod-converter"
RESOURCES = BS / "instances/1.40.8/Beat Saber.app/Contents/Resources"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--resources", type=Path, default=RESOURCES)
    parser.add_argument("--backend", type=Path, default=BACKEND)
    parser.add_argument("--compiler", type=Path)
    parser.add_argument("--index", type=Path)
    parser.add_argument("--assembly-tool", type=Path)
    parser.add_argument("--links-only", action="store_true", help="No draw fixtures or AssemblyTool required")
    args = parser.parse_args()
    sys.path[:0] = [str(ROOT / "implementation/python"), str(args.backend)]
    from bsmac_converter.crc import bundle_crc
    from bsmac_converter.index import read_index, validate_original, derivative_row
    from bsmac_converter.metal_validation import from_bundles
    from bsmac_converter.pipeline import verify_bundle

    compiler = args.compiler or args.backend / "automatic/compile-metal"
    index = read_index(args.index or args.backend / "cache/MetalMapIndex.tsv")
    maps = args.resources.parent / "CustomLevels"
    files, samples = [], {}
    count = 0
    required = ("43a1f", "43a4b", "43999", "43a25")
    expanded = "43a5d"
    for original in sorted(maps.rglob("bundleWindows2021.vivify")):
        if not original.resolve().is_relative_to(maps.resolve()):
            raise ValueError("Map symlink outside CustomLevels")
        key = validate_original(original)
        row = index.get(key)
        if not row or derivative_row(key, row[4]) != row:
            raise ValueError("Missing or invalid registered derivative for " + original.parent.name)
        file = Path(row[4])
        count += verify_bundle(original, file)
        if validate_original(original) != key or derivative_row(key, file) != row:
            raise ValueError("File changed during verification")
        files.append(file)
        sample = original.parent.name.split(" ", 1)[0].lower()
        if sample in (*required, expanded):
            if sample in samples:
                raise ValueError("Ambiguous fixture " + sample)
            samples[sample] = file
    if not files:
        raise ValueError("No map bundles found")
    print(f"Checked {len(files)} map pairs and {count} converted shaders.", flush=True)
    with tempfile.TemporaryDirectory(prefix="bsmac-verify-") as work:
        staging = Path(work)
        combined = from_bundles(files, staging / "all")
        records = json.loads(combined.read_text())
        print(f"Validating {len(records)} unique pipelines.", flush=True)
        for samples_per_pixel in ("1", "4"):
            subprocess.run([compiler, "--pipelines", combined, samples_per_pixel], check=True)
        if args.links_only:
            return
        if not args.assembly_tool or not set(required).issubset(samples):
            parser.error("Pixel checks require --assembly-tool and local maps 43a1f, 43a4b, 43999 and 43a25")
        depth = staging / "depth.bundle"
        vivify = args.resources / "Plugins/Vivify.dll"
        tool = ["dotnet", args.assembly_tool]
        subprocess.run([*tool, "resource", vivify, "Vivify.Resources.DepthBlit", depth], check=True)
        subprocess.run([*tool, "verify-vivify-depth", vivify, str(bundle_crc(depth))], check=True)
        targets = [from_bundles([depth], staging / "depth")]
        targets += [from_bundles([samples[k]], staging / k) for k in required]
        if expanded in samples:
            targets.append(from_bundles([samples[expanded]], staging / expanded))
        else:
            print("Skipping packed geometry draws. The local 43a5d fixture is missing.", flush=True)
        subprocess.run(["swift", ROOT / "tests/metal-render.swift", *targets], check=True)


if __name__ == "__main__":
    main()
