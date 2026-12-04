# okLevels

The 2.1.0-preview.1 source uses the shared linear-scRGB GPU pipeline and floating-point analysis capture. Standard 8-bit profiles use automatic host color conversion; higher-precision/custom profiles retain a raw neutral bypass. See the pack README for preview validation limits.

Part of [OkLCh Pack](../README.md).

**Adjustments → okLevels** for paint.net 5.2 or newer on Windows.

## Install

Download `OkLCh-Pack-v1.0.0-win-x64.7z`, close paint.net, and extract the archive
with 7-Zip. Copy the **OkLCh-Pack** folder into paint.net's **Effects** folder,
usually `C:\Program Files\paint.net\Effects`. Restart paint.net and open this
adjustment from **Adjustments**. See the [pack installation guide](../README.md#installation)
for upgrade instructions and the user Effects location.

## Controls

- **Oklab:** lightness levels, displayed from 0 to 100. Absolute, proportional, gamut-relative and adaptive chroma preservation. Hue stays fixed while chroma is reduced to fit sRGB.
- **RGB:** levels in encoded sRGB, displayed from 0 to 255. Checked channels receive the same levels.
- **Linear RGB:** levels in linear-light sRGB, displayed from 0 to 100%.
- **Advanced adjustments:** independent shadow/highlight softness and optional split gamma with an adjustable midpoint. Nonzero softness rounds the nominal input endpoints, so those values may not map to the output endpoints.
- **Auto:** input percentiles, defaulting to 0.5% at each end. The adjacent dropdown opens its options. RGB modes use shared endpoints across checked channels. Output endpoints and gamma remain unchanged. Automatic gamma is not implemented.

Reset restores neutral settings in the selected mode. Cancel discards the preview. Alpha is preserved. Fully transparent pixels pass through the shader unchanged. The host applies the selection mask to the adjustment; the Auto options only change the area used for analysis.

## Implementation and current limits

This adjustment is included in **OkLCh Pack 1.0.0**.

Preview and final rendering use the same Direct2D pixel shader through `GpuImageEffect<LevelsToken>`. Paint.NET chooses the graphics adapter and can use its software renderer. All shader intermediates use floating-point precision. Neutral settings return the original working-space source graph without shader or color-profile conversion. Nonneutral updates reuse the graph and update its constant buffer.

Perceptual processing targets sRGB. Non-sRGB documents are converted into sRGB and back through GPU color-management effects. This can reduce wide-gamut colors. Wide-gamut workflows are limited by this sRGB processing space.

Input histograms are cached, use 4,096 bins, and weight antialiased selection coverage. Histogram and Auto analysis run on the CPU with parallel local histograms and cancellation. The output histogram is an **estimate** from an 8-bit CPU reference of the shader, not a GPU readback. Shader precision and color-management differences can shift bins. The dialog does not promise an exact output histogram.

Softness maps 0–100% to a transition half-width of 0–0.5 in normalized input coordinates. Split gamma uses two monotone Hermite segments around the pivot, with a maximum half-width of 0.04. Adaptive chroma uses a 50/50 blend. Gamut fitting uses a bounded 20-step chroma search on the GPU. Conversion and gamut helpers now live in `../Shared`, also used by Chroma / Hue; the search brackets channel extrema to avoid skipping the first gamut exit near saturated blues.

## Build

For the installable pack containing all three adjustments, follow the [pack build instructions](../README.md#building).

Requires the .NET 11 SDK. The SDK reference is pinned to `Paint.NET.Plugin.SDK` 5.2.0 and the shader compiler to `ComputeSharp.D2D1` 3.2.0.

```powershell
dotnet build OkLevels/OkLevels.csproj -c Release -p:BundlePlugin=true
```

The release build trims unused ComputeSharp code and merges the remainder into `bin/Release/net11.0-windows/bundled/okLevels.dll`. The normal unmerged output is retained for development. Build tools are private dependencies and are never distributed. The install 7z archive contains the merged DLL, installation instructions and licenses. It has no separate ComputeSharp DLLs or dependency manifest. Paint.NET SDK/runtime assemblies are never redistributed.

The shader is compiled by the build-only `ShaderCompiler` project. It Brotli-compresses the complete bytecode, verifies an exact decompression round trip, and reuses ComputeSharp's generated descriptor with a packed bytecode getter. The unneeded runtime HLSL source and duplicate unpacked bytecode holder are removed from that generated source. The pinned generator format is checked before the build accepts its output. Shader metadata, constant-buffer packing and the effect factory retain their generated implementations. Roslyn is referenced from the build SDK and is not shipped.

The runtime unpacks the shader once and caches it for later device creation. The 130,479-byte shader, including linking data, matches the previous build byte for byte. This reduces the merged DLL from **297,472 to 156,672 bytes** (47.3%) without changing shader instructions, precision or the UI. It reduces installation size; the GPU still receives the complete unpacked shader.

Both the linker and merger resolve framework reference assemblies. This preserves generated shader attributes such as `UnsafeAccessor` and `InlineArray`. The .NET 11 linker currently emits annotation warning IL2094 for the framework's `AccessibleObject.IReflect.InvokeMember`; WinForms and the plugin are not trimmed, and the merged UI and shader checks pass.

## Verification

The portable numeric checks do not need paint.net:

```powershell
dotnet run --project OkLevels/Checks -c Release
```

The integration harness uses the installed paint.net public runtime. Disable ReadyToRun for this standalone process: paint.net's native images otherwise require its private build's exact dependency module IDs. This setting is for the test process only.

```powershell
$env:DOTNET_ReadyToRun = '0'
$plugin = (Resolve-Path "OkLevels/bin/Release/net11.0-windows/bundled/okLevels.dll").Path
dotnet run --project OkLevels/HostChecks -c Release -p:UseBundledPlugin=true -- "C:\Program Files\paint.net" "OkLevels/artifacts" $plugin
$env:OKLEVELS_GPU_CHECK = '1'
dotnet run --project OkLevels/HostChecks -c Release -p:UseBundledPlugin=true -- "C:\Program Files\paint.net" "OkLevels/artifacts" $plugin
Remove-Item Env:OKLEVELS_GPU_CHECK
Remove-Item Env:DOTNET_ReadyToRun
```

Numeric checks cover identity, grayscale, gamma and softness monotonicity, hue/gamut, disabled channels, alpha and Auto edge cases. UI checks cover adjustment registration, token snapshots, numeric updates, reset, mode/split visibility, async histograms, selection weights and cancellation. They also render the dialog layouts for inspection.

The shader harness actually renders the compiled shader using Direct2D's offscreen WARP path. It compares 208,182 pixels with the reference, including saturated colors, extreme gamma, split gamma, softness, chroma modes and every alpha value. Maximum observed difference: **one 8-bit code value** in premultiplied output; alpha matched exactly.

`UseBundledPlugin=true` deploys the actual merged DLL into the harness runtime directory. Passing its path also verifies that the tested assembly has no external ComputeSharp assembly references. Shader registration and constant-buffer packing run inside that DLL, so these checks cover the merged implementation.

### Native-effects alternative

The SDK's `TableTransferEffect2` can implement per-channel RGB curves without a custom shader. Its `LookupTable3DEffect` can approximate an entire perceptual transform. A prototype sampled six Oklab settings using 12,000 fixed 8-bit colors per setting and trilinear interpolation. For a 65³ table, ordinary absolute-chroma gamma 1.7 reached 21/255 maximum channel error, and gamma 10 reached 74/255. A 129³ table still reached 12/255 and 23/255 respectively. Interpolation also introduced small tints into gray samples. Table generation and texture uploads would recur when changing settings. The prototype was a numerical evaluation of this LUT approach, not a GPU benchmark. It did not meet the direct shader's accuracy, so the released renderer keeps the custom shader with trimmed, merged support code.

The offscreen tests establish shader accuracy rather than physical-GPU canvas performance.

## References

- [Paint.NET public plugin API](https://paintdotnet.github.io/apidocs/api/index.html)
- [Official GPU effect samples](https://github.com/paintdotnet/PdnV5EffectSamples)
- [Oklab conversion reference](https://bottosson.github.io/posts/oklab/)
- [Original design](docs/perceptual-levels-design.md)

Source uses the repository's [Zero-Clause BSD license](../LICENSE.md). ComputeSharp uses the MIT license; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
