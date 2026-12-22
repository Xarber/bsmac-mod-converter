# SPDX-License-Identifier: AGPL-3.0-only
import json
from pathlib import Path
import zipfile

import pytest

from bsmac_converter.player_backup import create, restore


def test_versioned_snapshot(tmp_path: Path):
    (tmp_path / "BeatSaberVersion.txt").write_text("1.40.8")
    configs = tmp_path / "Beat Saber.app/Contents/Resources/UserData"
    configs.mkdir(parents=True)
    (configs / "mod.json").write_text("{}")
    (configs / "private.json").write_text("excluded")
    player = tmp_path / "player"
    player.mkdir()
    save = player / "PlayerData.dat"
    save.write_text("first")
    output = tmp_path / "out"
    destination = create(tmp_path, player, output, ["mod.json"])
    save.write_text("second")
    assert create(tmp_path, player, output, ["mod.json"]) == destination
    assert sorted(output.iterdir()) == [destination]
    with zipfile.ZipFile(destination) as archive:
        assert archive.read("player/PlayerData.dat") == b"second"
        assert "configs/private.json" not in archive.namelist()
        assert json.loads(archive.read("manifest.json"))["gameVersion"] == "1.40.8"
    saved = destination.read_bytes()
    with pytest.raises(ValueError, match="Invalid selected config"):
        create(tmp_path, player, output, ["../mod.json"])
    assert destination.read_bytes() == saved


def test_config_only_backup_and_restore(tmp_path, monkeypatch):
    monkeypatch.setattr("bsmac_converter.player_backup.require_closed", lambda: None)
    (tmp_path / "BeatSaberVersion.txt").write_text("1.40.8")
    configs = tmp_path / "Beat Saber.app/Contents/Resources/UserData/Mod"
    configs.mkdir(parents=True)
    path = configs / "layout.json"
    path.write_text("saved")
    backup = create(tmp_path, tmp_path / "player", tmp_path / "out",
                    categories=("configs",))
    path.write_text("current")
    assert restore(tmp_path, tmp_path / "player", backup, ("configs",)) == [str(path)]
    assert path.read_text() == "current"
    receipt = restore(tmp_path, tmp_path / "player", backup, ("configs",), apply=True)
    assert path.read_text() == "saved"
    assert json.loads(receipt.read_text())["entries"][0]["oldSha256"]


def test_missing_model_download(tmp_path, monkeypatch):
    from hashlib import sha256
    from bsmac_converter.backup_downloads import restore_models

    resources = tmp_path / "Beat Saber.app/Contents/Resources"
    resources.mkdir(parents=True)
    payload = b"example model"
    digest = sha256(payload).hexdigest()
    sources = tmp_path / "model-sources.json"
    sources.write_text(json.dumps({digest: "https://example.com/example.bloq"}))
    monkeypatch.setattr("bsmac_converter.backup_downloads.require_closed", lambda: None)
    monkeypatch.setattr("bsmac_converter.backup_downloads.curl",
                        lambda url, flag, target: Path(target).write_bytes(payload))
    inventory = {"CustomNotes": [{"path": "example.bloq", "sha256": digest}]}
    assert restore_models(tmp_path, inventory, sources)["restored"] == 1
    assert (resources / "CustomNotes/example.bloq").read_bytes() == payload
    assert restore_models(tmp_path, inventory, sources)["restored"] == 0


def test_verified_map_package(tmp_path, monkeypatch):
    from hashlib import sha256
    from bsmac_converter.backup_downloads import restore_packages

    (tmp_path / "Beat Saber.app/Contents").mkdir(parents=True)
    info = b'{"version": "2.1.0"}'
    map_zip = tmp_path / "source.zip"
    with zipfile.ZipFile(map_zip, "w") as archive:
        archive.writestr("Info.dat", info)
        archive.writestr("Expert.dat", b"test chart")
    digest = sha256(info).hexdigest()
    registry = tmp_path / "package-sources.json"
    registry.write_text(json.dumps({digest: {
        "url": "https://example.com/example.zip", "sha256": sha256(map_zip.read_bytes()).hexdigest(),
    }}))
    inventory = {"maps": [{"path": "Example/Info.dat", "sha256": digest}]}
    monkeypatch.setattr("bsmac_converter.backup_downloads.require_closed", lambda: None)
    monkeypatch.setattr("bsmac_converter.backup_downloads.curl",
                        lambda url, flag, target: Path(target).write_bytes(map_zip.read_bytes()))
    result = restore_packages(tmp_path, inventory, registry, ("maps",))
    assert result["restored"] == ["Example/Info.dat"]
    assert (tmp_path / "Beat Saber.app/Contents/CustomLevels/Example/Expert.dat").read_bytes() == b"test chart"
    assert restore_packages(tmp_path, inventory, registry, ("maps",))["restored"] == []


