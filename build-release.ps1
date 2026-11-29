# Builds dist\ClueTempoMod-<version>.zip, the download for users. Needs the .NET SDK and a
# game folder with the files BepInEx generated (see README).
param([string]$GameDir)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$plugin = Get-Content -LiteralPath "$root\Plugin.cs" -Raw
$version = [regex]::Match($plugin, 'BepInPlugin\("[^"]+",\s*"[^"]+",\s*"([^"]+)"\)').Groups[1].Value
if (-not $version) { throw 'No version found in Plugin.cs' }

$build = @('build', "$root\ClueTempoMod.csproj", '-c', 'Release', '--no-incremental', '--nologo', '-v', 'q',
    "-p:Version=$version")
if ($GameDir) { $build += "-p:GameDir=$GameDir" }
& dotnet @build
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

$name = "ClueTempoMod-$version"
$stage = "$root\dist\$name"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Path "$stage\files" | Out-Null

# Only this mod's own files are shipped: no game files and no mod loader.
$texts = @{
    'Install.cmd'   = 'Install.cmd'
    'Uninstall.cmd' = 'Uninstall.cmd'
    'INSTALL.txt'   = 'INSTALL.txt'
    'common.ps1'    = 'files\common.ps1'
    'install.ps1'   = 'files\install.ps1'
    'uninstall.ps1' = 'files\uninstall.ps1'
}
foreach ($source in $texts.Keys) {
    # Windows line endings, which cmd.exe needs.
    $text = (Get-Content -LiteralPath "$root\release\$source" -Raw) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText("$stage\$($texts[$source])", $text.Replace('{VERSION}', $version),
        [Text.Encoding]::ASCII)
}
$license = (Get-Content -LiteralPath "$root\LICENSE.md" -Raw) -replace "`r?`n", "`r`n"
[IO.File]::WriteAllText("$stage\LICENSE.txt", $license, [Text.Encoding]::ASCII)
Copy-Item -LiteralPath "$root\bin\Release\net6.0\ClueTempoMod.dll" -Destination "$stage\files"

# A public file must not carry local paths or the account name.
$bytes = [IO.File]::ReadAllBytes("$stage\files\ClueTempoMod.dll")
$content = [Text.Encoding]::ASCII.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
if ($content -match '[a-z]:\\Users\\' -or $content -match [regex]::Escape($env:USERNAME)) {
    throw 'The DLL contains a local path or the user name'
}

$zip = "$root\dist\$name.zip"
Compress-Archive -Path "$stage\*" -DestinationPath $zip -Force
"$zip"
"SHA-256 $((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash)"
