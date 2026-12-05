param(
    [string] $OutputPath,
    [string] $SevenZipPath = 'C:\Program Files\7-Zip\7z.exe'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path -LiteralPath $SevenZipPath -PathType Leaf)) {
    $SevenZipPath = (Get-Command 7z -ErrorAction Stop).Source
}
$definitions = @(
    @{ Project = 'ChromaHue'; Name = 'ChromaHue'; Runtime = 'bundled' },
    @{ Project = 'OkLevels'; Name = 'okLevels'; Runtime = 'bundled' },
    @{ Project = 'OkCurves'; Name = 'okCurves'; Runtime = 'bundled' },
    @{ Project = 'OkBalance'; Name = 'okBalance'; Runtime = 'bundled' },
    @{ Project = 'LightnessContrast'; Name = 'LightnessContrast'; Runtime = 'bundled' },
    @{ Project = 'OkBW'; Name = 'OkBW'; Runtime = 'bundled' },
    @{ Project = 'OkTransparency'; Name = 'okTransparency'; Runtime = 'bundled' },
    @{ Project = 'OkReplace'; Name = 'okReplace'; Runtime = 'bundled' }
)
$entries = @()
$versions = @()
foreach ($item in $definitions) {
    [xml] $project = Get-Content -LiteralPath (Join-Path $root "$($item.Project)/$($item.Project).csproj") -Raw
    $versions += [string] $project.Project.PropertyGroup.Version
    $runtime = Join-Path $root "$($item.Project)/bin/Release/net11.0-windows/$($item.Runtime)"
    $entries += @{ Source = Join-Path $runtime "$($item.Name).dll"; Name = "OkLCh-Pack/$($item.Name).dll" }
}
if (@($versions | Select-Object -Unique).Count -ne 1) {
    throw 'All plugin projects must have the same release version.'
}
$entries += @{ Source = Join-Path $root 'INSTALL.txt'; Name = 'Install.txt' }
$entries += @{ Source = Join-Path $root 'LICENSE.md'; Name = 'license.txt' }
$entries += @{ Source = Join-Path $root 'Thirdpartynotices.txt'; Name = 'Thirdpartynotices.txt' }
$defaultName = "OkLCh-Pack-v$($versions[0])-win-x64.7z"
if (-not $OutputPath) { $OutputPath = Join-Path $root "dist/$defaultName" }
if (-not [IO.Path]::IsPathRooted($OutputPath)) { $OutputPath = Join-Path $root $OutputPath }
$output = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($output) -ne '.7z') { throw 'OutputPath must use the .7z extension.' }
# Validate every input before staging or replacing an existing package.
foreach ($entry in $entries) {
    if (-not (Test-Path -LiteralPath $entry.Source -PathType Leaf)) { throw "Missing package input: $($entry.Source)" }
    if ([IO.Path]::GetFullPath($entry.Source) -eq $output) { throw 'Output cannot replace a package input.' }
    if ([IO.Path]::GetExtension($entry.Source) -eq '.dll') {
        $builtVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($entry.Source).ProductVersion.Split('+')[0]
        if ($builtVersion -ne $versions[0]) { throw "Rebuild stale package input: $($entry.Source) (expected $($versions[0]), found $builtVersion)." }
    }
}
$stage = Join-Path $root ('.build-tools/package-' + [Guid]::NewGuid().ToString('N'))
foreach ($entry in $entries) {
    $target = Join-Path $stage $entry.Name
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath $entry.Source -Destination $target
}
New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
$temporary = Join-Path $stage 'package.7z'
Push-Location $stage
try {
    # Explicit allowlist also avoids accidentally including stale files on repackaging.
    & $SevenZipPath a -t7z -mx=9 $temporary @($entries.Name) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw '7-Zip packaging failed.' }
    & $SevenZipPath t $temporary | Out-Host
    if ($LASTEXITCODE -ne 0) { throw '7-Zip archive verification failed.' }
} finally { Pop-Location }
[IO.File]::Move($temporary, $output, $true)
Get-FileHash -LiteralPath $output -Algorithm SHA256
