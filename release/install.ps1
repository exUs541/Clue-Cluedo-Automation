# Installs Cluedo Tempo Mod into the Steam game. Run it through Install.cmd.
#   -GameDir     game folder, if it is not found automatically
#   -SteamDir    Steam folder, if it is not the registered one
#   -BepInExZip  an already downloaded copy of the BepInEx archive
#   -Yes         do not ask anything
param(
    [string]$GameDir,
    [string]$SteamDir,
    [string]$BepInExZip,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'  # the progress bar slows downloads badly
. (Join-Path $PSScriptRoot 'common.ps1')

# BepInEx 6.0.0-be.793, the build this mod is tested with, from the official build server.
$BepInExUrl = 'https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
$BepInExSha256 = '5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4'

try {
    Write-Host 'Cluedo Tempo Mod - installer'
    Write-Host ''

    if (-not $GameDir) { $GameDir = Find-GameDir $SteamDir }
    if (-not $GameDir -and -not $Yes) {
        Write-Host 'Clue/Cluedo (Steam) was not found automatically.'
        $GameDir = "$(Read-Host 'Game folder (leave empty to cancel)')".Trim('" ')
    }
    if (-not (Test-GameDir $GameDir)) {
        throw 'No Clue/Cluedo installation found. Install the game through Steam first.'
    }
    Assert-GameClosed

    $source = Join-Path $PSScriptRoot 'ClueTempoMod.dll'
    if (-not (Test-Path -LiteralPath $source)) { throw 'ClueTempoMod.dll is missing. Extract the whole zip first.' }

    $loader = [IO.Path]::Combine($GameDir, 'BepInEx\core\BepInEx.Unity.IL2CPP.dll')
    $hasLoader = Test-Path -LiteralPath $loader
    if (-not $hasLoader -and (Test-Path -LiteralPath ([IO.Path]::Combine($GameDir, 'winhttp.dll')))) {
        throw 'The game folder already contains winhttp.dll, probably from another mod loader. Remove that loader first.'
    }

    Write-Host "Game folder: $GameDir"
    if ($hasLoader) {
        Write-Host 'BepInEx is already installed and stays as it is.'
    }
    else {
        Write-Host 'BepInEx 6.0.0-be.793 (the mod loader, about 33 MB) comes from builds.bepinex.dev.'
    }
    Write-Host 'Mods may be against the terms of use of the game. Use at your own risk.'
    if (-not $Yes -and "$(Read-Host 'Install now? (y/n)')" -notmatch '^\s*y') {
        Write-Host 'Cancelled. Nothing was changed.'
        exit 2
    }

    if (-not $hasLoader) {
        $work = Join-Path ([IO.Path]::GetTempPath()) ('ClueTempoMod-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $work | Out-Null
        try {
            if (-not $BepInExZip) {
                $BepInExZip = Join-Path $work 'BepInEx.zip'
                Write-Host 'Downloading BepInEx...'
                [Net.ServicePointManager]::SecurityProtocol =
                    [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                Invoke-WebRequest -Uri $BepInExUrl -OutFile $BepInExZip -UseBasicParsing
            }
            if ((Get-FileHash -LiteralPath $BepInExZip -Algorithm SHA256).Hash -ne $BepInExSha256) {
                throw 'The BepInEx archive does not match its expected checksum. Nothing was installed.'
            }
            Expand-Archive -LiteralPath $BepInExZip -DestinationPath $GameDir -Force
        }
        finally {
            Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    # An earlier uninstall may have switched the loader off.
    if (Set-LoaderEnabled $GameDir $true) { Write-Host 'BepInEx was switched off and is on again.' }

    $target = [IO.Path]::Combine($GameDir, "BepInEx\plugins\$PluginName")
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Force
    Unblock-File -LiteralPath (Join-Path $target 'ClueTempoMod.dll')

    Write-Host ''
    Write-Host 'Installed. Start the game through Steam.' -ForegroundColor Green
    Write-Host 'The first start takes a few minutes and needs internet: BepInEx prepares its files.'
    Write-Host 'An overlay in the top left corner of the game shows that the mod runs.'
    exit 0
}
catch {
    Write-Host ''
    Write-Host "Installation failed: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.Exception -is [UnauthorizedAccessException]) {
        Write-Host 'Try again: right-click Install.cmd and choose "Run as administrator".'
    }
    exit 1
}
