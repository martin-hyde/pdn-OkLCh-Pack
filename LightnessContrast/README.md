# Lightness / Contrast

The current 2.1.0-preview.1 source uses the shared linear-scRGB GPU pipeline. CPU math and tile routines are retained as independent regression references. See the pack README for the preview color contract and validation limits.

A quick perceptual lightness, exposure, and contrast adjustment for paint.net 5.2+ on Windows x64. Part of the OkLCh Pack; open **Adjustments → Lightness / Contrast**.

- **Oklab lightness:** Lightness −100 to +100 adds −1 to +1 to Oklab L. Retains hue and absolute chroma where possible; out-of-gamut colors reduce chroma at fixed lightness and hue.
- **Relative luminance:** Exposure −4.0 to +4.0 EV in 0.1 EV steps. +1 EV doubles linear-light luminance; −1 EV halves it. RGB scaling preserves chromaticity where possible. Out-of-gamut colors blend minimally toward neutral at the target luminance.
- **Contrast:** −100 to +100 gives a gain of 0.25× to 4× in either mode. The pivot is L=0.5 or Y=0.125, corresponding to the same neutral gray. Contrast is applied first, with clipping only after lightness/exposure.

Each mode remembers its own brightness value and shares contrast. Reset clears both brightness values and contrast and returns to Oklab mode. OK commits pending edits; Cancel discards the adjustment. Previews always read the original source.

The GPU renderer processes straight-alpha linear scRGB. Neutral settings bypass adjustment math, and alpha is preserved. The Oklab tonal function and buffered sliders are shared with okB&W. Gamut mapping remains SDR/sRGB; this preview does not add HDR gamut mapping. The old CPU tile renderer is compiled into the checks only.

## Building and checks

Use the repository's `scripts/Verify.ps1` with the .NET 11 SDK; add `-PaintNetDirectory 'C:\Program Files\paint.net'` to exercise the public paint.net runtime and dialog. `scripts/Package.ps1` includes this DLL with the other five adjustments. The icon is authored in SVG and embedded as a 32×32 PNG.

Numeric checks cover neutral passthrough, tonal formulas and operation order, matched pivots, exposure gain and luminance ratios, monotonic ramps, chroma/hue and luminance preservation, gamut boundaries, uniform-lightness colors, in-place pixels, alpha, and invalid settings. Host checks cover metadata, mode recall, numeric endpoints and slider synchronization, live token updates, reset, OK/Cancel, repeat, scaling, tiled rendering, row padding, color profiles, transparent pixels, source immutability, and cancellation. Host checks save dialog images to `artifacts/`.

The original [design reference](docs/design.md) is retained for context. No quantitative comparison with paint.net's built-in Brightness / Contrast is claimed. An interactive image-editing session and subjective performance review remain useful release checks.
