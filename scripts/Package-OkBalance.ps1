# Compatibility entry point: okBalance ships in the combined six-plugin pack.
param(
    [string] $OutputPath,
    [string] $SevenZipPath = 'C:\Program Files\7-Zip\7z.exe'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Package.ps1') @PSBoundParameters
