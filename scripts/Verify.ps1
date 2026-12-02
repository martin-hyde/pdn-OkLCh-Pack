param(
    [string] $DotNetPath = 'dotnet',
    [string] $PaintNetDirectory,
    [switch] $SkipBuild
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Invoke-DotNet([string[]] $Arguments) {
    & $DotNetPath @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
}
Push-Location $root
$readyToRun = $env:DOTNET_ReadyToRun
$chromaGpu = $env:CHROMAHUE_GPU_CHECK
$chromaBenchmark = $env:CHROMAHUE_BENCHMARK
$levelsGpu = $env:OKLEVELS_GPU_CHECK
try {
    foreach ($name in @('ChromaHue', 'OkLevels', 'OkCurves', 'OkBalance', 'LightnessContrast', 'OkBW')) {
        if (-not $SkipBuild) { Invoke-DotNet @('build', "$name/$name.csproj", '-c', 'Release', '-p:BundlePlugin=true') }
        Invoke-DotNet @('run', '--project', "$name/Checks", '-c', 'Release')
    }
    if ($PaintNetDirectory) {
        $PaintNetDirectory = [IO.Path]::GetFullPath($PaintNetDirectory)
        $env:DOTNET_ReadyToRun = '0'
        $env:CHROMAHUE_GPU_CHECK = $null
        $env:CHROMAHUE_BENCHMARK = $null
        $env:OKLEVELS_GPU_CHECK = $null
        foreach ($item in @(@('ChromaHue', 'ChromaHue', 'CHROMAHUE_GPU_CHECK'), @('OkLevels', 'okLevels', 'OKLEVELS_GPU_CHECK'))) {
            $plugin = (Resolve-Path "$($item[0])/bin/Release/net11.0-windows/bundled/$($item[1]).dll").Path
            $arguments = @('run', '--project', "$($item[0])/HostChecks", '-c', 'Release', '-p:UseBundledPlugin=true', '--', $PaintNetDirectory, "$($item[0])/artifacts", $plugin)
            Invoke-DotNet $arguments
            [Environment]::SetEnvironmentVariable($item[2], '1', 'Process')
            Invoke-DotNet $arguments
            [Environment]::SetEnvironmentVariable($item[2], $null, 'Process')
        }
        Invoke-DotNet @('run', '--project', 'OkCurves/HostChecks', '-c', 'Release', '--', $PaintNetDirectory, 'OkCurves/artifacts')
        Invoke-DotNet @('run', '--project', 'OkBalance/HostChecks', '-c', 'Release', '--', $PaintNetDirectory, 'OkBalance/artifacts')
        Invoke-DotNet @('run', '--project', 'LightnessContrast/HostChecks', '-c', 'Release', '--', $PaintNetDirectory, 'LightnessContrast/artifacts')
        Invoke-DotNet @('run', '--project', 'OkBW/HostChecks', '-c', 'Release', '--', $PaintNetDirectory, 'OkBW/artifacts')
    }
} finally {
    $env:DOTNET_ReadyToRun = $readyToRun
    $env:CHROMAHUE_GPU_CHECK = $chromaGpu
    $env:CHROMAHUE_BENCHMARK = $chromaBenchmark
    $env:OKLEVELS_GPU_CHECK = $levelsGpu
    Pop-Location
}
