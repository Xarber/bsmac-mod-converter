# SPDX-License-Identifier: AGPL-3.0-only
# Run only against generated fixtures on a Windows runner, without game files.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$test = Join-Path $env:TEMP ('BS test ' + [Guid]::NewGuid().ToString('N'))
$game = Join-Path $test 'Beat Saber'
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
    $mods = @('NativeAvatarRenderer','MultiplayerCosmetics')
    $hashes = @{}
    foreach ($mod in $mods) {
        $source = Join-Path $test "Plugins/$mod.dll"
        [IO.File]::WriteAllText($source, "synthetic $mod")
        $hashes[$mod] = (Get-FileHash -LiteralPath $source).Hash
    }
    $hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $test 'sha256.json')
    & $install -GameDirectory $game -Mods $mods
    $existing = Join-Path $game 'Plugins/MultiplayerCosmetics.dll'
    [IO.File]::WriteAllText($existing, 'prior')
    & $install -GameDirectory $game -Mods $mods -ReplaceExisting
    $saved = @(Get-ChildItem (Join-Path $game 'Compatibility-Rollback') -Filter 'MultiplayerCosmetics.dll' -Recurse)
    if ($saved.Count -ne 1 -or [IO.File]::ReadAllText($saved[0].FullName) -ne 'prior') { throw 'Rollback copy missing.' }
    [IO.File]::WriteAllText((Join-Path $test 'Plugins/MultiplayerCosmetics.dll'), 'corrupt')
    try { & $install -GameDirectory $game -Mods $mods -ReplaceExisting; throw 'Corrupt payload accepted.' }
    catch { if ($_.Exception.Message -notmatch 'integrity check failed') { throw } }
    if ((Get-FileHash -LiteralPath $existing).Hash -ne $hashes.MultiplayerCosmetics) { throw 'Existing plug-in changed.' }
} finally { Remove-Item -LiteralPath $test -Recurse -Force }
