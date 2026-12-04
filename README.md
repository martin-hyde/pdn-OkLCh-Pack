# OkLCh Pack

Six perceptual color adjustments for paint.net.

![Chroma / Hue](ChromaHue/ChromaHue.png) **[Chroma / Hue](ChromaHue/README.md)** rotates Oklch hue and adjusts chroma, vibrance, and lightness.

![okLevels](OkLevels/okLevels.png) **[okLevels](OkLevels/README.md)** provides Oklab, encoded RGB, and linear RGB levels, with histograms, Auto, softness, and split gamma.

![okCurves](OkCurves/okCurves.png) **[okCurves](OkCurves/README.md)** provides ten perceptual transfer maps, Bézier and linear curves, a pencil tool, histograms, and presets.

![okBalance](OkBalance/okBalance.png) **[okBalance](OkBalance/README.md)** adds independent shadow, midtone, and highlight color wheels, separate lightness offsets, smooth tonal overlap, and adjustable strength. Advanced controls include tonal boundaries, a weighting graph, and signed a/b entry.

![Lightness / Contrast](LightnessContrast/LightnessContrast.png) **[Lightness / Contrast](LightnessContrast/README.md)** adds a quick two-slider adjustment with additive Oklab lightness or linear-light exposure, plus fixed-pivot contrast.

![okB&W](OkBW/OkBW.png) **[okB&W](OkBW/README.md)** converts to Oklab grayscale with eight smooth hue weightings, chroma weighting, editable color-filter presets, and global lightness and contrast.

The stable **2.0.0** release bundles all six adjustments. The current **2.1.0-preview.1** source migrates all six to a shared linear-scRGB GPU pipeline. The dialogs share Fluent-style buttons, compact number boxes, typography, and circular slider thumbs while retaining paint.net's dialog framework and theme. Arrow keys wrap bounded numeric fields and sliders between their usable limits: stepping down from −180° in Chroma / Hue goes to +180°. Home/End select slider endpoints; typed values, spinner buttons, and mouse dragging retain their normal limits. Spatial graph and wheel navigation remains constrained to the graph or wheel.

Version **2.0.0** expands the pack from three to six adjustments. Download the combined `.7z` archive from [Releases](https://github.com/martin-hyde/pdn-OkLCh-Pack/releases/tag/v2.0.0).

## Requirements

- paint.net **5.2 or newer**
- Windows **x64** (Intel/AMD)

No .NET SDK or separate ComputeSharp installation is needed to use the plugins.

## Installation

1. Download [OkLCh-Pack-v2.0.0-win-x64.7z](https://github.com/martin-hyde/pdn-OkLCh-Pack/releases/download/v2.0.0/OkLCh-Pack-v2.0.0-win-x64.7z).
2. Close paint.net and extract the archive with 7-Zip.
3. Copy the **OkLCh-Pack** folder into paint.net's **Effects** folder, usually `C:\Program Files\paint.net\Effects`. The classic installation also supports `Documents\paint.net App Files\Effects` without administrator access.
4. Restart paint.net. Open **Adjustments → Chroma / Hue**, **Adjustments → okLevels**, or **Adjustments → okCurves**. Version 2.0.0 also provides **Adjustments → okBalance**, **Adjustments → Lightness / Contrast**, and **Adjustments → okB&W**.

The current source builds an archive containing:

```text
OkLCh-Pack/
    ChromaHue.dll
    okLevels.dll
    okCurves.dll
    okBalance.dll
    LightnessContrast.dll
    OkBW.dll
Install.txt
license.txt
Thirdpartynotices.txt
```

Only the `OkLCh-Pack` folder goes into `Effects`. Icons are embedded in the DLLs. Keep the installation and license texts for reference. GitHub's automatic source archives are for building, rather than installation.

When upgrading from a preview, remove the previous `ChromaHue`, `okLevels`, and `okCurves` plugin folders, or their loose DLLs, from your Effects locations before installing the pack. This avoids loading duplicate versions. For later updates, replace the existing `OkLCh-Pack` folder while paint.net is closed.

## Color handling

All six adjustments use GPU rendering with straight alpha and Float32 shaders. Normal BGRA32 sRGB, Display P3, and scRGB documents use paint.net's automatic scRGB color conversion. Higher-precision formats and custom profiles retain a raw working-space identity path, with shared conversion wrappers around adjusted output. This avoids imposing a color-profile round trip on their neutral settings.

okB&W converts color to grayscale at its defaults; existing grays remain neutral. The other adjustments have a neutral bypass. The adjustment and gamut policies remain SDR/sRGB: scRGB transport does not make the gamut mapper HDR or document-gamut aware. Alpha is preserved. Histogram and gamut analysis captures floating-point scRGB source data and uses CPU reference math; the readouts remain estimates.

The preview passes offscreen WARP shader/reference and dialog checks. Real-hardware preview latency, driver behavior, and the full in-editor workflow still require validation before a stable release.

## Building

Requires Windows and the **.NET 11 SDK**. Dependencies are pinned to Paint.NET.Plugin.SDK 5.2.0 and ComputeSharp.D2D1 3.2.0.

From the repository root:

```powershell
./scripts/Verify.ps1 -PaintNetDirectory 'C:\Program Files\paint.net'
./scripts/Package.ps1
```

Verification builds all six release DLLs, runs the numeric checks, and tests the dialogs and renderers against the installed paint.net public runtime. Omitting `-PaintNetDirectory` runs builds and numeric checks only. `-DotNetPath` accepts another .NET 11 executable. UI artifacts go in each project's ignored `artifacts` directory. Offscreen shader checks use WARP; see [Chroma / Hue performance measurements](ChromaHue/docs/performance.md) for their scope.

All six projects retain their plugin/UI code, trim only ComputeSharp, and merge it into one DLL per plugin in `bin/Release/net11.0-windows/bundled`. The known framework linker annotation warning IL2094 does not trim WinForms or plugin code.

okLevels also packs its complete shader bytecode into a Brotli-compressed resource at build time and unpacks it once at runtime. Its build-only shader compiler and Roslyn dependencies are excluded from the release. This lowers its installed DLL size while preserving the original shader and linking data.

The packaging script uses 7-Zip, checks that all project versions match, includes only the nine installation/legal files listed above, and tests the archive before replacing its destination. Output goes in `dist/`. `-OutputPath` accepts another `.7z` filename and `-SevenZipPath` accepts another 7-Zip executable. No SDK assemblies, test binaries, debug symbols, or build tools are distributed.

All six dialogs share their Fluent styling, compact number boxes, and keyboard stepping as linked source. Lightness / Contrast and okB&W also share the Oklab tonal function and buffered slider control. Legacy CPU renderers are retained in the test harnesses as independent references. okCurves uploads exact curve-segment coefficients and refreshes its GPU table only when the curve data changes. Each plugin contains its own compiled copy, so no additional shared runtime DLL is needed.

The matching icons are authored as SVG vectors alongside each project, with embedded 32×32 PNG exports. Edit the SVGs and run `./scripts/Render-Icons.ps1` to regenerate the PNGs with Inkscape.

## License

Source and original icon artwork use the [Zero-Clause BSD license](LICENSE.md). The [third-party notices](Thirdpartynotices.txt) include the ComputeSharp MIT license. No paint.net assemblies are distributed.