def test_separate_snapshots_preserve_legacy_and_previous_manual_backup(tmp_path):
    (tmp_path / "BeatSaberVersion.txt").write_text("1.40.8")
    (tmp_path / "Beat Saber.app/Contents/Resources/UserData").mkdir(parents=True)
    player = tmp_path / "player"
    player.mkdir()
    save = player / "PlayerData.dat"
    save.write_text("first")
    out = tmp_path / "out"
    legacy = create(tmp_path, player, out)
    first = create(tmp_path, player, out, snapshot_id="1.40.8-manual-20261126123456789-aaaaaaaa")
    save.write_text("second")
    create(tmp_path, player, out, snapshot_id="1.40.8-manual-20261126123456790-bbbbbbbb")
    with pytest.raises(FileExistsError):
        create(tmp_path, player, out, snapshot_id=first.stem)
    for path in (legacy, first):
        with zipfile.ZipFile(path) as archive:
            assert archive.read("player/PlayerData.dat") == b"first"


def test_restore_worker_restores_avatar_after_game_exits(tmp_path, monkeypatch):
    from bsmac_converter.player_backup import main

    (tmp_path / "BeatSaberVersion.txt").write_text("1.40.8")
    (tmp_path / "Beat Saber.app/Contents/Resources/UserData").mkdir(parents=True)
    player = tmp_path / "player"
    player.mkdir()
    (player / "PlayerData.dat").write_bytes(b"player")
    avatar = player / "AvatarData.dat"
    avatar.write_bytes(b"older avatar")
    backup = create(tmp_path, player, tmp_path / "out", categories=("player",))
    avatar.write_bytes(b"newer avatar")
    result = tmp_path / "restore-result.txt"

    def exited(pid, signal):
        assert (pid, signal) == (12345, 0)
        raise ProcessLookupError

    monkeypatch.setattr("bsmac_converter.player_backup.os.kill", exited)
    monkeypatch.setattr("bsmac_converter.player_backup.wait_windows", lambda pid: None)
    monkeypatch.setattr("bsmac_converter.player_backup.require_closed", lambda: None)
    main([str(tmp_path), str(player), str(backup), "--include", "player", "--after-pid",
          "12345", "--restore", "--apply", "--result-file", str(result)])
    assert avatar.read_bytes() == b"older avatar"
    receipt, = (tmp_path / "PlayerBackup-Rollback").glob("*/receipt.json")
    record = json.loads(receipt.read_text())
    previous = next(row for row in record["entries"] if row["target"] == str(avatar))
    assert Path(previous["backup"]).read_bytes() == b"newer avatar"
    assert result.read_text().startswith("Restore finished")


def test_relaunch_drops_inherited_injector_state():
    from bsmac_converter.player_backup import launcher_environment

    inherited = {
        "HOME": "/example", "PATH": "/usr/bin", "LANG": "en_US.UTF-8",
        "DOORSTOP_INITIALIZED": "TRUE", "DOORSTOP_TARGET_ASSEMBLY": "old.dll",
        "DYLD_INSERT_LIBRARIES": "old.dylib", "MONO_PATH": "old",
        "_PYI_PARENT_PROCESS_LEVEL": "1", "PYTHONPATH": "old", "PYINSTALLER_RESET_ENVIRONMENT": "0",
    }
    assert launcher_environment(inherited) == {
        "HOME": "/example", "PATH": "/usr/bin", "LANG": "en_US.UTF-8",
    }


