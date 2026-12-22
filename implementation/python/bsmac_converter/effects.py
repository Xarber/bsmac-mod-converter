# SPDX-License-Identifier: AGPL-3.0-only
"""One-shot restoration of the 1.40.8 desktop effect settings, never a launch hook."""
import os
from pathlib import Path
import tempfile

from .transaction import install

SETTINGS = Path.home() / "Library/Application Support/dev.moltenvr.bsmac.beatsaber/settings.ini"
DESKTOP = {
    "quality.main_fx": "game",
    "quality.bloom": "game",
    "quality.mirror": "high",
    "quality.screen_displacement_fx": "true",
    "quality.smoke_graphics": "true",
    "quality.depth_texture": "true",
    "quality.max_shockwave_particles": "1",
}


def desktop_settings(raw):
    """Preserve unrelated controls, line endings, encoding and key order."""
    bom = b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b""
    lines = raw[len(bom):].decode("utf-8").splitlines(keepends=True)
    found = set()
    changes = {}
    for i, line in enumerate(lines):
        key, sep, value = line.rstrip("\r\n").partition("=")
        if key.strip() not in DESKTOP or not sep:
            continue
        if key in found or key != key.strip() or not value.isalnum():
            raise ValueError("Ambiguous graphics setting in settings.ini")
        found.add(key)
        if value != DESKTOP[key]:
            changes[key] = {"from": value, "to": DESKTOP[key]}
            lines[i] = key + "=" + DESKTOP[key] + line[len(key) + 1 + len(value):]
    if found != DESKTOP.keys():
        raise ValueError("Expected complete Beat Saber 1.40.8 graphics settings")
    return bom + "".join(lines).encode("utf-8"), changes


def pc_effects(path, backup_root, apply=False):
    from .mod_installer import require_closed
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 1024 * 1024:
        raise ValueError("Expected a regular settings.ini after initial launch")
    raw = path.read_bytes()
    staged, changes = desktop_settings(raw)
    report = {"changes": changes, "applied": False}
    if apply and changes:
        require_closed()
        with tempfile.TemporaryDirectory() as work:
            source = Path(work) / "settings.ini"
            source.write_bytes(staged)
            os.chmod(source, path.stat().st_mode & 0o777)
            if path.read_bytes() != raw:
                raise ValueError("Settings changed during preparation")
            receipt = install([(source, path)], backup_root)
        report.update(applied=True, receipt=str(receipt))
    return report
