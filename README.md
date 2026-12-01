# OkLCh Pack

Three perceptual color adjustments for paint.net, by **MartinHyde**.

![Chroma / Hue](ChromaHue/ChromaHue.png) **[Chroma / Hue](ChromaHue/README.md)** rotates Oklch hue and adjusts chroma, vibrance, and lightness.

![okLevels](OkLevels/okLevels.png) **[okLevels](OkLevels/README.md)** provides Oklab, encoded RGB, and linear RGB levels, with histograms, Auto, softness, and split gamma.

![okCurves](OkCurves/okCurves.png) **[okCurves](OkCurves/README.md)** provides ten perceptual transfer maps, Bézier and linear curves, a pencil tool, histograms, and presets.

## Requirements

- paint.net **5.2 or newer**
- Windows **x64** (Intel/AMD)

No .NET SDK or separate ComputeSharp installation is needed to use the plugins.

## Installation

1. Download [OkLCh-Pack-v0.5.3-win-x64.7z](https://github.com/martin-hyde/pdn-OkLCh-Pack/releases/download/v0.5.3/OkLCh-Pack-v0.5.3-win-x64.7z) from [Releases](https://github.com/martin-hyde/pdn-OkLCh-Pack/releases). Individual plugin archives and SHA-256 checksums are also provided.
2. Close paint.net and extract the archive with 7-Zip.
3. Copy the `ChromaHue`, `okLevels`, and `okCurves` folders into paint.net's `Effects` folder, usually `C:\Program Files\paint.net\Effects`. The classic installation also supports `Documents\paint.net App Files\Effects` without administrator access. You can install any subset.
4. Restart paint.net. Open **Adjustments → Chroma / Hue**, **Adjustments → okLevels**, or **Adjustments → okCurves**.

Copy each whole plugin folder; replace its previous version when updating. Each plugin has one runtime DLL. The icons are embedded in those DLLs. GitHub's automatic source archives are for building, rather than installation.

## Release status and color handling

This is the **0.5.3 preview pack**: Chroma / Hue 0.5.1, okLevels 0.5.0, and okCurves 0.5.2. Neutral settings preserve the source exactly. Adjusted processing uses sRGB, so conversion of wide-gamut documents may reduce colors. Alpha is preserved. Chroma / Hue and okLevels use paint.net's GPU pipeline; okCurves uses CPU rendering. Histogram and gamut readouts are estimates.

See [RELEASE-CHECKS.md](RELEASE-CHECKS.md) for measured checks and remaining production validation. The preview designation remains until canvas, physical GPU, photographic, profile, and DPI checks are complete.

## Build and contribute

Requires Windows and the **.NET 11 SDK**. Dependencies are pinned to Paint.NET.Plugin.SDK 5.2.0 and ComputeSharp.D2D1 3.2.0. Build, verify, and package instructions are in [CONTRIBUTING.md](CONTRIBUTING.md).

The matching icons are authored as SVG vectors, with 32×32 PNG exports embedded for paint.net. See [assets/README.md](assets/README.md).

## License

Source and original icon artwork use the [Zero-Clause BSD license](LICENSE.md). Chroma / Hue and okLevels include the ComputeSharp MIT license in their third-party notices. No paint.net assemblies are distributed.
