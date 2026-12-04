# okB&W

The current 2.1.0-preview.1 source uses the shared linear-scRGB GPU pipeline. CPU math and tile routines are retained as independent regression references. See the pack README for the preview color contract and validation limits.

Perceptual black-and-white conversion for paint.net 5.2+ on Windows x64. Open **Adjustments → okB&W**. The default removes chroma while preserving Oklab lightness within 8-bit quantization; colored pixels become gray, while existing gray pixels pass through exactly.

The dialog uses Fluent-style controls and compact number boxes within paint.net's dialog framework. Original-color and monochrome sample strips show eight equal-lightness example hues and their current conversion. The result strip updates with the controls; the samples illustrate the settings rather than sampling the document.

## Controls

All sliders range from −100 to +100 in steps of one.

- **Lightness** adds a global Oklab L offset: +10 adds 0.10. **Contrast** scales weighted lightness around L=0.5, with gain 0.25× to 4×. These use the same tonal function as Lightness / Contrast.
- **Red, Orange, Yellow, Green, Cyan, Blue, Purple, Magenta** lighten or darken their source hue ranges. Smoothstep interpolation between unequal Oklch anchors wraps across the hue seam without overshoot. Hue weighting fades out near neutral colors.
- **Chroma weighting** lightens or darkens colorful source pixels independently of hue. Neutrals receive no color-dependent offset. The output remains gray.
- **Filter** offers None, Yellow, Orange, Red, Green, and Blue presets. Presets alter only hue weights; global lightness, contrast, and chroma stay as set. Editing a hue selects Custom, which retains the current weights. These are creative approximations, not calibrated optical-filter or film simulations.

Color-dependent offsets use the original source color. They are added before contrast and global lightness; only the final L is clamped. Gray is encoded directly from linear RGB = L³, with no chromatic gamut search. Reset clears every slider and selects None. OK flushes pending edits; Cancel discards the adjustment. Previews always read the original source.

The GPU renderer processes straight-alpha linear scRGB and preserves alpha. Fully transparent shader samples bypass adjustment math; visible output pixels are neutral. Gamut and tonal policies remain SDR/sRGB. The CPU byte/tile renderer is retained only for independent regression checks.

## Shared implementation and verification

okB&W and Lightness / Contrast compile the same `Shared/OklabTone.cs`, `Shared/ToneSlider.cs`, `Shared/BitmapTileRenderer.cs`, and `Shared/PixelKernel.cs`, together with the pack's existing color conversions. No dependency on another plugin DLL is required.

Build and check the pack with the .NET 11 SDK:

```powershell
./scripts/Verify.ps1 -PaintNetDirectory 'C:\Program Files\paint.net'
./scripts/Package.ps1
```

Numeric checks cover grayscale conversion, exact neutral ramps at every alpha value, hue anchors and adjacent influence, seam values and slopes, near-neutral attenuation, chroma response and plateau, all filter values, combined offsets and operation order, the contrast pivot, extremes, in-place pixels, and an independent scalar reference before and after quantization.

Host checks exercise the installed paint.net public runtime: dialog synchronization, preset scope, Custom and None, all numeric endpoints, continuous previews, reset, OK/Cancel, repeat, scaling, keyboard and accessibility, source immutability, color profiles, alpha, cancellation, row padding, and equality across full, reversed, and parallel tiles. They save dialog images, a technical hue/chroma chart, and single-region CPU smoke timings to `artifacts/`. These timings are not interactive editing latency measurements.

[Hue/chroma demonstration](docs/hue-chroma-matrix.png) shows default conversion, the Red filter, and positive/negative chroma weighting on a lossless in-gamut chart. All comparisons use the same quantized source and zero global tonal adjustments. There is no claim about paint.net's native Black and White adjustment. Photograph-based preset tuning and interactive editing remain release review work. The supplied [design reference](docs/design.md) records the initial tuning choices.
