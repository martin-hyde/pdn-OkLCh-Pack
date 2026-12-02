# okB&W — paint.net plugin design

## 1. Objective

Provide a perceptual black-and-white adjustment based on Oklab lightness, with independent control over the tonal contribution of different hues and chroma levels.

Unlike a simple desaturation adjustment, okB&W allows users to control how colours are translated into shades of gray before removing their chromatic components. Its default conversion preserves Oklab lightness as closely as the output bit depth permits.

The plugin belongs to the perceptual adjustments suite alongside okLevels, Chroma / Hue, okCurves, okBalance and Lightness / Contrast. It should reuse the suite's colour conversion and tonal adjustment functions.

### Scope

- Perceptual grayscale conversion by setting Oklch chroma to zero.
- Global lightness and contrast adjustments.
- Eight independent, smoothly interpolated hue weightings.
- Chroma weighting to control the lightness of more colourful pixels.
- Editable photographic colour filter presets.
- Real-time preview and preservation of source alpha.

Relative luminance, exposure, gamma, black and white points, local contrast, film emulation, grain and tinting are outside the scope of this plugin. More elaborate tonal adjustments belong in okLevels or okCurves; tinting belongs in okBalance or a gradient map.

## 2. Interface

Use a conventional slider-based adjustment dialog consistent with paint.net and the rest of the plugin pack. All hue controls should be visible simultaneously, rather than hidden behind a channel selector or separate tabs.

```text
┌──────────────────────────────────────────────────────────┐
│ okB&W                                                 ×  │
│                                                          │
│ Filter       [ None                               ▾ ]   │
│                                                          │
│ Lightness    ├────────────●────────────┤ [   0 ] ↕      │
│ Contrast     ├────────────●────────────┤ [   0 ] ↕      │
│                                                          │
│ Hue weighting                                            │
│                                                          │
│ ■ Red        ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Orange     ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Yellow     ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Green      ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Cyan       ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Blue       ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Purple     ├────────────●────────────┤ [   0 ] ↕      │
│ ■ Magenta    ├────────────●────────────┤ [   0 ] ↕      │
│                                                          │
│ Chroma       ├────────────●────────────┤ [   0 ] ↕      │
│                                                          │
│ [ Reset ]                              [ OK ] [ Cancel ] │
└──────────────────────────────────────────────────────────┘
```

The mockup is schematic. The hue swatches should be coloured, with a fixed lightness and moderate in-gamut chroma. Use native-looking sliders, synchronized numerical inputs, and the host theme. The swatches indicate the source colours being weighted, not the resulting gray values.

| Control | Default | Range | Step | Behaviour |
|---|---:|---|---:|---|
| Filter | None | None / Yellow / Orange / Red / Green / Blue / Custom | — | Populate hue weightings |
| Lightness | 0 | -100 to +100 | 1 | Add a global offset to Oklab L |
| Contrast | 0 | -100 to +100 | 1 | Expand or compress lightness differences |
| Red | 0 | -100 to +100 | 1 | Lighten or darken red source pixels |
| Orange | 0 | -100 to +100 | 1 | Lighten or darken orange source pixels |
| Yellow | 0 | -100 to +100 | 1 | Lighten or darken yellow source pixels |
| Green | 0 | -100 to +100 | 1 | Lighten or darken green source pixels |
| Cyan | 0 | -100 to +100 | 1 | Lighten or darken cyan source pixels |
| Blue | 0 | -100 to +100 | 1 | Lighten or darken blue source pixels |
| Purple | 0 | -100 to +100 | 1 | Lighten or darken purple source pixels |
| Magenta | 0 | -100 to +100 | 1 | Lighten or darken magenta source pixels |
| Chroma weighting | 0 | -100 to +100 | 1 | Lighten or darken colourful pixels relative to neutral pixels |

Positive hue weights lighten their respective colours; negative weights darken them. Positive chroma weighting lightens colourful pixels, while negative chroma weighting darkens them. Neither control changes the final chroma, which is always zero.

Suggested tooltip for Chroma: “Adjust the brightness of more colourful pixels in the black-and-white result.” The control may be labelled Chroma weighting if dialog space permits, to avoid confusion with saturation.

