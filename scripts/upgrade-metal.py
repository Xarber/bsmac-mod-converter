#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Upgrade a working 1.40.8 Metal setup with one reversible transaction."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
BS = Path.home() / "Library/Application Support/bsmac"
BACKEND = BS / "mod-converter"
INSTANCE = BS / "instances/1.40.8"
APP = INSTANCE / "Beat Saber.app"
RESOURCES = APP / "Contents/Resources"
RUNTIME = BACKEND / "automatic"
CACHE = BACKEND / "cache/pipeline"
INDEX = CACHE.parent / "MetalMapIndex.tsv"
PYTHON = RUNTIME / "venv/bin/python"
SOURCE = ROOT / "implementation/python"


def refresh_selection(files, requested):
    """Match complete folder keys before preparing any map or changing the index."""
    if not requested:
        return set(files)
    result = set()
    for key in requested:
        matches = [f for f in files if f.parent.name.split(" ", 1)[0].casefold() == key.casefold()]
        if not key or len(matches) != 1:
            raise ValueError(f"Expected one installed map matching {key!r}, found {len(matches)}")
        result.add(matches[0])
    return result


def main():
    import fcntl

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tools", type=Path, help="Local build folder with compile-metal, AssemblyTool and VivifyMetalBridge")
    parser.add_argument("--startup", action="store_true", help="Also stage verified upstream font and diagnostic shader fixes")
    parser.add_argument("--menu-recovery", action="store_true", help="Stage the local 1.40.8 macOS menu repair")
    parser.add_argument("--cosmetics", type=Path, help="Optional verified MultiplayerCosmetics.dll")
    parser.add_argument("--refresh-only", metavar="MAP_KEY", action="append",
                        help="Refresh only this map key. Repeat to select more. Other registrations stay in place.")
    parser.add_argument("--apply", action="store_true", help="Install after staging and verification")
    args = parser.parse_args()
    tools = args.tools.resolve(strict=True)
    compiler, bridge, tool = (tools / k for k in ("compile-metal", "VivifyMetalBridge.dll", "AssemblyTool.dll"))
    if not PYTHON.samefile(sys.executable) or Path(sys.prefix).resolve() != (RUNTIME / "venv").resolve():
        parser.error("Use the existing automatic worker Python")
    if not all(p.is_file() for p in (compiler, bridge, tool, RUNTIME / "compile-metal", RESOURCES / "Libs/VivifyMetalBridge.dll")):
        parser.error("Expected compiled tools and a working automatic converter install")
    if sys.version_info[:2] != (3, 12):
        parser.error("This worker needs Python 3.12")
    os.environ["PYTHONPATH"] = str(SOURCE)
    os.environ["BSMAC_METAL_COMPILER"] = str(compiler)
    sys.path[:0] = [str(SOURCE), str(BACKEND)]
    from bsmac_converter.engine import engine_lock, prepare_map
    from bsmac_converter.index import sha256, read_index, validate_original, derivative_row
    from bsmac_converter.crc import bundle_crc
    from bsmac_converter.mod_installer import require_closed, sign
    from bsmac_converter.transaction import install, rollback

    site = RUNTIME / "venv/lib/python3.12/site-packages/bsmac_converter"
    if not site.is_dir() or not site.resolve().is_relative_to(RUNTIME.resolve()):
        raise ValueError("Unexpected installation layout")
    require_closed()
    staged = []
    watched = {}

    def watch(path):
        if path.is_symlink() or path.resolve() != path.absolute():
            raise ValueError(f"Unexpected symlink in target path: {path.name}")
        watched[path] = sha256(path) if path.exists() else None
        return watched[path]

    def plan(source, target):
        digest = sha256(source)
        if digest != watch(target):
            staged.append((source, target, digest))

    def verify_inputs():
        for path, digest in watched.items():
            if path.resolve() != path.absolute() or (sha256(path) if path.exists() else None) != digest:
                raise ValueError("Target changed during preparation: " + path.name)
        for source, _, digest in staged:
            if sha256(source) != digest:
                raise ValueError("Staged source changed: " + source.name)

    vivify = RESOURCES / "Plugins/Vivify.dll"
    watch(vivify)
    subprocess.run(["dotnet", tool, "verify-vivify-bridge", vivify, bridge], check=True)
    plan(bridge, RESOURCES / "Libs/VivifyMetalBridge.dll")
    plan(compiler, RUNTIME / "compile-metal")
    for module in sorted((SOURCE / "bsmac_converter").glob("*.py")):
        plan(module, site / module.name)
    if args.cosmetics:
        if args.cosmetics.name != "MultiplayerCosmetics.dll":
            parser.error("Unexpected cosmetics filename")
        subprocess.run(["dotnet", tool, "verify-ipa-plugin", args.cosmetics], check=True)
        plan(args.cosmetics, RESOURCES / "Plugins/MultiplayerCosmetics.dll")

    with tempfile.TemporaryDirectory(prefix="bsmac-upgrade-") as work:
        scratch = Path(work)
        depth = scratch / "depth.bundle"
        subprocess.run(["dotnet", tool, "resource", vivify, "Vivify.Resources.DepthBlit", depth], check=True)
        subprocess.run(["dotnet", tool, "verify-vivify-depth", vivify, str(bundle_crc(depth))], check=True)
        if args.menu_recovery:
            recovery = tools / "BsmacMenuRecovery.dll"
            if watch(RESOURCES / "Beat Saber_Data/Managed/HMUI.dll") != (
                    "c5e6de048231519b9ef0767bf351bab20c08690d9c9e113413392016abd3394b"):
                raise ValueError("Menu recovery requires the inspected 1.40.8 HMUI")
            subprocess.run(["dotnet", tool, "verify-ipa-plugin", recovery], check=True)
            plan(recovery, RESOURCES / "Plugins/BsmacMenuRecovery.dll")
            sdk = RESOURCES / "Plugins/ChatPlexSDK_BS.dll"
            if watch(sdk) == "a6fe168ae8daabbc57eb8d0a1094d763ba6ccf282fb09317a97b1daae2b931f1":
                logo, packet = scratch / "logo.webp", scratch / "menu-logo.frames"
                subprocess.run(["dotnet", tool, "resource", sdk,
                                "ChatPlexSDK_BS.CP_SDK._Resources.ChatPlexLogoLoading.webp", logo], check=True)
                subprocess.run([PYTHON, "-I", ROOT / "scripts/stage-menu-icon.py", logo, packet], check=True)
                plan(packet, RUNTIME / packet.name)
            else:
                print("Skipping the icon. ChatPlex 6.4.5 was not detected.")
        if args.startup:
            startup = scratch / "startup"
            subprocess.run([PYTHON, "-I", ROOT / "scripts/stage-startup-shaders.py", RESOURCES,
                            startup, "--assembly-tool", tool], check=True)
            file = startup / "plan.json"
            for row in json.loads(file.read_text()) if file.exists() else []:
                source, target = startup / row["source"], RESOURCES / row["target"]
                if row["target"] not in ("Plugins/SiraLocalizer.dll",
                        "UserData/AssetBundleLoadingTools/ShaderBundles/invalid.shaderbundle"):
                    raise ValueError("Unexpected startup target")
                if sha256(source) != row["sha256"] or watch(target) != row["previousSha256"]:
                    raise ValueError("Changed startup staging input")
                plan(source, target)
        new_index = scratch / "new.tsv"
        prior_index = watch(INDEX)
        if prior_index:
            shutil.copyfile(INDEX, new_index)
        maps = RESOURCES.parent / "CustomLevels"
        snapshot = {}
        files = sorted(maps.rglob("bundleWindows2021.vivify"))
        selected = refresh_selection(files, args.refresh_only)
        existing = read_index(new_index) if args.refresh_only else {}
        for file in files:
            key = validate_original(file)
            if file not in selected:
                # The final locked verification includes every retained registration.
                if key in existing:
                    snapshot[file] = (key, existing[key])
                continue
            result = prepare_map(file, BACKEND, CACHE, new_index, maps, refresh=True)
            if validate_original(file) != key:
                raise ValueError("Original changed during preparation")
            if result["status"] != "original":
                snapshot[file] = (key, derivative_row(key, result["derivative"]))
        if new_index.exists() and sha256(new_index) != prior_index:
            os.chmod(new_index, 0o600)
            staged.append((new_index, INDEX, sha256(new_index)))
        print(f"Prepared {len(snapshot)} map pairs and {len(staged)} file changes.", flush=True)
        with engine_lock(CACHE), INDEX.with_suffix(".lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            require_closed()
            verify_inputs()
            rows = read_index(new_index)
            for original, (key, row) in snapshot.items():
                if validate_original(original) != key or rows.get(key) != row or derivative_row(key, row[4]) != row:
                    raise ValueError("Registration no longer matches both files")
            if not args.apply or not staged:
                return
            receipt = install([(src, dst) for src, dst, _ in staged], INSTANCE / "Compatibility-Rollback")
            print("Install receipt", receipt, flush=True)
            touches_app = any(target.is_relative_to(APP) for _, target, _ in staged)
            try:
                if any(sha256(target) != digest for _, target, digest in staged):
                    raise ValueError("Installed file failed readback")
                if touches_app:
                    sign(APP)
                subprocess.run([PYTHON, "-I", "-m", "bsmac_converter.cli", "automatic", "status"], check=True)
            except Exception:
                rollback(receipt)
                if touches_app:
                    sign(APP)
                raise


if __name__ == "__main__":
    main()
