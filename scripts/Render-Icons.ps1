param([string] $InkscapePath = 'C:\Program Files\Inkscape\bin\inkscape.com')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path -LiteralPath $InkscapePath -PathType Leaf)) {
    $InkscapePath = (Get-Command inkscape -ErrorAction Stop).Source
}
$profile = $env:INKSCAPE_PROFILE_DIR
try {
    $env:INKSCAPE_PROFILE_DIR = Join-Path $root '.build-tools/inkscape'
    New-Item -ItemType Directory -Path $env:INKSCAPE_PROFILE_DIR -Force | Out-Null
    foreach ($icon in @(@('ChromaHue', 'ChromaHue'), @('OkLevels', 'okLevels'), @('OkCurves', 'okCurves'))) {
        $source = Join-Path $root "$($icon[0])/$($icon[1]).svg"
        $output = Join-Path $root "$($icon[0])/$($icon[1]).png"
        & $InkscapePath $source --export-type=png --export-width=32 --export-height=32 "--export-filename=$output"
        if ($LASTEXITCODE -ne 0) { throw "Icon render failed: $source" }
    }
    $preview = Join-Path $root 'assets/icons-preview.svg'
    & $InkscapePath $preview --export-type=png "--export-filename=$(Join-Path $root 'assets/icons-preview.png')"
    if ($LASTEXITCODE -ne 0) { throw 'Icon preview render failed.' }
} finally { $env:INKSCAPE_PROFILE_DIR = $profile }
