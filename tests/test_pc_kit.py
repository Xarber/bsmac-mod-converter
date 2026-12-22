# SPDX-License-Identifier: AGPL-3.0-only
from pathlib import Path
import json
import re
import shutil
import subprocess
import sys


def test_isolated_pc_worker_and_exports(tmp_path):
    root = Path(__file__).resolve().parents[1]
    worker = tmp_path / "bsmac_converter"
    worker.mkdir()
    contents = json.loads((root / "scripts/windows-worker.json").read_text())
    for name in contents:
        assert re.fullmatch(r"[a-z_]+\.py", name)
        shutil.copy(root / "implementation/python/bsmac_converter" / name, worker / name)
    modules = set()
    for path in (root / "implementation/tools/PlayerBackup").glob("*.cs"):
        modules.update(re.findall(r'bsmac_converter\.([a-z_]+)', path.read_text()))
    assert modules == {"player_exports", "player_backup"}
    # -S excludes installed site packages, including the development checkout.
    subprocess.run([sys.executable, "-E", "-S", "-m", "bsmac_converter.player_backup", "--help"],
                   check=True, cwd=tmp_path)
    subprocess.run([sys.executable, "-E", "-S", "-c", "import bsmac_converter.backup_downloads"],
                   check=True, cwd=tmp_path)
    game = tmp_path / "PC game Å"
    (game / "Beat Saber_Data/Managed").mkdir(parents=True)
    (game / "Beat Saber.exe").touch()
    (game / "BeatSaberVersion.txt").write_text("1.40.8\n", encoding="utf-8-sig")
    (game / "PlayerData.dat").write_text('{"localPlayers":[{}]}')
    (game / "Plugins").mkdir()
    (game / "Plugins/Example.dll").touch()
    data = subprocess.check_output([sys.executable, "-E", "-S", "-m", "bsmac_converter.player_exports",
                                    str(game), str(game)], cwd=tmp_path)
    projected = json.loads(data)
    assert projected["game_version"] == {"version": "1.40.8"}
    assert projected["installed_mods"]["plugins"] == ["Example.dll"]
