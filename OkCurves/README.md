# okCurves

By **MartinHyde**. Part of [OkLCh Pack](../README.md).

**Adjustments → okCurves** for paint.net 5.2 or newer on Windows x64.

Perceptual curves in Oklab and Oklch, with Bézier and linear interpolation, a pencil tool, and user presets. This is a **0.5.2 preview build**.

## Install

Close paint.net, extract `okCurves-v0.5.2-win-x64.7z`, and copy the `okCurves` folder into paint.net's `Effects` folder, usually `C:\Program Files\paint.net\Effects`. Restart paint.net and open **Adjustments → okCurves**. The only runtime file is `okCurves.dll`; no SDK or separate dependencies are required.

Version 0.5.2 adds a live result histogram alongside the source distribution. It also includes the 0.5.1 fix for a crash when dismissing the preset options menu.

## Edit a curve

Choose a **Transfer Map**, then use **Points** to click and add control points. Drag points to change the curve. In **Bézier** mode, selecting a point reveals handles: drag a handle to change its tangent. The two handles share a slope, and their horizontal distances are one third of the neighboring intervals. Automatic tangents preserve the shape between knots without overshoot; manually adjusted handles can change that shape. **Linear** joins points with straight segments.

Right-click an interior point to delete it. Endpoints stay at the graph boundaries. Arrow keys move the selected point; Shift makes larger moves. Delete removes it. Enter, or **Edit selected point…** in the graph menu, opens numeric coordinates. Choose **Automatic tangent** in the menu to restore smooth automatic handles.

Choose **Pencil** and drag across the graph to draw a transfer function. A stroke replaces the x range it crosses; drawing back over it replaces that part again. A curve has one output for each input, so a pencil stroke cannot create loops or vertical segments. Pencil curves use 257 evenly spaced samples and follow the selected interpolation mode. Ctrl+Z undoes a stroke or point edit; Ctrl+Y or Ctrl+Shift+Z redoes it. Undo/redo is local to the current map and is cleared when switching maps or loading a preset.

The graph stays square when resized. **Histogram** overlays the source distribution as a faint fill and a live result estimate as an outline (blue, or orange/blue for a/b). The source stays fixed as a reference. The result updates in the background after point/handle edits, pencil strokes, interpolation changes, presets, undo/redo, map switches and reset. While an update is running, the previous result is dimmed and the status reads **Updating result histogram…**. Older calculations cannot replace newer edits.

Both histograms use the graph's **horizontal component** and share logarithmic height scaling. For example, Hue → Chroma shows source/result hue distributions; changing chroma may leave their horizontal positions unchanged. Bins are weighted by source alpha and selection coverage. Hue histograms suppress nearly neutral pixels. The input histogram is cached across edits; each result is calculated from the original source, rather than from the previous preview.

## Transfer maps

| Map | Curve output | Neutral curve |
| --- | --- | --- |
| Lightness → Lightness | Lightness, 0–100 | Diagonal |
| Chroma → Chroma | Oklch chroma, 0–0.40 | Diagonal |
| Opponent channels (a/b) | Independent Oklab a and b, −0.40–0.40 | Two diagonals |
| Hue → Hue | Hue offset, −180–180° | 0° |
| Hue → Chroma | Chroma multiplier, 0–2× | 1× |
| Hue → Lightness | Lightness offset, −50–50 | 0 |
| Lightness → Chroma | Chroma multiplier, 0–2× | 1× |
| Lightness → Hue | Hue offset, −180–180° | 0° |
| Chroma → Lightness | Lightness offset, −50–50 | 0 |
| Chroma → Hue | Hue offset, −180–180° | 0° |

**Only the selected map is applied.** Switching maps retains draft curves while the dialog is open. Both opponent curves are applied together. Their checkboxes select the curves to edit; unchecking a channel does not disable its adjustment. Check both to edit them together, or neither to inspect the graph without editing.

Hue-input endpoints represent the same hue, so their heights and Bézier tangents are linked. Automatic Bézier slopes use wrapped neighbors to join smoothly across 0/360°. Linear curves can have corners, including at that seam. Direct chroma's origin is locked to preserve gray pixels. Opponent curves can intentionally tint grays.

