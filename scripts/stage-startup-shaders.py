#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Stage two known D3D-only startup resources without changing shader selection."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
FONT = "SiraLocalizer.Resources.Assets"
FONT_HASH = "dd44d0cf73e8edb8ac57e92850311c68d861b54b62f410168b7c6b8478cabf82"
INVALID_HASH = "fd88fdf1dab6527fee9a58e07efb25bddec12333388cbf04d5247c6b9b5c7317"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("resources", type=Path)
    parser.add_argument("stage", type=Path)
    parser.add_argument("--assembly-tool", type=Path, required=True)
    parser.add_argument("--backend", type=Path, default=Path.home() / "Library/Application Support/bsmac/mod-converter")
    parser.add_argument("--append-plan", action="store_true", help="Extend a freshly generated core staging plan")
    args = parser.parse_args()
    sys.path[:0] = [str(ROOT / "implementation/python"), str(args.backend)]
    from bsmac_converter.crc import bundle_crc
    from bsmac_converter.index import sha256
    from bsmac_converter.metal_validation import from_bundles
    from bsmac_converter.pipeline import atomic_json, convert, repack_shader_library, verify_bundle

    compiler = os.environ.setdefault("BSMAC_METAL_COMPILER", str(args.backend / "automatic/compile-metal"))
    assets = args.resources.resolve(strict=True)
    stage = args.stage.resolve()
    if stage.is_relative_to(assets):
        parser.error("Use a new staging folder outside the game")
    plan = stage / "plan.json"
    if args.append_plan:
        rows = json.loads(plan.read_text())
    else:
        stage.mkdir(parents=True, exist_ok=False)
        rows = []

    def patch(*argv):
        subprocess.run(["dotnet", args.assembly_tool, *argv], check=True)

    def convert_known(file, digest, crc):
        if sha256(file) != digest or bundle_crc(file) != crc:
            raise ValueError(f"{file.name} differs from the verified upstream resource. Check for an existing patch.")
        derivative = convert(file, args.backend, args.backend / "cache/pipeline")
        verify_bundle(file, derivative)
        if bundle_crc(derivative) in (0, crc):
            raise ValueError("Invalid derivative CRC")
        pairs = from_bundles([derivative], file.with_suffix(".shaders"))
        for samples in ("1", "4"):
            subprocess.run([compiler, "--pipelines", pairs, samples], check=True)
        return derivative

    def add(source, original, expected):
        relative = original.relative_to(assets).as_posix()
        if sha256(original) != expected or any(r["target"] == relative for r in rows):
            raise ValueError("Target changed during startup staging or already appears in plan")
        rows.append(dict(source=source.relative_to(stage).as_posix(), target=relative,
                         sha256=sha256(source), previousSha256=expected))

    with tempfile.TemporaryDirectory(prefix="bsmac-startup-") as work:
        scratch = Path(work)
        assembly = assets / "Plugins/SiraLocalizer.dll"
        if assembly.is_file():
            previous = sha256(assembly)
            font = scratch / "font.bundle"
            patch("resource", assembly, FONT, font)
            derivative = convert_known(font, FONT_HASH, 3112032634)
            prepared = stage / "Plugins/SiraLocalizer.dll"
            prepared.parent.mkdir(exist_ok=True)
            if prepared.exists():
                raise FileExistsError(prepared)
            patch("replace-resource", assembly, FONT, FONT_HASH, derivative, sha256(derivative), prepared)
            reopened = scratch / "font-check.bundle"
            patch("resource", prepared, FONT, reopened)
            if sha256(reopened) != sha256(derivative):
                raise ValueError("Font resource did not survive the assembly round trip")
            add(prepared, assembly, previous)

        library = assets / "UserData/AssetBundleLoadingTools/ShaderBundles/invalid.shaderbundle"
        if library.is_file():
            previous = sha256(library)
            file = scratch / "diagnostic.bundle"
            with zipfile.ZipFile(library) as archive:
                if archive.getinfo("shaders.asset").file_size > 1024 * 1024:
                    raise ValueError("Unexpected diagnostic library size")
                file.write_bytes(archive.read("shaders.asset"))
            derivative = convert_known(file, INVALID_HASH, 479832291)
            prepared = stage / "invalid.shaderbundle"
            if prepared.exists():
                raise FileExistsError(prepared)
            repack_shader_library(library, derivative, prepared)
            add(prepared, library, previous)
    if rows:
        atomic_json(plan, rows)
        print(plan)
    else:
        print("No matching startup plug-ins installed.")


if __name__ == "__main__":
    main()
