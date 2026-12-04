# okBalance

The current 2.1.0-preview.1 source uses the shared linear-scRGB GPU pipeline. CPU math and tile routines are retained as independent regression references. See the pack README for the preview color contract and validation limits.

Three-way Oklab color balance for paint.net 5.2 or newer on Windows x64.

Version **2.0.0** adds Fluent-style controls, compact number boxes, and keyboard wrapping, and retains the fix for a crash when stepping a color offset to ±0.100. Numeric synchronization clamps converted decimal values to each field's limits, preventing floating-point endpoint residue from escaping the allowed range. It also covers lightness, overlap, strength, and tonal boundary fields without rounding in-range wheel coordinates.

Tint **shadows**, **midtones**, and **highlights** independently using three color wheels. Each wheel adds a signed a/b color offset to the existing image. Lightness remains unchanged unless you move the separate lightness controls. The wheels use different display lightnesses but identical numerical offsets.

## Installation

Close paint.net. Copy `okBalance.dll` into the existing `Effects/OkLCh-Pack` folder, then restart paint.net and open **Adjustments → okBalance**. No extra runtime DLLs or .NET SDK are needed. The logo is embedded.

The six-plugin **2.0.0** `.7z` pack includes okBalance.

## Controls

- **Color wheels:** click or drag to add a tint. Right adds red/magenta, left green, up yellow, down blue. Distance from the center sets adjustment strength. Offsets are limited to a radius of 0.10 Oklab units.
- **Keyboard:** Tab to a wheel; arrow keys move by 0.001 a/b units, or 0.005 with Shift. Home resets its color vector. Double-click near the center to reset the color vector without changing lightness.
- **Lightness:** independent additive offsets from −25 to +25 on the 0–100 Oklab scale. Each numeric field and slider stay synchronized.
- **Reset:** resets only that range's color and lightness. **Reset All** also restores boundaries, overlap, and strength.
- **Tonal range overlap:** controls the width of smooth transitions. A small smooth transition remains at 0% to avoid hard edges.
- **Strength:** scales the Oklab adjustment vector before gamut mapping. It is not an RGB opacity blend.
- **Advanced adjustments:** boundaries on the original lightness scale, the actual normalized tonal weight curves (blue shadows, green midtones, orange highlights), and signed a/b numeric entry. Boundaries stay at least 10 lightness units apart. Numeric offsets outside the wheel radius are projected to the circle and the fields show the result.
- **Tonal weighting graph:** drag either white intersection point horizontally to move its boundary. A guide connects each point to its numeric field below, which moves with the boundary and supports direct entry. Left/right adjust the selected point by 0.1 lightness units (1 with Shift); up/down select a point. Escape cancels an active drag. Dragging, typing, and Reset All keep the graph and live preview synchronized.

All edits affect the live preview; OK flushes pending edits and commits, while Cancel discards the adjustment. Large opposing lightness offsets can reverse local tone order; the dialog explains when this occurs without altering the chosen settings.

## Color handling

Uses the suite's shared sRGB/Oklab conversions and fixed-lightness, hue-preserving gamut boundary. Weights are evaluated analytically from original lightness, are nonnegative, and sum to one. Color vectors combine in Cartesian Oklab, so opposing offsets cancel naturally. Out-of-gamut colors lose only the chroma needed to preserve the adjusted lightness and hue.

Neutral settings and zero strength select the original-image bypass. Other settings use straight-alpha linear scRGB and preserve alpha. Gamut mapping remains SDR/sRGB, so adjusted wide-gamut colors may be reduced. Selection blending is handled by paint.net.

Rendering uses paint.net's GPU image-effect API, immutable settings snapshots, and constant-buffer updates. Canvas mask/gamut diagnostic modes are deferred; the weighting graph is available in the advanced panel.

Sliders paint their track, thumb, and background together using a double buffer. Edits synchronize only values that changed; untouched wheels and sliders do not redraw. Continuous edits publish throttled live previews, and OK always commits the final value. The GPU graph retains its source and shader while parameter edits update the constant buffer. Prepared tonal offsets retain the analytic weighting model.

## Build and verify

Requires Windows and .NET 11. From the pack root:

```powershell
dotnet build OkBalance/OkBalance.csproj -c Release
dotnet run --project OkBalance/Checks -c Release
$env:DOTNET_ReadyToRun = '0'
dotnet run --project OkBalance/HostChecks -c Release -- 'C:\Program Files\paint.net' 'OkBalance/artifacts'
```

The pack's `scripts/Verify.ps1`, `scripts/Render-Icons.ps1`, and `scripts/Package.ps1` also include okBalance. `scripts/Package-OkBalance.ps1` forwards to the combined `.7z` packager. The plugin has no bundled ComputeSharp dependency. Numeric checks cover neutral passthrough, weights, vector cancellation, strength, gamut mapping, endpoints, alpha, determinism, invalid settings, and prepared pixel output against the analytic reference. Host checks cover dialog interactions and continuous previews, slider buffering and unrelated redraws, tokens, tile bounds and padding, color profiles, hidden RGB, and cancellation. These offscreen runtime checks do not substitute for a full in-editor image workflow.

Set `OKBALANCE_BENCHMARK=1` when running HostChecks to measure the CPU tile renderer on a fixed 1024×1024 sRGB fixture (single thread, median of three after warmup). This is a renderer microbenchmark; paint.net schedules its own tiles and interactive preview work.

The editable vector logo is `okBalance.svg`; `okBalance.png` is the embedded 32×32 export.

## License

Source and original icon artwork use the pack's [Zero-Clause BSD license](../LICENSE.md). No paint.net assemblies are distributed.
