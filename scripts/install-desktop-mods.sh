#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-only
set -euo pipefail
repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
mode=install
if [[ ${1:-} == --stage ]]; then mode=stage; shift; fi
if (( $# < 1 || $# > 2 )) || [[ $# == 2 && $1 == "$2" ]]; then
    echo "Usage: $0 [--stage] MultiplayerCosmetics and/or PhysicalKeyboard" >&2
    exit 2
fi
for name in "$@"; do
    case "$name" in
        MultiplayerCosmetics|PhysicalKeyboard) ;;
        *) echo "Unsupported desktop mod: $name" >&2; exit 2 ;;
    esac
done
root="$HOME/Library/Application Support/bsmac"
resources="$root/instances/1.40.8/Beat Saber.app/Contents/Resources"
python="${BSMAC_PYTHON:-$root/player-sync/venv/bin/python}"
export PYTHONPATH="$repo/implementation/python${PYTHONPATH:+:$PYTHONPATH}"
stage=$(mktemp -d "${TMPDIR:-/tmp}/bsmac-desktop.XXXXXXXX")
dotnet build "$repo/implementation/tools/AssemblyTool" -c Release -o "$stage/check"
for name in "$@"; do
    dotnet build "$repo/implementation/tools/$name" -c Release -p:GameResources="$resources" -o "$stage/$name"
    dotnet "$stage/check/AssemblyTool.dll" verify-ipa-plugin "$stage/$name/$name.dll"
done
"$python" - "$stage" "$resources" "$@" <<'PYTHON'
import json
import sys
from pathlib import Path
from bsmac_converter.index import sha256

stage, resources = map(Path, sys.argv[1:3])
rows = []
for name in sys.argv[3:]:
    source = f"{name}/{name}.dll"
    target = f"Plugins/{name}.dll"
    installed = resources / target
    rows.append(dict(source=source, target=target, sha256=sha256(stage / source),
                     previousSha256=sha256(installed) if installed.is_file() else None))
(stage / "plan.json").write_text(json.dumps(rows, indent=2))
PYTHON
if [[ $mode == stage ]]; then
    echo "$stage/plan.json"
else
    "$python" -m bsmac_converter.mod_installer apply-local "$stage/plan.json"
fi
