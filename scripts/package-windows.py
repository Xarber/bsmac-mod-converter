#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Build a source-inclusive PCVR kit from matching local 1.40.8 references."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "implementation/tools"
MODS = ("MultiplayerCosmetics", "PhysicalKeyboard", "NativeAvatarRenderer", "PlayerBackup")


def build(name, destination, resources):
    subprocess.run(["dotnet", "build", TOOLS / name, "-c", "Release", "--disable-build-servers",
                    "-p:GameResources=" + str(resources), "-p:DebugType=None", "-p:DebugSymbols=false",
                    "-o", destination], check=True)
    return destination / (name + ".dll")


def source_files():
    files = ["LICENSE", "docs/windows-plugins.md", "scripts/windows-worker.json",
             "scripts/install-windows.ps1", "scripts/install-player-backup.ps1", "scripts/package-windows.py"]
    worker = json.loads((ROOT / "scripts/windows-worker.json").read_text())
    for name in worker:
        if Path(name).name != name or not name.endswith(".py"):
            raise ValueError("Invalid worker module name")
        files.append("implementation/python/bsmac_converter/" + name)
    for project in (*MODS, "Shared", "AssemblyTool"):
        for path in sorted((TOOLS / project).iterdir()):
            if path.suffix in (".cs", ".csproj", ".bsml") or path.name == "manifest.json":
                files.append(path.relative_to(ROOT).as_posix())
    return files


def package(resources, output):
    if output.exists():
        raise FileExistsError("Choose a new destination")
    files = source_files()
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if subprocess.check_output(["git", "status", "--porcelain", "--", *files], cwd=ROOT):
        raise ValueError("Commit the corresponding source before packaging")
    manifest = {"revision": revision, "gameVersion": "1.40.8", "worker": {}}
    with tempfile.TemporaryDirectory() as work:
        staging = Path(work)
        verifier = build("AssemblyTool", staging / "verifier", resources)
        payload = {}
        for name in files:
            path = ROOT / name
            if path.is_symlink() or not path.resolve().is_relative_to(ROOT):
                raise ValueError("Unsafe source path")
            data = path.read_bytes()
            payload[name] = data
            if name.startswith("implementation/python/"):
                manifest["worker"][path.name] = sha256(data).hexdigest()
        for mod in MODS:
            plugin = build(mod, staging / mod, resources)
            subprocess.run(["dotnet", verifier, "verify-ipa-plugin", plugin], check=True)
            data = plugin.read_bytes()
            if b"UnityFS\0" in data or str(Path.home()).encode() in data:
                raise ValueError(f"Unexpected private content in {mod}")
            manifest[mod] = sha256(data).hexdigest()
            payload["Plugins/" + plugin.name] = data
        payload["sha256.json"] = json.dumps(manifest, indent=2).encode()
        with zipfile.ZipFile(output, "x", compression=zipfile.ZIP_DEFLATED) as kit:
            for name, data in sorted(payload.items()):
                kit.writestr(name, data)
        with zipfile.ZipFile(output) as kit:
            if kit.testzip() or set(kit.namelist()) != set(payload) or any(
                    kit.read(key) != data for key, data in payload.items()):
                raise ValueError("Archive verification failed")
    print(output, sha256(output.read_bytes()).hexdigest())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("resources", type=Path, help="Local PC game root or native Resources folder")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    package(args.resources.resolve(strict=True), args.output.resolve())
