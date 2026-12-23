# SPDX-License-Identifier: AGPL-3.0-only
"""Inspect a staged or installed 2.6.9 assembly without launching Beat Saber."""
import re
import subprocess
import sys
from pathlib import Path


def check(tool, notes, bridge):
    def instructions(dll, owner, method):
        result = subprocess.check_output(
            ["dotnet", tool, "inspect", dll, owner, method], text=True)
        return re.findall(r"^IL_[a-f0-9]+: (.+)$", result, re.M)

    code = instructions(notes, "PlayerInstaller", "InstallBindings")
    def index(token):
        return next(i for i, line in enumerate(code) if token in line)

    # Disabled must jump straight to return. Unit-size Default falls through
    # to the same return. Other sizes and custom models share modifier checks.
    guard = index("get_CustomNoteSelected")
    assert code[guard + 1].startswith("brtrue")
    assert "get_NoteSize" in code[guard + 4]
    assert code[guard + 5] == "ldc.r4 1"
    assert code[guard + 6].startswith("bne.un")
    assert code[guard + 7] == "ret"
    stock = index("StockNotes::Register")
    assert index("CustomNotes is disabled") < index("ScoreSubmissionManager") < stock
    assert code[stock + 1] == "ret" and stock < index("get_CustomNoteObjects")
    assert sum("StockNotes::Register" in line for line in code) == 1
    spawn = instructions(bridge, "StockSizeOnInit", "HandleNoteControllerDidInit")
    assert any("get_uniformScale" in line for line in spawn)
    assert sum("set_localScale" in line for line in spawn) == 1
    print("Default size branch, compatibility order and pooled spawn callback present.")


if __name__ == "__main__":
    check(*(Path(arg) for arg in sys.argv[1:]))
