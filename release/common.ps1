# Shared by install.ps1 and uninstall.ps1.
$AppId = '2506480'
$PluginName = 'ClueTempoMod'

function Test-GameDir([string]$dir) {
    if (-not $dir) { return $false }
    return (Test-Path -LiteralPath ([IO.Path]::Combine($dir, 'ClueCluedo.exe'))) -and
        (Test-Path -LiteralPath ([IO.Path]::Combine($dir, 'GameAssembly.dll')))
}

# Looks through all Steam libraries for the game. Returns $null if it is not installed.
function Find-GameDir([string]$steam) {
    if (-not $steam) {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    }
    if (-not $steam) {
        $steam = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
    }
    if (-not $steam -or -not (Test-Path -LiteralPath $steam)) { return $null }

    $libraries = @($steam)
    $list = [IO.Path]::Combine($steam, 'steamapps\libraryfolders.vdf')
    if (Test-Path -LiteralPath $list) {
        $text = Get-Content -LiteralPath $list -Raw -Encoding UTF8
        foreach ($match in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
            $libraries += $match.Groups[1].Value.Replace('\\', '\')
        }
    }

    # [IO.Path]::Combine, because a library may be on a drive that is not connected.
    foreach ($library in $libraries) {
        $manifest = [IO.Path]::Combine($library, "steamapps\appmanifest_$AppId.acf")
        if (-not (Test-Path -LiteralPath $manifest)) { continue }
        $text = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8
        $name = [regex]::Match($text, '"installdir"\s+"([^"]+)"').Groups[1].Value
        if (-not $name) { continue }
        $dir = [IO.Path]::Combine($library, "steamapps\common\$name")
        if (Test-GameDir $dir) { return [IO.Path]::GetFullPath($dir) }
    }
    return $null
}

function Assert-GameClosed {
    if (Get-Process -Name 'ClueCluedo' -ErrorAction SilentlyContinue) {
        throw 'The game is running. Close it and start this again.'
    }
}

# Switches the mod loader on or off. Returns $true if that changed the file.
function Set-LoaderEnabled([string]$gameDir, [bool]$enabled) {
    $file = [IO.Path]::Combine($gameDir, 'doorstop_config.ini')
    if (-not (Test-Path -LiteralPath $file)) { return $false }
    $text = [IO.File]::ReadAllText($file)
    $value = if ($enabled) { 'true' } else { 'false' }
    $new = [regex]::Replace($text, '(?m)^(enabled\s*=\s*)(true|false)', "`${1}$value")
    if ($new -ceq $text) { return $false }
    [IO.File]::WriteAllText($file, $new)
    return $true
}
