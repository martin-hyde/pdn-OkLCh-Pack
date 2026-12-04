# Chroma / Hue

The 2.1.0-preview.1 source uses the shared linear-scRGB GPU pipeline and floating-point analysis capture. Standard 8-bit profiles use automatic host color conversion; higher-precision/custom profiles retain a raw neutral bypass. See the pack README for preview validation limits.

Part of [OkLCh Pack](../README.md).

**Adjustments → Chroma / Hue** for paint.net 5.2 or newer on Windows x64.
A perceptual Hue / Saturation adjustment using Oklab / Oklch.

## Install

Download `OkLCh-Pack-v1.0.0-win-x64.7z`, close paint.net, and extract the archive
with 7-Zip. Copy the **OkLCh-Pack** folder into paint.net's **Effects** folder,
usually `C:\Program Files\paint.net\Effects`. Restart paint.net and open this
adjustment from **Adjustments**. See the [pack installation guide](../README.md#installation)
for upgrade instructions and the user Effects location.

## Controls

| Control | Range | Neutral | Meaning |
| --- | --- | --- | --- |
| Hue | −180° to +180° | 0° | Rotate Oklch hue while retaining Oklab lightness |
| Chroma | 0–200% | 100% | Multiply baseline chroma; 0% gives grayscale |
| Vibrance | −100% to +100% | 0% | Adjust lower-relative-chroma colors by a greater factor |
| Lightness | −100 to +100 | 0 | Add to Oklab lightness on its 0–100 display scale |

The compact dialog follows paint.net's Hue / Saturation layout, with labels
above colored tracks, numeric inputs and individual reset arrows. Numeric inputs
and sliders are synchronized. Use arrow keys for single steps, Page Up/Down for
ten steps, or Home/End for the endpoints. Click the adjacent reset arrow or
double-click a parameter's label to reset it. **Reset** under Advanced adjustments
restores every default, including advanced options.
**OK** applies the effect; **Cancel** discards the preview.

The slider tracks are illustrative color ramps. Under Advanced adjustments,
the two larger strips show reference colors at Oklch L = 0.70, C = 0.10 in hue order.
The lower strip runs those colors through the complete adjustment. They do not
describe the colors or distribution of the current image; judge the result on
the canvas.

**Advanced adjustments** starts collapsed:

- **Absolute** chroma preservation is the default. Hue/lightness changes attempt
  to retain absolute chroma, then reduce it to fit sRGB.
- **Gamut-relative** retains the original fraction of available chroma when hue
  or lightness changes. It can increase chroma with the slider still at 100%.
- **Show gamut warning** estimates the percentage requiring final chroma
  reduction. It analyzes all selected source pixels with nonzero alpha, counting
  each pixel with nonzero selection coverage once. It is a full CPU reference
  count, labeled approximate because GPU precision and source quantization can
  differ. It is a readout, not an image overlay. Analysis is optional, delayed,
  cancellable and rejects obsolete results.

Vibrance uses `q + v*q*(1-q)` for in-gamut relative chroma. Even at −100%, colors
at the gamut boundary remain saturated. Use Chroma to desaturate the whole
image. Neutral colors stay neutral. There is no grayscale colorization,
skin-tone heuristic, or independent RGB-clipping mode.

## Implementation and limits

This adjustment is included in **OkLCh Pack 1.0.0**.

Like okLevels, this effect uses `GpuImageEffect<T>` and a compiled Direct2D
pixel shader. Preview and final rendering use the same transform. Paint.NET
chooses the GPU and supports software rendering. The host applies selection
coverage; the shader does not blend it a second time. RGB is straight at the
shader boundary and alpha is retained. Fully transparent inputs pass through
the shader. Neutral settings in either preservation mode return the original
working-space source graph, bypassing shader and profile conversion entirely.

Nonneutral processing targets **sRGB**. Non-sRGB documents pass through GPU color
management into sRGB and back. This may reduce wide-gamut colors. The settings
carry an explicit gamut identifier; unsupported gamuts are rejected.

`Shared/ColorConversion.cs` and `Shared/ShaderColor.cs` are compiled into both
okLevels and Chroma / Hue. No other plugin DLL is required. Conversion matrices,
transfer functions are shared. Hue rotations
use precomputed sine/cosine. The float64 CPU reference is separate from the
float32 shader.

The mapper expands linear RGB into a cubic in chroma at fixed lightness and hue.
It computes those coefficients once per pixel and uses inexpensive polynomial
evaluations during the 20-step boundary search. When vibrance and gamut-relative
preservation do not require the full boundary, it checks only the requested
chroma and skips the search if that entire segment remains in gamut.
Channel extrema bracket the **first** gamut exit, including the small
non-star-convex regions near blue. An already in-gamut candidate beyond such a
pocket still maps to the first boundary. No interpolated boundary LUT is used.
Final RGB saturation removes floating-point residue after chroma reduction.
Hard limiting can merge chroma distinctions near the boundary. Soft compression
and an interpolated boundary LUT are deferred.

The adjustment publishes previews during continuous slider movement;
the previous timer could defer every update until dragging stopped. In the
offscreen WARP benchmark, hue/chroma draws take about 30% less time, while
vibrance and gamut-relative hue take about 13–19% less time. See the
[performance measurements](docs/performance.md) for fixtures, timings and scope.

## Build and verify

For the installable pack containing all three adjustments, follow the [pack build instructions](../README.md#building).

Requires the .NET 11 SDK. Dependencies are pinned to Paint.NET.Plugin.SDK 5.2.0
and ComputeSharp.D2D1 3.2.0.

```powershell
dotnet build ChromaHue/ChromaHue.csproj -c Release -p:BundlePlugin=true
dotnet run --project ChromaHue/Checks -c Release
```

The bundler follows okLevels: trim only ComputeSharp, retain all plugin/UI
members, then merge into `bin/Release/net11.0-windows/bundled/ChromaHue.dll`.
The 7z allowlist includes this DLL, installation instructions and licenses.
Build tools and Paint.NET runtime/reference assemblies are excluded.
The .NET 11 linker can emit framework annotation warning IL2094;
WinForms and plugin code are not trimmed.

Integration checks require an installed paint.net runtime. Disabling ReadyToRun
is specific to the standalone harness; it avoids private runtime module-ID
dependencies in paint.net's native images.

```powershell
$env:DOTNET_ReadyToRun = '0'
$plugin = (Resolve-Path 'ChromaHue/bin/Release/net11.0-windows/bundled/ChromaHue.dll').Path
dotnet run --project ChromaHue/HostChecks -c Release -p:UseBundledPlugin=true -- 'C:\Program Files\paint.net' 'ChromaHue/artifacts' $plugin
$env:CHROMAHUE_GPU_CHECK = '1'
dotnet run --project ChromaHue/HostChecks -c Release -p:UseBundledPlugin=true -- 'C:\Program Files\paint.net' 'ChromaHue/artifacts' $plugin
Remove-Item Env:CHROMAHUE_GPU_CHECK
Remove-Item Env:DOTNET_ReadyToRun
```

Numeric checks cover identity in both modes, every alpha value, grayscale,
parameter ranges, hue/lightness preservation, chroma scaling, vibrance bounds
and monotonicity, periodic hues, a dense gamut grid, blue first-exit regressions,
and comparison to an independent polar float64 reference. The host harness
checks the dialog, snapshots, control synchronization, reset, pending-change
flush on OK, Cancel, diagnostic selection eligibility and cancellation. It
renders dialog PNGs. The GPU harness renders the compiled shader through
offscreen Direct2D WARP, including all alpha values and extreme settings.

Current results: 1,914,350 numeric assertions and 9,290,492 offscreen
shader/reference pixel comparisons, with a maximum premultiplied channel
difference of **1/255** and exact alpha preservation. The dialog checks also
exercise mouse endpoints, keyboard increments, accessible values, reset arrows,
and intermediate token publication during continuous dragging.

Offscreen comparisons establish shader accuracy; they do not measure physical-GPU canvas performance.

See the [design reference](docs/chroma-hue-design.md). Source uses the repository's
[Zero-Clause BSD license](../LICENSE.md); ComputeSharp uses MIT, included in
[third-party notices](THIRD-PARTY-NOTICES.txt).
