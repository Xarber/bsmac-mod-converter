#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-only
# Run only against trusted local installations and staged plug-ins.
set -euo pipefail
if [[ $# != 2 ]]; then
    echo "Usage: $0 'Beat Saber.app' path/to/NoodleExtensions.dll" >&2
    exit 2
fi
root=$(cd "$(dirname "$0")/.." && pwd)
app=$(cd "$1/Contents" && pwd)
export NOODLE_TEST_ASSEMBLY="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
resources="$app/Resources"
managed="$resources/Beat Saber_Data/Managed"
plugins="$resources/Plugins"
libs="$resources/Libs"
sdk=$(dotnet --version)
sdk_dir=$(dotnet --list-sdks | awk -v v="$sdk" '$1==v {sub(/^[^[]*\[/,""); sub(/\]$/,""); print; exit}')
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
cd "$work"
clang -Wall -o host "$root/implementation/tools/mono-test-runner.c"
dotnet "$sdk_dir/$sdk/Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -target:exe -out:checks.exe \
    -lib:"$managed" -lib:"$plugins" -lib:"$libs" \
    -r:mscorlib.dll,System.dll,System.Core.dll,Main.dll,Core.dll,BeatmapCore.dll,DataModels.dll,GameplayCore.dll \
    -r:Heck.dll,CustomJSONData.dll,UnityEngine.CoreModule.dll,netstandard.dll,Zenject.dll,0Harmony.dll \
    "$root/tests/managed-noodle/JumpDuration.cs"
search="$managed:$plugins:$libs"
./host "$app/Frameworks/libmonobdwgc-2.0.dylib" "$search" "$work/checks.exe" "$search"