Reset restores all controls to zero and selects None. Selecting None clears the eight hue weights without changing global lightness, contrast or chroma weighting. A filter preset likewise changes only the hue weights. Editing a hue weight manually changes the selected filter to Custom. Custom is a display state, not an additional processing mode. Cancel discards the adjustment; previews must always be derived from the original source, never from a previous preview.

## 3. Default grayscale conversion

Convert the source sRGB pixel to linear RGB and then to Oklab `(L, a, b)`. Without additional adjustments, the resulting colour is simply:

```text
L_out = L
lab_out = (L_out, 0, 0)
```

For a neutral Oklab colour, all three linear sRGB channels are approximately `L_out^3`. Therefore, a grayscale pixel can be generated directly without the full inverse Oklab matrix multiplication:

```text
v_linear = L_out^3
v_srgb = srgb_encode(v_linear)
out = (v_srgb, v_srgb, v_srgb, alpha)
```

Use the standard sRGB transfer function:

```text
srgb_encode(v) = 12.92 * v                     if v <= 0.0031308
               = 1.055 * v^(1/2.4) - 0.055     otherwise
```

Quantize only when writing the final output. Oklab lightness is approximately perceptually uniform; the default conversion is not a measurement of photometric luminance, nor does it guarantee an exact subjective brightness match for every observer and viewing condition.

As all outputs are neutral and L is clamped to [0, 1], no chromatic gamut mapping is required. Do not introduce a gamut-mapping selector or reuse a chroma-preserving reconstruction path unnecessarily.

## 4. Hue weighting

### 4.1. Hue anchors

Calculate the original Oklch hue and chroma from the Oklab opponent channels:

```text
C = sqrt(a*a + b*b)
H = atan2(b, a) * 180/pi
H = (H + 360) mod 360
```

Use the following fixed Oklch hue anchors. These are approximate perceptual colour categories, not conventional HSV hue positions.

| Control | Oklch hue |
|---|---:|
| Red | 25° |
| Orange | 55° |
| Yellow | 100° |
| Green | 145° |
| Cyan | 195° |
| Blue | 255° |
| Purple | 290° |
| Magenta | 335° |

The intervals are intentionally unequal. In particular, Oklch red is not located at 0°, and the interval between magenta and red crosses the hue seam.

### 4.2. Periodic interpolation

Treat the eight sliders as control points on a circular transfer function mapping source hue to a signed lightness offset. For a hue between adjacent anchors `H_i` and `H_j`, interpolate their normalized slider values using smoothstep:

```text
u = clamp((H - H_i) / (H_j - H_i), 0, 1)
s = u*u*(3 - 2*u)
W(H) = (1-s)*w_i + s*w_j
```

Here `w_i` and `w_j` are the corresponding slider values divided by 100. For the final interval, use the red anchor at 385° and add 360° to source hues below 25°.

This function is periodic, bounded by the two adjacent weights, and continuously differentiable at the anchors and seam. Only adjacent controls contribute to a given hue. When all eight controls have the same value, the interpolated weight is constant for every hue. Avoid hard hue bins, which can introduce visible discontinuities, and unrestricted cubic splines, which can overshoot the requested weight range.

### 4.3. Chroma-dependent attenuation

Hue is undefined for neutral colours and unstable for nearly neutral colours. A small numerical change in a or b must not cause a nearly gray pixel to become dramatically brighter or darker.

Scale hue weighting by a continuous function of the source chroma:

```text
G(C) = smoothstep(0.005, 0.08, C)
Delta_L_hue = 0.25 * W(H) * G(C)
```

where `smoothstep(lo, hi, x)` first normalizes and clamps `x` between the two thresholds, then evaluates `t*t*(3-2*t)`.

The proposed maximum hue adjustment is ±0.25 Oklab lightness units. Below C = 0.005 the hue contribution is zero; above C = 0.08 it reaches full strength. Skip hue calculation when the attenuation is zero. Exact neutral input is unaffected by hue weights at every slider setting.