Reset restores the selected map. The graph context menu also offers **Reset all maps** and **Preserve gamut-relative chroma**. The latter applies to lightness/hue changes; explicit chroma maps always use their requested chroma adjustment. OK commits the final curve even if the preview timer is pending. Cancel discards the adjustment preview. Saving, importing, and deleting presets are persistent file operations, independent of OK/Cancel.

## Presets

**Save…** saves the selected transfer map, its curve points, interpolation, manual tangents, both opponent channels, and gamut preference. Presets are stored in `%LOCALAPPDATA%\okCurves\Presets` and appear in the **Preset** dropdown. Saving an existing name offers replacement.

The adjacent **⋯** menu imports, exports, and deletes presets. Files use the versioned `.okcurves.json` format. Imported files are validated before being saved or applied; invalid or unsupported files report an error. Other map drafts are not part of a preset. This format is specific to okCurves and does not import Curves+ files.

## Rendering and current limits

Preview and final output use the same CPU renderer and immutable settings. Curves compile to 4,096-interval lookup tables, with direct evaluation in intervals containing knots or sharp curvature. The shared `../Shared/ColorConversion.cs` provides sRGB decoding, Oklab conversion, and hue-preserving gamut fitting. Nonneutral rendering uses sRGB; other document profiles are converted into sRGB and back. This can reduce wide-gamut colors. Neutral maps bypass all color conversion and preserve source bytes exactly. Alpha and fully transparent pixels' hidden RGB are preserved.

Hue-input adjustments fade in with `smoothstep(0.001, 0.02, C)` to avoid hue-dependent changes in nearly neutral pixels. Lightness is clamped to 0–1; excessive chroma is reduced to the sRGB gamut at the target lightness and hue. The editing ranges are sRGB-oriented, rather than universal Oklab bounds. Source inputs beyond the displayed range use the nearest endpoint.

The CPU path processes bounded strips and supports cancellation. Enabling histograms retains an sRGB source/selection capture until the dialog closes so result updates can reuse it. The result histogram uses the same CPU transform, sampled at 8-bit output precision. It estimates adjusted pixels before host selection blending and profile conversion back to the document, so antialiased selections and non-sRGB canvas output can differ. Large images can take longer to update. There is no GPU renderer in this build. Large-image preview speed, high-DPI layout on physical monitors, photographic tuning, non-sRGB canvas behavior, and host OK/Cancel/Undo/selection integration still need testing in the paint.net application. Runtime integration tests below run outside its canvas.

## Build and verify

Requires the .NET 11 SDK. The public Paint.NET SDK is pinned to 5.2.0.

```powershell
dotnet build OkCurves/OkCurves.csproj -c Release
dotnet run --project OkCurves/Checks -c Release
$env:DOTNET_ReadyToRun = '0'
dotnet run --project OkCurves/HostChecks -c Release -- 'C:\Program Files\paint.net' 'OkCurves/artifacts'
Remove-Item Env:DOTNET_ReadyToRun
./scripts/Package.ps1 -Plugin OkCurves
```

The numeric harness checks all maps' identities, interpolation bounds, non-monotonic curves, periodic slopes, LUT accuracy, pencil backtracking, chroma locks, preset validation/round trips, neutrality, gamut and histogram weights. Result histograms are compared with independently rendered pixels for all ten maps. The runtime harness checks adjustment registration, immutable tokens, point and handle gestures, keyboard deletion, joint opponent editing, map drafts, presets, menu dismissal/reopening and disposal, live histogram updates after edits/undo/redo/pencil/reset, source-histogram caching, map switching during updates, hiding/reopening histograms, resizing, output offsets/padding, source preservation, sRGB/Display P3 alpha handling, and cancellation. It also saves dialog screenshots for inspection.

Source uses the repository's [Zero-Clause BSD license](../LICENSE.md). No paint.net assemblies are redistributed. The [original design](docs/okcurves-design.md) is retained as reference; this implementation follows the requested Bézier/linear, pencil and preset features where the design proposed deferring them. See the [public CPU effect API](https://paintdotnet.github.io/apidocs/api/PaintDotNet.Effects.BitmapEffect-1.html).
