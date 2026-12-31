# SPDX-License-Identifier: AGPL-3.0-only
# Run only against generated fixtures on a Windows runner, without game files.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$checks = @(
    'implementation/tools/NativeAvatarRenderer/AvatarPolicy.cs',
    'implementation/tools/MultiplayerCosmetics/Settings.cs',
    'implementation/tools/MultiplayerCosmetics/Preferences.cs',
    'implementation/tools/Shared/SettingsMenu.cs',
    'implementation/tools/PhysicalKeyboard/Settings.cs',
    'implementation/tools/PhysicalKeyboard/DesktopKeyboard.cs',
    'implementation/tools/PhysicalKeyboard/KeyboardShortcuts.cs',
    'implementation/tools/VivifyMetalBridge/GeometryTopology.cs',
    'implementation/tools/VivifyMetalBridge/GeometryInputs.cs',
    'implementation/tools/VivifyMetalBridge/GeometryExpansion.cs',
    'implementation/tools/BsmacMenuRecovery/CanvasBinding.cs',
    'implementation/tools/BsmacMenuRecovery/MenuIcon.cs',
    'tests/managed-checks/RenderFixtures.cs',
    'tests/managed-checks/MenuFixtures.cs',
    'tests/managed-checks/KeyboardFixtures.cs',
    'tests/managed-checks/Program.cs'
) | ForEach-Object { Join-Path $root $_ }
Add-Type -Path $checks
[ManagedChecks]::Main().GetAwaiter().GetResult()
$test = Join-Path $env:TEMP ('BS test ' + [Guid]::NewGuid().ToString('N'))
$game = Join-Path $test 'Beat Saber'
$oldLocal = $env:LOCALAPPDATA
$env:LOCALAPPDATA = Join-Path $test 'Local Åccount'
foreach ($dir in 'scripts','Plugins','Beat Saber/Beat Saber_Data/Managed','Beat Saber/Plugins','Beat Saber/Libs') {
    New-Item -ItemType Directory -Path (Join-Path $test $dir) -Force | Out-Null
}
try {
    $windows = Get-Content -Raw -LiteralPath (Join-Path $root 'implementation/tools/PlayerBackup/WindowsSession.cs')
    Add-Type -TypeDefinition ($windows + @'
namespace PlayerBackup {
    public sealed partial class Plugin {
        static string Root;
        public static void Check(string root) {
            Root = root;
            if (!IsWindows) throw new Exception("Windows session branch not active");
            SaveWindowsSession(new byte[]{1, 2, 3});
            SaveWindowsSession(new byte[]{4, 5, 6});
            var encrypted = File.ReadAllBytes(WindowsSessionPath);
            var plain = ProtectWindows(encrypted, true);
            if (encrypted.Length <= 3 || !System.Linq.Enumerable.SequenceEqual(plain, new byte[]{4,5,6}))
                throw new Exception("DPAPI persistence failed");
            encrypted[0] ^= 1;
            try { ProtectWindows(encrypted, true); } catch (IOException) { return; }
            throw new Exception("Accepted damaged data");
        }
    }
}
'@)
    [PlayerBackup.Plugin]::Check($test)
    $install = Join-Path $test 'scripts/install-windows.ps1'
    Copy-Item -LiteralPath (Join-Path $root 'scripts/install-windows.ps1') -Destination $install
    foreach ($file in 'Beat Saber.exe','Beat Saber_Data/Managed/IPA.Loader.dll','Plugins/BSML.dll','Plugins/SiraUtil.dll','Libs/0Harmony.dll') {
        [IO.File]::WriteAllText((Join-Path $game $file), 'fixture')
    }
    $mods = @('NativeAvatarRenderer','MultiplayerCosmetics','PhysicalKeyboard','PlayerBackup')
    $hashes = @{worker=@{}}
    $list = Join-Path $root 'scripts/windows-worker.json'
    Copy-Item -LiteralPath $list -Destination (Join-Path $test 'scripts')
    $worker = 'implementation/python/bsmac_converter'
    New-Item -ItemType Directory -Force -Path (Join-Path $test $worker) | Out-Null
    foreach ($module in (Get-Content -Raw -LiteralPath $list | ConvertFrom-Json)) {
        $path = Join-Path $root "$worker/$module"
        Copy-Item -LiteralPath $path -Destination (Join-Path $test $worker)
        $hashes.worker[$module] = (Get-FileHash -LiteralPath $path).Hash
    }
    foreach ($mod in $mods) {
        $source = Join-Path $test "Plugins/$mod.dll"
        [IO.File]::WriteAllText($source, "synthetic $mod")
        $hashes[$mod] = (Get-FileHash -LiteralPath $source).Hash
    }
    $hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $test 'sha256.json')
    & $install -GameDirectory $game -Mods PhysicalKeyboard
    if ((Get-FileHash -LiteralPath (Join-Path $game 'Plugins/PhysicalKeyboard.dll')).Hash -ne $hashes.PhysicalKeyboard -or
        (Test-Path -LiteralPath (Join-Path $game 'Plugins/MultiplayerCosmetics.dll'))) {
        throw 'Physical Keyboard was not installed independently.'
    }
    & $install -GameDirectory $game -Mods NativeAvatarRenderer,MultiplayerCosmetics,PlayerBackup
    $python = Join-Path $env:LOCALAPPDATA 'Bsmac/player-sync/venv/Scripts/python.exe'
    & $python -I -X utf8 -c 'from bsmac_converter.player_backup import game_version; import sys, pathlib; assert game_version(pathlib.Path(sys.argv[1])) == sys.argv[2]' $game '1.40.8'
    if ($LASTEXITCODE -ne 0) { throw 'Installed worker version check failed.' }
    $existing = Join-Path $game 'Plugins/MultiplayerCosmetics.dll'
    [IO.File]::WriteAllText($existing, 'prior')
    & $install -GameDirectory $game -Mods $mods -ReplaceExisting
    $saved = @(Get-ChildItem (Join-Path $game 'Compatibility-Rollback') -Filter 'MultiplayerCosmetics.dll' -Recurse)
    if ($saved.Count -ne 1 -or [IO.File]::ReadAllText($saved[0].FullName) -ne 'prior') { throw 'Rollback copy missing.' }
    $modulePath = Join-Path $test "$worker/player_backup.py"
    [IO.File]::WriteAllText($modulePath, 'raise RuntimeError()')
    try { & $install -GameDirectory $game -Mods PlayerBackup -ReplaceExisting; throw 'Corrupt worker accepted.' }
    catch { if ($_.Exception.Message -notmatch 'integrity check failed') { throw } }
    & $python -I -X utf8 -m bsmac_converter.player_backup --help | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Existing backup worker was damaged.' }
    [IO.File]::WriteAllText((Join-Path $test 'Plugins/MultiplayerCosmetics.dll'), 'corrupt')
    try { & $install -GameDirectory $game -Mods $mods -ReplaceExisting; throw 'Corrupt payload accepted.' }
    catch { if ($_.Exception.Message -notmatch 'integrity check failed') { throw } }
    if ((Get-FileHash -LiteralPath $existing).Hash -ne $hashes.MultiplayerCosmetics) { throw 'Existing plug-in changed.' }
} finally {
    $env:LOCALAPPDATA = $oldLocal
    Remove-Item -LiteralPath $test -Recurse -Force
}