Absolute chroma is used rather than gamut-relative chroma so that a near-black or near-white pixel with a very small absolute chroma is not strongly weighted simply because it is close to its local gamut boundary. These thresholds and maximum offsets are tuning parameters, not new user controls.

## 5. Chroma weighting

Chroma weighting adjusts the tonal contribution of colourful pixels independently of their hue. For example, it can emphasize colourful objects against a neutral background or darken colourful areas for a more subdued monochrome rendering.

Use a bounded, monotonic function of absolute source Oklch chroma:

```text
q = clamp(C / 0.25, 0, 1)
Delta_L_chroma = 0.25 * (chroma_weight / 100) * q
```

A neutral pixel receives no offset. At maximum positive or negative slider values, a pixel with chroma 0.25 or higher receives an offset of +0.25 or -0.25 respectively. Less colourful pixels receive proportionally smaller offsets. The plateau prevents the adjustment from growing without bound for unusually high chroma.

The chroma slider uses absolute chroma, not saturation relative to the available RGB gamut. This provides a predictable response across hues and lightness levels and avoids additional gamut-boundary lookup costs.

Chroma weighting and hue weighting are intentionally additive. Both operate on the original source colour. They may reinforce or counteract one another, and neither changes the input to the other. Extreme combined settings can deliberately clip tones. The output is always grayscale.

## 6. Global lightness and contrast

Reuse the Oklab-mode tonal function from Lightness / Contrast to maintain consistent behaviour across the pack. There is no relative luminance mode or exposure slider.

```text
L_weighted = L + Delta_L_hue + Delta_L_chroma
gain = 2^(2 * contrast / 100)
L_out = clamp(0.5 + gain * (L_weighted - 0.5)
              + lightness / 100, 0, 1)
```

The contrast pivot is L = 0.5, corresponding to approximately sRGB 99/255 for a neutral gray. Contrast gain ranges from 0.25 at -100 to 4 at +100. A lightness value of +10 adds 0.10 Oklab lightness units.

Apply the colour-dependent offsets first, global contrast second, and global lightness last. Clamp only once, at the final output. This allows subsequent global corrections to recover values that would have been clipped by an intermediate clamp. Contrast scales both the source tonal differences and the colour-dependent offsets.

At all-zero settings, the transformation reduces to `L_out = L`. This is a neutral grayscale conversion, not a passthrough for coloured input. An already grayscale 8-bit source should round-trip without change at default settings (a direct copy of equal-channel source pixels guarantees this).

## 7. Filter presets

Provide editable approximations of common black-and-white photographic colour filters. These are ordinary slider presets, not different algorithms, and selecting one must not alter global lightness, contrast or chroma weighting.

The following initial values are proposed for visual testing:

| Filter | Red | Orange | Yellow | Green | Cyan | Blue | Purple | Magenta |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| None | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| Yellow | +10 | +15 | +20 | +5 | -15 | -30 | -20 | -5 |
| Orange | +25 | +35 | +20 | -10 | -35 | -50 | -30 | 0 |
| Red | +45 | +25 | +5 | -30 | -60 | -65 | -35 | +15 |
| Green | -35 | -20 | +10 | +40 | +15 | -10 | -25 | -35 |
| Blue | -35 | -45 | -40 | -15 | +20 | +40 | +25 | -5 |

A yellow filter moderately darkens blue skies; orange and red produce stronger separation between warm colours and cool skies. Green emphasizes vegetation and suppresses reds, while blue emphasizes cool colours and suppresses warm colours.

These are creative presets inspired by photographic filters. They are not calibrated simulations of optical filter transmission, film spectral sensitivity or any particular film stock. RGB input does not contain sufficient spectral information for an exact physical reconstruction.

## 8. Rendering pipeline

```mermaid
flowchart TD
    A[Source sRGB pixel] --> B[Linearize RGB]
    B --> C[Convert to Oklab]
    C --> D[Calculate original chroma and hue if required]
    D --> E[Interpolate hue weight and attenuate by chroma]
    D --> F[Calculate chroma weighting]
    E --> G[Add both offsets to original L]
    F --> G
    G --> H[Apply global contrast and lightness]
    H --> I[Clamp L to 0–1]
    I --> J[Set a and b to zero]
    J --> K[Cube L and encode to sRGB]
    K --> L[Write identical RGB channels and original alpha]
```

