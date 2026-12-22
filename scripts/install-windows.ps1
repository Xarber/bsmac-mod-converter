# SPDX-License-Identifier: AGPL-3.0-only
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [ValidateSet('MultiplayerCosmetics','NativeAvatarRenderer','PlayerBackup')]
    [string[]]$Mods = @('MultiplayerCosmetics','NativeAvatarRenderer','PlayerBackup'),
    [switch]$ReplaceExisting,
    [switch]$StageOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$plugins = Join-Path $game 'Plugins'
$runtime = Join-Path $env:LOCALAPPDATA 'Bsmac/player-sync'
$marker = Join-Path $game 'BeatSaberVersion.txt'
$mods = @($Mods | Select-Object -Unique)
function Assert-GameClosed {
    if (Get-Process -Name 'Beat Saber' -ErrorAction SilentlyContinue) {
        throw 'Close Beat Saber before installing.'
    }
}
function Assert-GameFile([string]$relative) {
    if (-not (Test-Path -LiteralPath (Join-Path $game $relative) -PathType Leaf)) {
        throw "Expected Beat Saber 1.40.8 with $relative installed."
    }
}
Assert-GameFile 'Beat Saber.exe'
Assert-GameFile 'Beat Saber_Data/Managed/IPA.Loader.dll'
if ($mods -contains 'PlayerBackup' -or $mods -contains 'MultiplayerCosmetics') { Assert-GameFile 'Plugins/BSML.dll' }
if ($mods -contains 'NativeAvatarRenderer') { Assert-GameFile 'Plugins/SiraUtil.dll' }
if ($mods -contains 'MultiplayerCosmetics') { Assert-GameFile 'Libs/0Harmony.dll' }
if ((Test-Path -LiteralPath $marker) -and (Get-Content -Raw -LiteralPath $marker).Trim() -ne '1.40.8') {
    throw 'This installer targets 1.40.8.'
}
if (-not $StageOnly) { Assert-GameClosed }
$previous = @{}
foreach ($name in $mods) {
    $target = Join-Path $plugins "$name.dll"
    if (Test-Path -LiteralPath $target) {
        if (-not ($StageOnly -or $ReplaceExisting)) { throw "$name already exists. Pass -ReplaceExisting to upgrade." }
        $previous[$name] = (Get-FileHash -LiteralPath $target).Hash
    }
}
$stage = Join-Path $env:TEMP ('bsmac-pc-' + [Guid]::NewGuid().ToString('N'))
$prepared = Join-Path $stage 'Plugins'
$check = Join-Path $stage 'check'
$prebuilt = Join-Path $root 'Plugins'
New-Item -ItemType Directory -Path $prepared -Force | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $root 'sha256.json'))) {
    dotnet build (Join-Path $root 'implementation/tools/AssemblyTool') -c Release --disable-build-servers -o $check
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the BSIPA verifier.' }
    foreach ($name in $mods) {
        $build = Join-Path $stage $name
        dotnet build (Join-Path $root "implementation/tools/$name") -c Release --disable-build-servers "-p:GameResources=$game" -o $build
        if ($LASTEXITCODE -ne 0) { throw "Could not build $name." }
        $source = Join-Path $build "$name.dll"
        dotnet (Join-Path $check 'AssemblyTool.dll') verify-ipa-plugin $source
        if ($LASTEXITCODE -ne 0) { throw "BSIPA entry point verification failed for $name." }
        Copy-Item -LiteralPath $source -Destination $prepared
    }
} else {
    $hashes = Get-Content -Raw -LiteralPath (Join-Path $root 'sha256.json') | ConvertFrom-Json
    foreach ($name in $mods) {
        $source = Join-Path $prebuilt "$name.dll"
        if ((Get-FileHash -LiteralPath $source).Hash -ne $hashes.$name) { throw "$name integrity check failed." }
        Copy-Item -LiteralPath $source -Destination $prepared
    }
}
if ($StageOnly) { Write-Output "Validated plug-ins staged at $prepared"; return }
if ($mods -contains 'PlayerBackup') {
    $venv = Join-Path $runtime 'venv'
    py -3.12 -m venv $venv
    if ($LASTEXITCODE -ne 0) { throw 'Python 3.12 could not create the backup environment.' }
    $python = Join-Path $venv 'Scripts/python.exe'
    & $python -m pip install --upgrade --no-cache-dir $root
    if ($LASTEXITCODE -ne 0) { throw 'Could not install the backup worker.' }
    & $python -I -m bsmac_converter.player_backup --help | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Backup worker import check failed.' }
}
Assert-GameClosed
$rollback = Join-Path $game ('Compatibility-Rollback/pc-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $rollback -Force | Out-Null
$applied = @()
try {
    foreach ($name in $mods) {
        $target = Join-Path $plugins "$name.dll"
        $source = Join-Path $prepared "$name.dll"
        $backup = Join-Path $rollback "$name.dll"
        $temp = Join-Path $plugins ('.' + [Guid]::NewGuid().ToString('N') + '.tmp')
        try {
            Copy-Item -LiteralPath $source -Destination $temp
            $digest = (Get-FileHash -LiteralPath $source).Hash
            if ($digest -ne (Get-FileHash -LiteralPath $temp).Hash) { throw 'Staged copy mismatch.' }
            if ($previous.ContainsKey($name)) {
                if ($previous[$name] -ne (Get-FileHash -LiteralPath $target).Hash) { throw "$name changed during staging." }
                [IO.File]::Replace($temp, $target, $backup)
            } else {
                [IO.File]::Move($temp, $target)
            }
            $applied += [PSCustomObject]@{target=$target; backup=$backup; sha256=$digest; original=$previous[$name]}
            if ((Get-FileHash -LiteralPath $target).Hash -ne $digest) { throw 'Installed copy mismatch.' }
        } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp } }
    }
    ConvertTo-Json -InputObject $applied | Set-Content -LiteralPath (Join-Path $rollback 'receipt.json') -Encoding UTF8
    if (($mods -contains 'PlayerBackup') -and -not (Test-Path -LiteralPath $marker)) {
        [IO.File]::WriteAllText($marker, '1.40.8')
    }
} catch {
    foreach ($entry in $applied) {
        if ((Get-FileHash -LiteralPath $entry.target).Hash -ne $entry.sha256) { continue }
        if ($entry.original) { [IO.File]::Replace($entry.backup, $entry.target, $null) }
        else { [IO.File]::Move($entry.target, ($entry.backup + '.failed')) }
    }
    throw
}
Write-Output "Installed $($mods -join ', '). Receipt and previous DLLs in $rollback"
