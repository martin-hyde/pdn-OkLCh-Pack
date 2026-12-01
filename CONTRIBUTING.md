# Building and contributing

Use Windows x64 and the .NET 11 SDK. paint.net 5.2+ is needed for runtime and canvas checks. Projects reference the public Paint.NET.Plugin.SDK through NuGet; compilation does not need an installed paint.net.

## Layout

| Path | Purpose |
| --- | --- |
| `ChromaHue/` | Chroma / Hue effect, UI, shader, CPU reference, and checks |
| `OkLevels/` | okLevels effect, UI, shader, analysis, and checks |
| `OkCurves/` | okCurves CPU effect, graph editor, presets, and checks |
| `Shared/` | Shared Oklab conversion and gamut helpers |
| `scripts/Verify.ps1` | Release builds, numeric checks, optional host/UI/GPU checks |
| `scripts/Package.ps1` | 7-Zip packaging with explicit install/legal file lists |
| `scripts/Render-Icons.ps1` | SVG-to-PNG export using Inkscape |
| `RELEASE-CHECKS.md` | Verification evidence and manual release gates |

## Build and verify

Run from the repository root:

```powershell
./scripts/Verify.ps1 -PaintNetDirectory 'C:\Program Files\paint.net'
```

`-DotNetPath` accepts another .NET 11 executable. Omitting `-PaintNetDirectory` runs builds and portable numeric checks only. `-SkipBuild` uses existing release plugin builds. Any nonzero check exit stops verification. UI artifacts are saved in each project's `artifacts` directory.

Chroma / Hue and okLevels use `-p:BundlePlugin=true`. Their bundlers retain all plugin/UI code, trim only ComputeSharp, and merge it into one DLL in `bin/Release/net11.0-windows/bundled`. The host checks load these exact merged DLLs and reject external ComputeSharp references. okCurves uses `bin/Release/net11.0-windows/okCurves.dll`.

The standalone host process disables ReadyToRun to avoid paint.net's private dependency module IDs. This applies to the harness only. Its APIs come from the public SDK. The GPU checks render compiled shaders offscreen using Direct2D WARP; these establish correctness, not physical GPU performance.

The .NET 11 linker reports framework annotation warning IL2094 for `AccessibleObject.IReflect.InvokeMember`. WinForms and plugin code are not trimmed. Do not suppress new warnings without investigating them.

Run the production canvas checks listed in [RELEASE-CHECKS.md](RELEASE-CHECKS.md) before promoting a preview to a stable release.

## Icons

Edit the SVG source and run `./scripts/Render-Icons.ps1`. `-InkscapePath` accepts another Inkscape CLI path. Commit both SVG source and PNG export. The projects embed the PNG and constructors load it from the plugin assembly. Original artwork is by MartinHyde.

## Package

After verification, use 7-Zip:

```powershell
./scripts/Package.ps1
./scripts/Package.ps1 -Plugin ChromaHue
./scripts/Package.ps1 -Plugin OkLevels
./scripts/Package.ps1 -Plugin OkCurves
```

The default output directory is `dist/`. `-OutputPath` accepts a custom `.7z` filename and `-SevenZipPath` accepts another 7-Zip executable. The combined pack version is 0.5.3; individual archive versions come from their project files.

Packages contain only plugin DLLs, installation guides, and applicable license notices. The combined archive also has a root installation guide. No debug symbols, tests, SDK/reference assemblies, build tools, separate ComputeSharp DLLs, or developer documents are included. Fresh staging prevents stale entries when repackaging. Every archive is tested with `7z t` before replacing its destination.

Keep archive names, plugin versions, installation guides, and release notes consistent. Attach install archives and SHA256SUMS.txt to a GitHub preview release after review. Source preparation and packaging do not publish a release automatically.