### Reference pseudocode

```text
function render_pixel(src, settings):
    if src.r == src.g == src.b and
       settings.lightness == 0 and settings.contrast == 0:
        return src

    lab = srgb_to_oklab(src.rgb)
    L = lab.L
    C = 0
    delta_hue = 0
    delta_chroma = 0

    if settings.any_hue_weight or settings.chroma_weight != 0:
        C = sqrt(lab.a * lab.a + lab.b * lab.b)

    if settings.any_hue_weight and C > 0.005:
        H = wrap_degrees(atan2(lab.b, lab.a) * 180 / pi)
        weight = periodic_hue_weight(H, settings.hue_weights)
        gate = smoothstep(0.005, 0.08, C)
        delta_hue = 0.25 * weight * gate

    if settings.chroma_weight != 0:
        q = clamp(C / 0.25, 0, 1)
        delta_chroma = 0.25 * settings.chroma_weight / 100 * q

    L_weighted = L + delta_hue + delta_chroma
    L_out = clamp(0.5 + settings.contrast_gain * (L_weighted - 0.5)
                  + settings.lightness / 100, 0, 1)

    gray = quantize(srgb_encode(L_out * L_out * L_out))
    return Pixel(gray, gray, gray, src.alpha)
```

`periodic_hue_weight` returns a value in [-1, 1]. `contrast_gain` and `any_hue_weight` are calculated whenever settings change. The pseudocode assumes straight-alpha source RGB. If the host supplies premultiplied buffers, decode to straight colour before processing and re-premultiply on output as required by the host contract. Fully transparent pixels may be processed normally; do not alter their alpha.

## 9. Performance and shared backend

- Reuse the shared sRGB-to-linear and linear RGB-to-Oklab conversion functions.
- Reuse the existing Oklab contrast gain and lightness offset semantics. Apply the final clamp only after the hue and chroma offsets have been incorporated.
- For 8-bit source images, use the existing 256-entry sRGB linearization lookup table when applicable.
- Skip `sqrt` and `atan2` entirely when hue and chroma weights are all zero. Skip `atan2` whenever hue weighting is inactive or its attenuation is zero.
- Evaluate the hue interpolation directly or precompute a small periodic lookup table when settings change. If using a table, linearly interpolate adjacent entries and wrap the final entry to the first to avoid seam errors. Validate approximation against the reference function.
- Calculate the contrast gain and normalized slider values outside the per-pixel loop.
- Encode the neutral output once per pixel, then write the same gray value to every RGB channel.
- Use floating-point arithmetic until final output quantization. Preserve alpha exactly and respect the host's selection and rendering conventions.
- Parallelize independent rendering regions using the host's supported effect pipeline. Cancel obsolete previews as settings change.

No gamut boundary table, output colour search or inverse chromatic conversion is required. This should make okB&W one of the simpler and cheaper effects in the pack.

The paint.net SDK version, available custom-dialog controls and rendering architecture must be verified before selecting concrete implementation APIs. CPU processing is sufficient as the initial target; GPU acceleration is not an MVP requirement.

## 10. Demonstrations

### Uniform-lightness colour wheel

Use the same lossless, approximately uniform-Oklab-lightness colour wheel used for the Chroma / Hue demonstration.

1. Compare the original, paint.net's built-in Black and White, and default okB&W.
2. Measure the variation of output Oklab lightness around an in-gamut ring of fixed source chroma.
3. Apply the Red preset or manually lighten warm hues and darken cool hues. Show the slider settings beside the result.

Default okB&W should produce nearly uniform gray. Hue weighting should produce smoothly varying tones, rather than hard colour boundaries. The exact native Black and White result must be measured before making comparative claims.

### Hue and chroma matrix

Generate a lossless chart at fixed Oklab lightness with hue varying horizontally and absolute chroma varying vertically, keeping all source colours inside sRGB gamut. Include an achromatic row.

