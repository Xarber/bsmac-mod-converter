# SPDX-License-Identifier: AGPL-3.0-only
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [switch]$ReplaceExisting
)
& (Join-Path $PSScriptRoot 'install-windows.ps1') -GameDirectory $GameDirectory -Mods PlayerBackup -ReplaceExisting:$ReplaceExisting
