# SPDX-License-Identifier: AGPL-3.0-only
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [ValidateSet('MultiplayerCosmetics','PhysicalKeyboard','NativeAvatarRenderer','PlayerBackup')]
    [string[]]$Mods = @('MultiplayerCosmetics','PhysicalKeyboard','NativeAvatarRenderer','PlayerBackup'),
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
$usesHarmony = $mods -contains 'MultiplayerCosmetics' -or $mods -contains 'PhysicalKeyboard'
if ($mods -contains 'PlayerBackup' -or $usesHarmony) { Assert-GameFile 'Plugins/BSML.dll' }
if ($mods -contains 'NativeAvatarRenderer') { Assert-GameFile 'Plugins/SiraUtil.dll' }
if ($usesHarmony) { Assert-GameFile 'Libs/0Harmony.dll' }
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
$hashes = $null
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
$workerChanged = $false
$priorWorker = $null
if ($mods -contains 'PlayerBackup') {
    # Install only the standard-library backup worker. No Mac or UnityPy dependencies.
    $venv = Join-Path $runtime 'venv'
    $python = Join-Path $venv 'Scripts/python.exe'
    if (-not (Test-Path -LiteralPath $python)) {
        if (Test-Path -LiteralPath $venv) { throw "Incomplete Python environment at $venv. Preserve it before reinstalling." }
        $command = Get-Command 'python.exe' -ErrorAction SilentlyContinue
        $ready = $false
        if ($command -and $command.Source -notmatch 'WindowsApps\\python.exe$') {
            & $command.Source -I -c 'import sys; sys.exit(sys.version_info[:2] != (3,12))'
            $ready = $LASTEXITCODE -eq 0
        }
        if ($ready) { & $command.Source -I -m venv --without-pip $venv }
        elseif (Get-Command 'py.exe' -ErrorAction SilentlyContinue) { py.exe -3.12 -I -m venv --without-pip $venv }
        else { throw 'Player Backup needs Python 3.12 on PATH or the Python launcher.' }
        if ($LASTEXITCODE -ne 0) { throw 'Python 3.12 could not create the backup environment.' }
    }
    & $python -I -c 'import sys; sys.exit(sys.version_info[:2] != (3,12) or sys.prefix == sys.base_prefix)'
    if ($LASTEXITCODE -ne 0) { throw 'Player Backup needs an isolated Python 3.12 worker.' }
    $worker = Join-Path $venv 'Lib/site-packages/bsmac_converter'
    $next = Join-Path $runtime ('stage-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $next | Out-Null
    $modules = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'windows-worker.json') | ConvertFrom-Json
    foreach ($module in $modules) {
        if ($module -notmatch '^[a-z_]+\.py$') { throw 'Unexpected backup worker filename.' }
        $inputFile = Join-Path $root "implementation/python/bsmac_converter/$module"
        $digest = (Get-FileHash -LiteralPath $inputFile).Hash
        if ($hashes -and $hashes.worker.$module -ne $digest) { throw "$module integrity check failed." }
        Copy-Item -LiteralPath $inputFile -Destination $next
        if ((Get-FileHash -LiteralPath (Join-Path $next $module)).Hash -ne $digest) { throw 'Worker copy mismatch.' }
    }
}
Assert-GameClosed
$rollback = Join-Path $game ('Compatibility-Rollback/pc-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $rollback -Force | Out-Null
$applied = @()
try {
    if ($mods -contains 'PlayerBackup') {
        if (Test-Path -LiteralPath $worker) {
            $priorWorker = Join-Path $runtime ('previous-' + (Split-Path -Leaf $rollback))
            [IO.Directory]::Move($worker, $priorWorker)
        }
        [IO.Directory]::Move($next, $worker)
        $workerChanged = $true
        & $python -I -X utf8 -m bsmac_converter.player_backup --help | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Backup worker import check failed.' }
        & $python -I -X utf8 -c 'import bsmac_converter.backup_downloads, bsmac_converter.player_exports'
        if ($LASTEXITCODE -ne 0) { throw 'Restore worker import check failed.' }
        Assert-GameClosed
    }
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
    if ($workerChanged) { [IO.Directory]::Move($worker, $next) }
    if ($priorWorker -and (Test-Path -LiteralPath $priorWorker) -and -not (Test-Path -LiteralPath $worker)) {
        [IO.Directory]::Move($priorWorker, $worker)
    }
    foreach ($entry in $applied) {
        if ((Get-FileHash -LiteralPath $entry.target).Hash -ne $entry.sha256) { continue }
        if ($entry.original) { [IO.File]::Replace($entry.backup, $entry.target, $null) }
        else { [IO.File]::Move($entry.target, ($entry.backup + '.failed')) }
    }
    throw
}
Write-Output "Installed $($mods -join ', '). Receipt and previous DLLs in $rollback"
