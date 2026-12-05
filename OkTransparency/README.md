# okTransparency

**Adjustments → okTransparency** reduces the opacity of matching colors throughout the active selection. Sample the canvas into paint.net's primary color before opening the effect, or click and drag on the built-in **Oklch color wheel**. Angle controls hue, distance from the center controls chroma, and the slider sets Oklch lightness. The fields beside the wheel accept HSV, Oklch, and sRGB hex values. At 0% and 100% lightness the wheel is black or white, respectively. Oklch chroma is limited to the sRGB gamut for the selected lightness and hue.

- **Perceptual** measures Oklab color distance. **Lightness** and **Chroma** match one component. **Hue** measures the shortest angular distance and fades out the match on near-neutral pixels. **Custom** weights lightness, chroma and hue independently.
- **Tolerance** defines the fully matched range. **Softness** extends the transition beyond it. Each mode remembers both values while the dialog is open. In Hue mode, 0.100 represents 18°.
- **Strength** scales how much existing alpha is removed. **Invert match** targets the complementary range. **Preview mask** displays the final effect amount, including strength and inversion. Click **OK** to apply the transparency.
- **Decontaminate edge colors** can reduce fringes when the target is a known flat matte. It reconstructs the edge color in linear RGB and is available for non-inverted matches.

Requires paint.net 5.2 or newer on Windows x64. See the pack installation instructions for the bundled DLL. The shared matching shader lives in [Shared/ColorMatchShader.cs](../Shared/ColorMatchShader.cs).
