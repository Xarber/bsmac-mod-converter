#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-only
# Run only against trusted local installations and staged plug-ins.
set -euo pipefail
if [[ $# != 3 ]]; then
    echo "Usage: $0 jump|requirements|keyboard|settings 'Beat Saber.app' path/to/plugin.dll" >&2
    exit 2
fi
test_case=$1
shift
root=$(cd "$(dirname "$0")/.." && pwd)
app=$(cd "$1/Contents" && pwd)
plugin="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
resources="$app/Resources"
case "$test_case" in
    jump)
        export NOODLE_TEST_ASSEMBLY="$plugin"
        refs=Main.dll,Core.dll,BeatmapCore.dll,DataModels.dll,GameplayCore.dll,Heck.dll,CustomJSONData.dll,UnityEngine.CoreModule.dll,Zenject.dll,0Harmony.dll
        test_source=managed-noodle/JumpDuration.cs ;;
    requirements)
        export BSS_TEST_ASSEMBLY="$plugin" BSS_TEST_CATALOG="$resources/UserData/SongDetailsCache.proto"
        refs=Newtonsoft.Json.dll,SongDetailsCache.dll
        test_source=managed-search/Requirements.cs ;;
    keyboard)
        export KEYBOARD_TEST_ASSEMBLY="$plugin"
        refs=Newtonsoft.Json.dll
        test_source=managed-keyboard/Migration.cs ;;
    settings)
        export SETTINGS_TEST_ASSEMBLY="$plugin"
        refs=BSML.dll,Zenject.dll,System.Xml.dll,System.Xml.Linq.dll,UnityEngine.CoreModule.dll
        test_source=managed-settings/Apply.cs ;;
    *) echo "Unknown test case: $test_case" >&2; exit 2 ;;
esac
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
    -r:mscorlib.dll,System.dll,System.Core.dll,netstandard.dll,"$refs" "$root/tests/$test_source"
search="$managed:$plugins:$libs"
if [[ $test_case == settings ]]; then
    export HOME="$(pwd -P)/profile"
    mkdir -p "$HOME"
fi
./host "$app/Frameworks/libmonobdwgc-2.0.dylib" "$search" "$work/checks.exe" "$search"
