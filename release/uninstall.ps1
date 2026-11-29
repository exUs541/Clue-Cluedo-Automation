# Removes Cluedo Tempo Mod. Run it through Uninstall.cmd.
#   -GameDir   game folder, if it is not found automatically
#   -SteamDir  Steam folder, if it is not the registered one
#   -Yes       do not ask anything
param(
    [string]$GameDir,
    [string]$SteamDir,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

try {
    Write-Host 'Cluedo Tempo Mod - uninstaller'
    Write-Host ''

    if (-not $GameDir) { $GameDir = Find-GameDir $SteamDir }
    if (-not $GameDir -and -not $Yes) {
        # Also covers a game that Steam has already removed: the mod files stay behind.
        Write-Host 'Clue/Cluedo (Steam) was not found automatically.'
        $GameDir = "$(Read-Host 'Game folder (leave empty to cancel)')".Trim('" ')
    }
    $plugins = if ($GameDir) { [IO.Path]::Combine($GameDir, 'BepInEx\plugins') }
    $folder = if ($plugins) { [IO.Path]::Combine($plugins, $PluginName) }
    if (-not $folder -or -not (Test-Path -LiteralPath $folder)) {
        Write-Host 'The mod is not installed there. Nothing was changed.'
        exit 0
    }
    Assert-GameClosed

    Write-Host "Game folder: $GameDir"
    if (-not $Yes -and "$(Read-Host 'Remove the mod? (y/n)')" -notmatch '^\s*y') {
        Write-Host 'Cancelled. Nothing was changed.'
        exit 2
    }

    $dll = Join-Path $folder 'ClueTempoMod.dll'
    if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
    if (-not (Get-ChildItem -LiteralPath $folder -Force)) { Remove-Item -LiteralPath $folder }
    Write-Host 'The mod is removed.' -ForegroundColor Green

    # Without the crash fix in this mod, BepInEx can crash the game during matches.
    if (@(Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter *.dll).Count -eq 0) {
        if (Set-LoaderEnabled $GameDir $false) {
            Write-Host 'BepInEx is switched off, so the game starts unmodified.'
        }
    }
    else {
        Write-Host 'Other mods are installed, so BepInEx stays on.'
        Write-Host 'Note: without this mod the game may crash during matches while BepInEx is on.'
    }
    exit 0
}
catch {
    Write-Host ''
    Write-Host "Uninstall failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
