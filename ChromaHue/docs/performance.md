# Chroma / Hue 0.5.1 performance

Measured on 30 November 2026 on Windows x64 with .NET 11.0.100 and paint.net 5.2's public Direct2D runtime. These are **offscreen WARP software-renderer timings**, not measurements of paint.net's canvas on a physical GPU.

| Image | Adjustment | 0.5.0 median | 0.5.1 median | Less draw time |
| --- | --- | --- | --- | --- |
| 1920×1080 | Hue +30° | 26.49 ms | 18.57 ms | 30% |
| 1920×1080 | Chroma 120% | 26.36 ms | 17.92 ms | 32% |
| 1920×1080 | Vibrance +50% | 26.74 ms | 22.73 ms | 15% |
| 1920×1080 | Gamut-relative hue +30° | 41.98 ms | 34.91 ms | 17% |
| 3840×2160 | Hue +30° | 107.05 ms | 73.98 ms | 31% |
| 3840×2160 | Chroma 120% | 106.99 ms | 72.53 ms | 32% |
| 3840×2160 | Vibrance +50% | 106.26 ms | 92.39 ms | 13% |
| 3840×2160 | Gamut-relative hue +30° | 169.58 ms | 137.49 ms | 19% |

`HostChecks/RenderBenchmark.cs` uses deterministic seed 9341, with three quarters muted random colors and one quarter unrestricted random RGB, all opaque. Each case draws five full frames into a WIC bitmap through the compiled shader and alpha conversion graph. The first two frames warm up; the median of the last three is reported. A small hue perturbation invalidates the graph on every draw. Timing includes EndDraw and a pixel readback. Source creation and shader registration are outside the timed region. Raw samples are in [performance-data.json](performance-data.json).

The old shader ran a full 20-step gamut boundary search for every colored pixel. The new shader expands each linear RGB channel into its cubic in chroma once per pixel, then reuses those coefficients in the search. Absolute edits with zero vibrance can skip the search if the requested segment is wholly in gamut. Extrema still guard against saturated-blue reentry; a simple final-RGB gamut check alone would be incorrect there. Boundary-dependent modes still refine the boundary with 20 bisections. The float64 CPU reference is unchanged.

The dialog also now throttles preview publication instead of restarting its timer for every slider event. Continuous movement therefore publishes intermediate tokens. A 10 ms movement regression fails against the old DLL and passes against the new DLL. This latency fix is separate from the draw-time table.

The expanded GPU checks pass 9,290,492 shader/reference comparisons, including a complete 32³ opaque RGB grid, blue edge cases, all alpha values, and near-neutral parameter changes. Maximum premultiplied channel error is 1/255, and alpha is exact.

## Reproduce

Build with the .NET 11 SDK, then run the benchmark against the merged DLL:

```powershell
dotnet build ChromaHue/ChromaHue.csproj -c Release -p:BundlePlugin=true
$env:DOTNET_ReadyToRun = '0'
$env:CHROMAHUE_BENCHMARK = '1'
$plugin = (Resolve-Path 'ChromaHue/bin/Release/net11.0-windows/bundled/ChromaHue.dll').Path
dotnet run --project ChromaHue/HostChecks -c Release -p:UseBundledPlugin=true -- 'C:\Program Files\paint.net' 'ChromaHue/artifacts/performance' $plugin
Remove-Item Env:CHROMAHUE_BENCHMARK
Remove-Item Env:DOTNET_ReadyToRun
```

For the larger correctness sweep, set `CHROMAHUE_GPU_CHECK=1` and `CHROMAHUE_DENSE_CHECK=1` in place of the benchmark flag. Normal host checks include the continuous-drag regression.

Canvas latency also includes host scheduling, selections, color management, display scaling, device choice, and image size. Physical GPU timing and user confirmation on the original slow image remain outstanding.
