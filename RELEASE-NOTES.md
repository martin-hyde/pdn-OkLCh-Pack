# OkLCh Pack v0.5.3 — preview

Perceptual color adjustments for paint.net 5.2+ on Windows x64, by **MartinHyde**.

- **Chroma / Hue 0.5.1:** Oklch hue rotation, chroma, vibrance, lightness, and optional gamut diagnostics.
- **okLevels 0.5.0:** Oklab, RGB, and linear RGB levels; histograms, Auto, softness, and split gamma.
- **okCurves 0.5.2:** Ten perceptual transfer maps; Bézier/linear editing, pencil, live histogram estimates, and presets.
- Matching icons authored as SVG vectors and embedded in each plugin.
- Single-DLL plugin folders with installation instructions and license materials, packaged using 7-Zip.

Chroma / Hue 0.5.1 fixes previews being deferred until slider dragging stops and reduces shader work. Offscreen WARP hue/chroma draw times are about 30% lower; vibrance and gamut-relative hue are about 13–19% lower on the same fixtures. Color handling retains the first-exit gamut rule and exact alpha. See [performance measurements](ChromaHue/docs/performance.md).

Download `OkLCh-Pack-v0.5.3-win-x64.7z` for all three, or the individual archives. Close paint.net, extract with 7-Zip, copy the desired plugin folders into `Effects`, and restart. Open them from **Adjustments**. No SDK or separate ComputeSharp installation is needed.

All automated suites pass: 3,761,708 numeric assertions, 9,498,674 expanded Chroma / Hue plus standard okLevels shader/reference comparisons, and the host/UI suites. Shader differences are at most 1/255 with exact alpha preservation. The initial pack installation check loaded all three plugins in paint.net with their new menu icons.

This remains a **preview**. Adjusted processing uses sRGB and may reduce wide-gamut colors. Histograms and gamut diagnostics are estimates. okCurves uses CPU rendering; large images can take longer. Actual canvas OK/Cancel/Undo, physical GPU performance, profiles, photographic quality, and high-DPI workflows still need production validation. See [RELEASE-CHECKS.md](RELEASE-CHECKS.md) for the evidence and remaining gates.

Source and original artwork: Zero-Clause BSD. ComputeSharp MIT notices accompany Chroma / Hue and okLevels. No paint.net runtime assemblies are redistributed.