def test_windows_directory_layout_round_trip(tmp_path, monkeypatch):
    import bsmac_converter.player_backup as worker

    (tmp_path / "BeatSaberVersion.txt").write_text("1.40.8")
    (tmp_path / "Beat Saber.exe").touch()
    (tmp_path / "Beat Saber_Data/Managed").mkdir(parents=True)
    maps = tmp_path / "Beat Saber_Data/CustomLevels/Example"
    maps.mkdir(parents=True)
    (maps / "Info.dat").write_bytes(b"map")
    player = tmp_path / "player"
    player.mkdir()
    save = player / "PlayerData.dat"
    save.write_bytes(b"before")
    configs = tmp_path / "UserData"
    configs.mkdir()
    config = configs / "example.json"
    config.write_bytes(b"before")
    backup = worker.create(tmp_path, player, tmp_path / "archive")
    with zipfile.ZipFile(backup) as archive:
        manifest = json.loads(archive.read("manifest.json"))
    assert manifest["inventory"]["maps"][0]["path"] == "Example/Info.dat"
    save.write_bytes(b"after")
    config.write_bytes(b"after")
    monkeypatch.setattr(worker, "ensure_closed", lambda *_: None)
    worker.restore(tmp_path, player, backup, ("player", "configs"), apply=True)
    assert save.read_bytes() == config.read_bytes() == b"before"


def test_windows_wait_does_not_terminate_process():
    import os
    import subprocess
    import sys
    from bsmac_converter.backup_platform import wait_windows

    if os.name != "nt":
        pytest.skip("Windows process handle")
    with subprocess.Popen([sys.executable, "-c", "import time; time.sleep(0.3)"]) as child:
        wait_windows(child.pid)
        assert child.wait(timeout=2) == 0


def test_windows_backup_modules_do_not_import_posix_locks():
    import subprocess
    import sys

    subprocess.run([sys.executable, "-c", """
import sys
sys.modules['fcntl'] = None
from bsmac_converter import player_backup, player_exports, backup_downloads, backup_sync
assert player_backup.launcher_environment({'Doorstop_Initialized': '1', 'Path': 'tools'}) == {'Path': 'tools'}
"""], check=True)


def test_windows_worker_restart_after_restore(tmp_path, monkeypatch):
    import bsmac_converter.player_backup as worker

    game = tmp_path / "PC VR – 日本語"
    (game / "Beat Saber_Data/Managed").mkdir(parents=True)
    (game / "Beat Saber.exe").touch()
    (game / "BeatSaberVersion.txt").write_text("1.40.8")
    player = tmp_path / "LocalLow"
    player.mkdir()
    save = player / "PlayerData.dat"
    save.write_bytes(b"old")
    backup = worker.create(game, player, tmp_path / "saved")
    save.write_bytes(b"new")
    operations = []
    monkeypatch.setattr(worker, "wait_windows", lambda pid: operations.append(("wait", pid)))
    monkeypatch.setattr(worker, "ensure_closed", lambda *_: operations.append("closed"))
    monkeypatch.setattr(worker.subprocess, "DETACHED_PROCESS", 8, raising=False)
    monkeypatch.setattr(worker.subprocess, "CREATE_NEW_PROCESS_GROUP", 512, raising=False)
    monkeypatch.setattr(worker.subprocess, "Popen", lambda command, **kw:
                        operations.append((command, kw["cwd"], kw["creationflags"], save.read_bytes())))
    monkeypatch.setattr(worker.os, "kill", lambda *args: (_ for _ in ()).throw(ProcessLookupError))
    status = tmp_path / "restore-result.txt"
    worker.main([str(game), str(player), str(backup), "--include", "player", "--after-pid",
                 "12345", "--restore", "--apply", "--result-file", str(status), "--relaunch"])
    assert operations[-3:] == ["closed", "closed", ([str(game / "Beat Saber.exe")], game, 520, b"old")]
    if worker.os.name == "nt":
        assert operations[0] == ("wait", 12345)
    assert status.read_text(encoding="utf-8").startswith("Restore finished")


@pytest.mark.skipif(__import__("os").name != "nt", reason="Windows path validation")
@pytest.mark.parametrize("name", ["CON.json", "aux/config.ini", "x:stream", "file. ", "dir/../x", "NUL"])
def test_windows_unsafe_config_path(name):
    from bsmac_converter.backup_platform import safe_relative

    assert not safe_relative(name)
