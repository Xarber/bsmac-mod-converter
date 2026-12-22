# SPDX-License-Identifier: AGPL-3.0-only
"""Create a private local Beat Saber backup for one exact game version."""

import argparse
from contextlib import redirect_stderr, redirect_stdout
import traceback
import hashlib
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import tempfile
import subprocess
import time
import zipfile

from .backup_platform import ensure_closed, maps_for, resources_for, safe_relative, wait_windows, windows_install
from .index import sha256
from .mod_installer import ENGINE, ROOT, require_closed
from .transaction import install

PLAYER_FILES = ("AvatarData.dat", "ControllerProfiles.dat", "PlayerData.dat", "settings.ini")
MODEL_DIRS = ("CustomNotes", "CustomSabers", "CustomWalls", "CustomAvatars")


CATEGORIES = ("player", "configs", "mods", "maps", "models")
CONFIG_TYPES = {".json", ".ini", ".cfg", ".toml", ".xml", ".yaml", ".yml"}


def game_version(instance):
    version = (instance / "BeatSaberVersion.txt").read_text(encoding="utf-8-sig").strip()
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        raise ValueError("Expected an exact game version")
    return version


def create(instance, player, output, configs=(), *, categories=CATEGORIES, report_progress=None, snapshot_id=None):
    version = game_version(instance)
    if snapshot_id and not re.fullmatch(re.escape(version) + r"-(manual|auto)-[0-9]{17}-[0-9a-f]{8}", snapshot_id):
        raise ValueError("Invalid snapshot ID for this version")
    resources = resources_for(instance)
    selected = {"player/" + name: player / name for name in PLAYER_FILES} if "player" in categories else {}
    config_root = (resources / "UserData").resolve()
    config_names = configs or (
        path.relative_to(config_root).as_posix() for path in sorted(config_root.rglob("*"))
        if path.suffix.lower() in CONFIG_TYPES and path.is_file() and not path.is_symlink()
        and path.resolve().is_relative_to(config_root)
    )
    for name in config_names if "configs" in categories else ():
        relative = Path(name)
        path = config_root / relative
        if (not safe_relative(name) or relative.is_absolute() or path.is_symlink()
                or not path.resolve().is_relative_to(config_root)
                or not path.is_file() or path.suffix.lower() not in CONFIG_TYPES):
            raise ValueError(f"Invalid selected config: {name}")
        selected["configs/" + relative.as_posix()] = path

    manifest = {
        "schema": 1, "gameVersion": version, "createdAt": datetime.now(timezone.utc).isoformat(),
        "files": {}, "inventory": {},
    }
    if report_progress:
        report_progress(5)
    for category, root, pattern in (
        ("mods", resources / "Plugins", "*.dll"),
        ("maps", maps_for(instance), "*/*"),
        *((name, resources / name, "*") for name in MODEL_DIRS),
    ):
        if (category if category in ("mods", "maps") else "models") not in categories:
            continue
        manifest["inventory"][category] = [
            {"path": path.relative_to(root).as_posix(), "sha256": sha256(path)}
            for path in sorted(root.glob(pattern))
            if path.is_file() and not path.is_symlink() and path.resolve().is_relative_to(root.resolve())
            and (category != "maps" or path.name.lower() == "info.dat")
            and not path.name.startswith(".")
        ]

    if report_progress:
        report_progress(35)
    output.mkdir(mode=0o700, parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output) as scratch:
        staged = Path(scratch) / "backup.zip"
        with zipfile.ZipFile(staged, "w", zipfile.ZIP_DEFLATED) as archive:
            for index, (name, path) in enumerate(sorted(selected.items()), 1):
                if path.is_file() and not path.is_symlink():
                    if path.stat().st_size > 64 * 1024**2:
                        raise ValueError(f"Selected file is too large: {name}")
                    before = path.stat()
                    payload = path.read_bytes()
                    after = path.stat()
                    if (before.st_ino, before.st_size, before.st_mtime_ns) != (after.st_ino, after.st_size, after.st_mtime_ns):
                        raise ValueError(f"Save changed during backup. Retry from the main menu: {name}")
                    manifest["files"][name] = hashlib.sha256(payload).hexdigest()
                    archive.writestr(name, payload)
                if report_progress:
                    report_progress(35 + 60 * index // len(selected))
            if "player" in categories and "player/PlayerData.dat" not in manifest["files"]:
                raise ValueError("PlayerData.dat is missing")
            archive.writestr("manifest.json", json.dumps(manifest, indent=2))
        destination = output / f"{snapshot_id or version}.zip"
        os.chmod(staged, 0o600)
        if snapshot_id:
            os.link(staged, destination)
        else:
            os.replace(staged, destination)
    if report_progress:
        report_progress(100)
    return destination


def restore(instance, player, backup, categories, *, apply=False):
    """Validate the selected files before writing a rollback-backed transaction."""
    resources = resources_for(instance)
    roots = {"player": player.resolve(), "configs": (resources / "UserData").resolve()}
    with zipfile.ZipFile(backup) as archive, tempfile.TemporaryDirectory() as directory:
        entries = {entry.filename: entry for entry in archive.infolist()}
        if len(entries) != len(archive.infolist()) or entries["manifest.json"].file_size > 16 * 1024**2:
            raise ValueError("Invalid backup manifest or duplicate members")
        manifest = json.loads(archive.read("manifest.json"))
        if manifest["schema"] != 1 or manifest["gameVersion"] != game_version(instance):
            raise ValueError("Backup does not match this Beat Saber version")
        plan = []
        destinations = set()
        total = 0
        for name, expected in manifest["files"].items():
            category, _, relative = name.partition("/")
            if category not in categories:
                continue
            root = roots[category]
            path = Path(relative)
            target = root / path
            if (not safe_relative(relative) or path.is_absolute()
                    or not target.resolve().is_relative_to(root) or target.is_symlink()
                    or (category == "player" and relative not in PLAYER_FILES)
                    or (category == "configs" and path.suffix.lower() not in CONFIG_TYPES)):
                raise ValueError("Unsafe backup member path")
            normalized = os.path.normcase(str(target.resolve()))
            if normalized in destinations:
                raise ValueError("Duplicate restore destination")
            destinations.add(normalized)
            size = entries[name].file_size
            total += size
            if size > 64 * 1024**2 or total > 256 * 1024**2:
                raise ValueError("Selected backup files exceed the restore limit")
            data = archive.read(name)
            if hashlib.sha256(data).hexdigest() != expected:
                raise ValueError(f"Backup checksum mismatch: {name}")
            staged = Path(directory) / str(len(plan))
            staged.write_bytes(data)
            plan.append((staged, target))
        if apply:
            ensure_closed(instance, require_closed)
            if not plan:
                raise ValueError("The backup contains no selected files")
            return install(plan, instance / "PlayerBackup-Rollback")
        return [str(target) for _, target in plan]


def launcher_environment(inherited):
    """Start the MoltenVR engine outside the old game's injector state."""
    return {
        key: value for key, value in inherited.items()
        if not key.upper().startswith(("DOORSTOP_", "DYLD_", "_PYI_"))
        and key.upper() not in {"MONO_PATH", "MONO_ENV_OPTIONS", "PYTHONHOME", "PYTHONPATH", "PYINSTALLER_RESET_ENVIRONMENT"}
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("instance", type=Path)
    parser.add_argument("player_data", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--config", action="append", default=[], help="reviewed path relative to UserData")
    parser.add_argument("--include", action="append", choices=CATEGORIES)
    parser.add_argument("--exclude", action="append", choices=CATEGORIES, default=[])
    parser.add_argument("--restore", action="store_true", help="preview restore from the ZIP at OUTPUT")
    parser.add_argument("--apply", action="store_true", help="apply the selected restore")
    parser.add_argument("--expected-sha256", help=argparse.SUPPRESS)
    parser.add_argument("--snapshot-id", help=argparse.SUPPRESS)
    parser.add_argument("--progress", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--live-snapshot", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--after-pid", type=int, help=argparse.SUPPRESS)
    parser.add_argument("--relaunch", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--result-file", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args(argv)
    if args.relaunch and (not args.result_file or not args.after_pid or not args.restore or not args.apply):
        parser.error("--relaunch requires an applied restore after the game quits")
    if args.relaunch:
        version = game_version(args.instance)
        if not windows_install(args.instance) and (args.instance.resolve() != (ROOT / "instances" / version).resolve() or not ENGINE.is_file()):
            parser.error("could not find the MoltenVR launcher for this instance")

    if args.result_file is None:
        run(args, parser)
        return
    if not (args.restore and args.apply):
        parser.error("--result-file requires an applied restore")

    with tempfile.TemporaryDirectory(dir=args.result_file.parent) as directory:
        staged = Path(directory) / "status"

        def record(message):
            staged.write_text(message + "\n", encoding="utf-8")
            os.replace(staged, args.result_file)

        fd = os.open(args.result_file.with_suffix(".log"),
                     os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
        with os.fdopen(fd, "w", encoding="utf-8", errors="backslashreplace") as log, redirect_stdout(log), redirect_stderr(log):
            record("Restore in progress")
            try:
                run(args, parser)
            except (Exception, SystemExit):
                traceback.print_exc()
                record("Restore incomplete · check worker log")
                raise
            record("Restore finished · check selected data")
            if args.relaunch:
                try:
                    ensure_closed(args.instance, require_closed)
                    if windows_install(args.instance):
                        subprocess.Popen([str(args.instance.resolve() / "Beat Saber.exe")],
                                         cwd=args.instance, stdout=log, stderr=log,
                                         creationflags=subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP,
                                         env=launcher_environment(os.environ))
                        return
                    child = subprocess.Popen([str(ENGINE), "launch", version], cwd=ROOT,
                                             stdout=log, stderr=log, start_new_session=True,
                                             env=launcher_environment(os.environ))
                    try:
                        launch_code = child.wait(timeout=3)
                    except subprocess.TimeoutExpired:
                        launch_code = 0
                    if launch_code:
                        raise RuntimeError(f"MoltenVR launcher exited with status {launch_code}")
                    helper = ROOT / "player-sync" / "activate-game.js"
                    try:
                        subprocess.run(["/usr/bin/osascript", "-l", "JavaScript", str(helper),
                                        str(args.instance / "Beat Saber.app")],
                                       stdout=log, stderr=log, timeout=15, check=True)
                    except (subprocess.CalledProcessError, subprocess.TimeoutExpired):
                        record("Restore finished · bring Beat Saber forward")
                        print("MoltenVR ran, but desktop activation could not be confirmed.", flush=True)
                except Exception:
                    traceback.print_exc()
                    record("Restore finished · game relaunch failed")
                    raise


def run(args, parser):
    if args.after_pid is not None:
        if args.after_pid <= 1:
            parser.error("invalid game PID")
        if os.name == "nt":
            wait_windows(args.after_pid)
        else:
            for _ in range(120):
                try:
                    os.kill(args.after_pid, 0)
                except ProcessLookupError:
                    break
                time.sleep(1)
            else:
                parser.error("timed out waiting for Beat Saber to quit")
    if args.live_snapshot and args.restore:
        parser.error("live snapshots are backup-only")
    if args.apply and not args.restore:
        parser.error("--apply requires --restore")
    default = ("player", "configs") if args.restore else CATEGORIES
    selected = tuple(name for name in (args.include or default) if name not in args.exclude)
    if not selected:
        parser.error("select at least one category")
    if args.restore:
        if args.expected_sha256 and sha256(args.output) != args.expected_sha256:
            raise ValueError("Backup changed since restore was prepared")
        inventory_categories = set(selected).intersection({"models", "mods", "maps"})
        if inventory_categories:
            from .backup_downloads import restore_models, restore_packages
            with zipfile.ZipFile(args.output) as archive:
                if archive.getinfo("manifest.json").file_size > 16 * 1024**2:
                    raise ValueError("Backup manifest is too large")
                manifest = json.loads(archive.read("manifest.json"))
            if manifest["schema"] != 1 or manifest["gameVersion"] != game_version(args.instance):
                raise ValueError("Backup does not match this Beat Saber version")
        fields = tuple(name for name in selected if name in ("player", "configs"))
        if fields:
            result = restore(args.instance, args.player_data, args.output, fields, apply=args.apply)
            print(result if args.apply else json.dumps(result, indent=2))
        if "models" in selected:
            result = restore_models(args.instance, manifest["inventory"],
                                    args.output.parent / "model-sources.json") if args.apply else {
                name: entries for name, entries in manifest["inventory"].items() if name in MODEL_DIRS
            }
            print(json.dumps(result, indent=2))
        packages = tuple(name for name in ("maps", "mods") if name in selected)
        if packages:
            result = restore_packages(args.instance, manifest["inventory"],
                                       args.output.parent / "package-sources.json", packages) if args.apply else {
                name: manifest["inventory"].get(name, []) for name in packages
            }
            print(json.dumps(result, indent=2))
    else:
        if not args.live_snapshot:
            ensure_closed(args.instance, require_closed)
        progress = (lambda value: print(value, flush=True)) if args.progress else None
        print(create(args.instance, args.player_data, args.output, args.config,
                     categories=selected, report_progress=progress, snapshot_id=args.snapshot_id))


if __name__ == "__main__":
    main()