- Apply a single positive hue weight: the relevant hue range should brighten smoothly, with less effect toward neutral gray.
- Apply positive chroma weighting: the more colourful rows should brighten independently of hue.
- Apply negative chroma weighting: the same rows should darken.

The gray row should remain unchanged by either operation. The chart also reveals discontinuities around the 0°/360° seam and quantization artifacts.

### Photographic comparison

Use a landscape with blue sky, white clouds and green vegetation. Compare the default grayscale result to Yellow, Red and Green presets. Use the same source, with unchanged global lightness and contrast for the filter comparison. A second portrait demonstration can show adjustment of skin tones using Red and Orange weighting without affecting neutral backgrounds.

The practical selling point is not that every image looks better by default, but that tonal separation between source colours can be adjusted directly without masks or manual channel mixing.

## 11. Acceptance tests

| Test | Expected result |
|---|---|
| All controls at default | Output has equal RGB channels; output L matches source L within output quantization tolerance |
| Neutral 8-bit ramp at defaults | Exact RGB and alpha passthrough |
| Pure black and white at defaults | Remain black and white |
| Uniform-lightness hue wheel at defaults | No systematic hue-dependent variation in output L, aside from source variation and quantization |
| Neutral ramp with extreme hue/chroma weights | Unchanged when global tonal settings are zero |
| Hue anchor with C >= 0.08 | Hue offset matches selected anchor value times 0.25 before global adjustment and clipping |
| One hue weight changed | Only neighbouring hue intervals are affected; no hard transitions |
| Equal hue weights | Hue-independent offset for equal-chroma source pixels |
| Hue seam | Interpolated values and slopes are continuous across 0°/360° |
| Near-neutral noise | Hue-weighted offsets smoothly approach zero as source chroma decreases |
| Chroma-only ramp at fixed L and H | Monotonic output L with respect to C, direction determined by slider sign, until clipping or plateau |
| Combined hue and chroma weighting | Offsets add using the original source components |
| Contrast pivot gray | L = 0.5 remains unchanged by contrast alone, within quantization tolerance |
| Intermediate out-of-range L | Final output follows the single-clamp reference calculation |
| Extreme slider settings | No NaN, infinity, overflow or non-neutral output |
| Alpha gradient | Source alpha is preserved, subject to the host's buffer representation |
| Preset selection and manual editing | Presets populate only hue sliders; editing selects Custom; Reset clears every control |
| Tiled and full-image rendering | Identical output regardless of tile order or thread count |
| Preview and final application | Identical settings produce the same output without cumulative processing |

For pre-quantization tests, compare against a double-precision reference implementation with an initial absolute tolerance of 1e-5 for normalized lightness. For final 8-bit tests, allow at most one code value of difference per RGB channel from the reference; exact-neutral passthrough and alpha preservation should be tested separately with exact equality. These are proposed engineering tolerances and should be confirmed against the shared backend and host pixel format.

## 12. Development roadmap

| Stage | Deliverable |
|---|---|
| 0.1 | Default Oklab grayscale conversion, global lightness and contrast |
| 0.2 | Eight hue controls, periodic interpolation and near-neutral attenuation |
| 0.3 | Chroma weighting and editable filter presets |
| 1.0 | UI polish, shared backend integration, performance testing, documentation and demonstrations |

All features listed in section 1 are intended for the initial public release. No advanced panel or additional processing mode is necessary.

## 13. Provisional design decisions

The following values are initial defaults, not experimentally validated optima:

- Eight hue anchors at the angles in section 4.1.
- Smoothstep interpolation rather than a more elaborate periodic spline.
- Maximum hue and chroma offsets of ±0.25 L each.
- Hue attenuation thresholds of C = 0.005 and C = 0.08.
- Chroma weighting normalization at C = 0.25.
- Filter preset values in section 7.
- Reference implementation tolerances and rendering optimizations.

Tune these against technical charts, portraits and landscape photographs. Preserve the simple interface and consistent tonal response of the pack; do not expose internal tuning constants unless a clear user need emerges.
