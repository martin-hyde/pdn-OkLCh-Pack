# okReplace

Open **Adjustments → okReplace** to replace a color range inside the active selection. Both swatches start at the paint.net primary color. Click **Source** or **Replacement** to edit that swatch with the shared Oklch wheel, lightness slider, HSV, Oklch or hex fields.

- **Relative shift** adds the Oklab difference between the swatches to matched pixels. Local shading and texture are retained before gamut mapping. Identical swatches give an identity.
- **Exact color** sets fully matched pixels to the replacement color. Use it for flat artwork or palette swaps.
- **Preserve lightness** keeps each pixel's Oklab lightness and uses the replacement's chromatic components. A neutral swatch removes chroma.

The matching controls work the same way as in [okTransparency](../OkTransparency/README.md). Strength and falloff blend the replacement in Oklab. Preview mask shows effect coverage while editing. **OK** applies the recoloring with the original source alpha. Gamut mapping reduces chroma at the adjusted lightness and hue when the result falls outside the target gamut (sRGB or supported Display P3).

Requires paint.net 5.2 or newer on Windows x64. The pack includes the bundled DLL.
