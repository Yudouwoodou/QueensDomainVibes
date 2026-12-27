<#
.SYNOPSIS
Copies the QueensDomainVibes Lua mod into the game's UE4SS Mods folder, or removes it.

.DESCRIPTION
Only the folder Mods\QueensDomainVibes is written or removed. UE4SS settings, mods.txt and other
mods are never touched. Installing again overwrites the mod's files, including settings.lua.

.EXAMPLE
.\tools\Install.ps1

.EXAMPLE
.\tools\Install.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [Parameter()]
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\QueensDomain",

    [Parameter()]
    [switch]$Uninstall
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ModName = "QueensDomainVibes"

function Stop-WithError {
    param([string]$Message)
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

if ([string]::IsNullOrWhiteSpace($GameDir) -or -not (Test-Path -LiteralPath $GameDir -PathType Container)) {
    Stop-WithError "Game folder not found: '$GameDir'. Pass -GameDir '<path>'."
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath

$BinDir = Join-Path $GameDir "QueensDomain\Binaries\Win64"
$ModsDir = Join-Path $BinDir "ue4ss\Mods"
$TargetDir = Join-Path $ModsDir $ModName

if (-not (Test-Path -LiteralPath (Join-Path $BinDir "QueensDomain-Win64-Shipping.exe") -PathType Leaf)) {
    Stop-WithError "'$GameDir' is not a Queen's Domain install: QueensDomain-Win64-Shipping.exe was not found."
}
if (-not (Test-Path -LiteralPath (Join-Path $BinDir "ue4ss\UE4SS.dll") -PathType Leaf) -or
    -not (Test-Path -LiteralPath $ModsDir -PathType Container)) {
    Stop-WithError "UE4SS was not found in '$BinDir\ue4ss'. Install UE4SS first."
}

# A link here would make the script write to, or delete from, somewhere else.
if (Test-Path -LiteralPath $TargetDir) {
    $existing = Get-Item -LiteralPath $TargetDir -Force
    if (-not $existing.PSIsContainer -or ($existing.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        Stop-WithError "'$TargetDir' is a file or a link, not a normal folder. Remove it yourself, then try again."
    }
}

try {
    if ($Uninstall) {
        if (Test-Path -LiteralPath $TargetDir) {
            Remove-Item -LiteralPath $TargetDir -Recurse -Force
            Write-Host "Removed: $TargetDir"
        }
        else {
            Write-Host "Nothing to remove: '$TargetDir' does not exist."
        }
        exit 0
    }

    $SourceDir = Join-Path (Split-Path -Parent $PSScriptRoot) "lua\$ModName"
    if (-not (Test-Path -LiteralPath (Join-Path $SourceDir "Scripts\main.lua") -PathType Leaf)) {
        Stop-WithError "Mod files not found in '$SourceDir'."
    }

    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
    Get-ChildItem -LiteralPath $SourceDir -Force | Copy-Item -Destination $TargetDir -Recurse -Force
    Write-Host "Installed: $TargetDir"
    Write-Host "Restart the game if it is running."
}
catch {
    Stop-WithError $_.Exception.Message
}
