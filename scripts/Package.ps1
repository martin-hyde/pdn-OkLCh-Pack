param(
    [ValidateSet('All', 'ChromaHue', 'OkLevels', 'OkCurves')][string] $Plugin = 'All',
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
    @{ Project = 'OkCurves'; Name = 'okCurves'; Runtime = '' }
)
$selected = @($definitions | Where-Object { $Plugin -eq 'All' -or $_.Project -eq $Plugin })
$entries = @()
foreach ($item in $selected) {
    $runtime = Join-Path $root "$($item.Project)/bin/Release/net11.0-windows/$($item.Runtime)"
    $entries += @{ Source = Join-Path $runtime "$($item.Name).dll"; Name = "$($item.Name)/$($item.Name).dll" }
    $entries += @{ Source = Join-Path $root "$($item.Project)/INSTALL.txt"; Name = "$($item.Name)/INSTALL.txt" }
    if ($item.Project -ne 'OkCurves') {
        $entries += @{ Source = Join-Path $root "$($item.Project)/THIRD-PARTY-NOTICES.txt"; Name = "$($item.Name)/THIRD-PARTY-NOTICES.txt" }
    }
    $entries += @{ Source = Join-Path $root 'LICENSE.md'; Name = "$($item.Name)/LICENSE.md" }
}
if ($Plugin -eq 'All') {
    $entries += @{ Source = Join-Path $root 'INSTALL.txt'; Name = 'INSTALL.txt' }
    $defaultName = 'OkLCh-Pack-v0.5.3-win-x64.7z'
} else {
    [xml] $project = Get-Content -LiteralPath (Join-Path $root "$Plugin/$Plugin.csproj") -Raw
    $version = [string] $project.Project.PropertyGroup.Version
    $defaultName = "$($selected[0].Name)-v$version-win-x64.7z"
}
if (-not $OutputPath) { $OutputPath = Join-Path $root "dist/$defaultName" }
if (-not [IO.Path]::IsPathRooted($OutputPath)) { $OutputPath = Join-Path $root $OutputPath }
$output = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($output) -ne '.7z') { throw 'OutputPath must use the .7z extension.' }
# Validate every input before staging or replacing an existing package.
foreach ($entry in $entries) {
    if (-not (Test-Path -LiteralPath $entry.Source -PathType Leaf)) { throw "Missing package input: $($entry.Source)" }
    if ([IO.Path]::GetFullPath($entry.Source) -eq $output) { throw 'Output cannot replace a package input.' }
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
Move-Item -LiteralPath $temporary -Destination $output -Force
Get-FileHash -LiteralPath $output -Algorithm SHA256
