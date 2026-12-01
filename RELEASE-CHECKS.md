# Release checks — 0.5.3 preview pack

Checked on 30 November 2026 using Windows x64, .NET SDK 11.0.100, Paint.NET.Plugin.SDK 5.2.0, and the installed paint.net 5.2 runtime. Author: **MartinHyde**.

## Automated results

| Check | Result |
| --- | --- |
| Chroma / Hue release build, trimmed/merged dependencies | Pass; one known framework IL2094 warning |
| okLevels release build, trimmed/merged dependencies | Pass; one known framework IL2094 warning |
| okCurves release build | Pass; no warnings |
| Chroma / Hue numeric checks | 1,914,350 pass; maximum independent oracle error 1.511e-6 Oklab |
| okLevels numeric checks | 1,735,423 pass |
| okCurves numeric checks | 111,935 pass; maximum sampled lookup-table error 1.8048e-6 |
| Chroma / Hue offscreen WARP shader/reference comparisons | 9,290,492 pass in the expanded sweep; maximum premultiplied channel error 1/255; exact alpha |
| okLevels offscreen WARP shader/reference comparisons | 208,182 pass; maximum premultiplied channel error 1/255; exact alpha |
| Chroma / Hue host/UI checks | Pass: registration, tokens, synchronized inputs, continuous-drag previews, reset, OK flush, Cancel, stale diagnostic rejection and cancellation |
| okLevels host/UI checks | Pass: registration, tokens, mode controls, split gamma, Auto, histogram weights and cancellation |
| okCurves host/UI/render checks | 1,670 pass: editor gestures, drafts, presets, menu lifetime, live histograms, region offsets/padding, profile handling, alpha and cancellation |
| Release metadata and icons | All three constructors and embedded 32×32 PNGs load; author and support URL pass host checks |

The numeric suites total **3,761,708 assertions**. Expanded Chroma / Hue and standard okLevels shader comparisons total **9,498,674 pixels**. These counts describe deterministic harness coverage, rather than photographic quality or physical GPU performance.

## Chroma / Hue 0.5.1 performance fix

Continuous movement previously restarted the preview timer and could starve the canvas of new tokens. A regression check now moves the slider every 10 ms and requires an intermediate token before the drag ends. It fails against the preserved 0.5.0 DLL and passes against 0.5.1.

The shader now expands the fixed-lightness RGB cubic once per pixel. It preserves the first-exit extrema check and 20-step refinement, and skips the boundary search when the full requested segment is in gamut and no boundary-dependent adjustment is active. The CPU reference is unchanged. The larger GPU sweep includes an opaque 32×32×32 RGB grid, saturated blue neighborhoods, all alpha values, and small parameter changes. See [performance.md](ChromaHue/docs/performance.md) for measured baseline and optimized timings.

Release DLLs contain the icons exported from the original SVG artwork. Chroma / Hue and okLevels are tested with their actual merged DLLs and have no external ComputeSharp assembly references. UI PNGs were inspected, including the expanded Chroma / Hue dialog, okLevels split gamma, and the smallest okCurves layout. Icon previews were inspected at 16, 32, and 96 pixels.

The known IL2094 warning comes from framework annotations on WinForms `AccessibleObject.IReflect.InvokeMember`. Plugin and UI code are retained without trimming. No other build warnings were observed.

## Installation and canvas check

The combined 7z package was extracted, installed in `Documents\paint.net App Files\Effects`, and every installed DLL was SHA-256 matched to its extracted package input. The older flat DLLs from Program Files were preserved in the local, ignored `.build-tools/installed-backup` directory. Program Files denied creating new plugin folders, so the user Effects location was used.

The 0.5.1 Chroma / Hue package was subsequently extracted and installed there with paint.net closed. All four installed files were SHA-256 matched to the new archive. The previous 0.5.0 installation is preserved in `.build-tools/chroma-installed-0.5.0`.

During the initial 0.5.2 pack check, after restarting paint.net 5.2, **all three Adjustments menu entries and their new icons appeared**. Chroma / Hue opened with its new icon and default settings on a layered, partially transparent color-wheel image. The desktop automation tool then returned `failed to activate captured window` for modal inputs. Further actual-canvas interactions could not be verified. The 0.5.3 candidate contains the performance fix above; it has no new successful canvas OK/Cancel/Undo or physical GPU benchmark claim.

The two previously open images were saved as native PDN recovery copies in the ignored `.build-tools` directory before restart: `recovery-car.pdn` and `recovery-color-wheel.pdn`. These personal recovery files are excluded from source and release archives.

## Before a stable production release

- [ ] Apply each adjustment on paint.net's canvas; verify OK, Cancel, Undo/Redo, repeat effect, and reopen with saved settings.
- [ ] Test rectangular, nonrectangular, and antialiased selections; confirm pixels outside the selection and other layers remain unchanged.
- [ ] Review photographs, illustrations, pixel art, near-neutral gradients, saturated blues, transparent edges, and extreme controls for artifacts and banding.
- [ ] Compare okLevels RGB mode with paint.net's built-in Levels at equivalent conventional settings.
- [ ] Exercise sRGB and Display P3 documents on the actual canvas; confirm the documented sRGB limitation is acceptable.
- [ ] Test physical monitors at 100%, 150%, and 200% DPI, keyboard navigation, resizing, and Windows display changes.
- [ ] Measure 1080p, 4K, and larger images on physical GPUs, recording hardware, preview latency, cancellation, and CPU okCurves performance.
- [ ] Exercise okCurves preset import/export and invalid-file handling within paint.net.

Keep the pack designated **preview** until these gates pass. These archives target the GitHub preview release **v0.5.3**.

## Archive verification

`scripts/Package.ps1` creates the combined pack and three individual archives using 7-Zip 26.02 with 7z/LZMA2 compression. Each archive passes `7z t`. An independent extraction check compares the complete file list and SHA-256 of every file with the source DLL/install/legal inputs. The combined archive has 12 files; individual Chroma / Hue and okLevels archives have four each; okCurves has three.

Only installation files and applicable license notices are included. Source, SVG/PNG working assets, recovery images, debug symbols, tests, SDK assemblies, runtime libraries, and build tools are excluded. SHA256SUMS.txt accompanies the four archives.
