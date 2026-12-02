# Lightness / Contrast — paint.net plugin design

## 1. objective

Create a simple perceptual alternative to paint.net's Brightness / Contrast adjustment. Provide independent control over lightness and contrast, with a choice between additive Oklab lightness adjustment and multiplicative exposure adjustment in linear RGB relative luminance.

The plugin belongs to the perceptual adjustments suite alongside okLevels, Chroma / Hue, okCurves and okBalance. It should reuse their colour conversion and gamut-mapping infrastructure where applicable.

The purpose of this plugin is convenience. More elaborate tonal corrections belong in okLevels or okCurves.

### scope

- Global additive lightness or multiplicative exposure adjustment.
- Global contrast adjustment.
- Two processing modes: Oklab lightness and relative luminance.
- Colour-preserving reconstruction with gamut handling.
- Real-time preview, exact neutral-state passthrough and unmodified alpha.

No histograms, adjustable contrast pivot, gamma, separate exposure controls, vibrance, local contrast, soft clipping, or advanced settings are required for the initial release.

## 2. interface

Retain the familiar two-slider layout of the built-in Brightness / Contrast adjustment. Add a single processing-mode dropdown above the sliders.

```text
┌──────────────────────────────────────────────────────────┐
│ Lightness / Contrast                                  × │
│                                                          │
│ Mode          [ Oklab lightness                    ▾ ]   │
│                                                          │
│ Lightness     ├────────────●────────────┤ [   0 ] ↕     │
│ Contrast      ├────────────●────────────┤ [   0 ] ↕     │
│                                                          │
│ [ Reset ]                              [ OK ] [ Cancel ] │
└──────────────────────────────────────────────────────────┘
```

```text
Mode          [ Relative luminance                 ▾ ]
Exposure (EV) ├────────────●────────────┤ [ 0.0 ] ↕
Contrast      ├────────────●────────────┤ [   0 ] ↕
```

When Relative luminance is selected, the first slider is relabelled Exposure (EV) and displays exposure stops rather than lightness units. The dialog's title remains unchanged. Use native-looking controls and the host theme, with synchronized numerical inputs and slider positions.

| Control | Default | Range | Step | Behaviour |
|---|---|---|---|---|
| Mode | Oklab lightness | Oklab lightness / Relative luminance | — | Select the tonal quantity and reconstruction method |
| Lightness (Oklab mode) | 0 | −100 to +100 | 1 | Add an offset to Oklab L |
| Exposure (Relative luminance mode) | 0.0 EV | −4.0 to +4.0 EV | 0.1 EV | Multiply linear luminance by 2 raised to the exposure setting |
| Contrast | 0 | −100 to +100 | 1 | Scale tonal differences around a fixed neutral-gray pivot |

Both sliders are centred at zero. A lightness setting of +10 adds 0.10 to Oklab L. In relative luminance mode, +1 EV doubles the linear luminance and −1 EV halves it, before clipping and gamut handling. The two modes intentionally use different units and responses.

Changing mode retains the shared contrast setting and restores the last lightness or exposure setting for that mode (zero on first use). Recompute the preview from the original source; do not convert lightness units to exposure stops or try to match the appearance of the previous mode. Reset clears both stored brightness settings and contrast, then restores the default mode. Cancel discards the adjustment.

Suggested mode tooltips:

- **Oklab lightness:** Adjust perceived brightness while preserving hue and chroma where the RGB gamut permits.
- **Relative luminance:** Adjust exposure in stops and contrast in linear-light luminance, preserving RGB chromaticity where the RGB gamut permits.

## 3. processing modes

Both modes share the contrast gain function but use different brightness transformations and colour reconstruction methods.

| Property | Oklab lightness | Relative luminance |
|---|---|---|
| Tonal component | Oklab L | Linear RGB Y |
| Range | 0–1 | 0–1 |
| Brightness operation | Additive lightness offset | Multiplicative exposure gain |
| Interpretation | Approximately perceptually uniform lightness | Relative photometric luminance |
| Colour preservation | Oklab hue and absolute chroma, where possible | Linear RGB chromaticity, where possible |
| Out-of-gamut handling | Reduce Oklch chroma at fixed L and hue | Blend toward neutral at fixed Y |
| Intended use | General image editing and artwork | Exposure correction and linear-light tonal adjustment |

Relative luminance is not the same as HSL lightness, HSV value or gamma-encoded luma. For sRGB, calculate it from linearized RGB using the coefficients in section 5.

The two reconstruction methods intentionally have different colour behaviour. Relative luminance mode is not a promise to preserve Oklab chroma or hue exactly. Relative luminance mode provides an exposure-like linear-light gain; it cannot recover clipped source highlights or recreate scene-referred HDR data. Neither mode is a physically based lighting simulation.

## 4. tonal transformation

Use a shared contrast gain with a mode-specific brightness operation.

Let:

- `x` = original L or Y, normalized to [0, 1].
- `b` = Oklab lightness slider divided by 100.
- `e` = exposure slider in stops (EV).
- `c` = contrast slider divided by 100.
- `p` = contrast pivot in the selected tonal space.
- `g` = contrast gain.

```text
g = 2^(2c)
z = p + g * (x - p)

Oklab lightness:    y = clamp(z + b, 0, 1)
Relative luminance: y = clamp(z * 2^e, 0, 1)
```

Contrast is applied first and the lightness offset or exposure gain second. Clamp only the final result, rather than clipping intermediate values. This allows subsequent lightness or exposure correction to retain highlights that would otherwise be clipped by contrast alone. Negative intermediate luminance remains nonpositive under exposure scaling and is clamped to zero.

For exposure alone (`c = 0`), the transformation simplifies to `Y_new = clamp(Y * 2^e, 0, 1)`. This preserves the ratios between unclipped luminance values instead of lifting dark pixels by a fixed additive amount. The gain is reciprocal for equal positive and negative stop settings.

| Exposure | Linear luminance gain |
|---:|---:|
| −4 EV | 1/16 |
| −2 EV | 1/4 |
| −1 EV | 1/2 |
| 0 EV | 1 |
| +1 EV | 2 |
| +2 EV | 4 |
| +4 EV | 16 |

### 4.1. contrast response

The exponential gain gives reciprocal gains for equal positive and negative adjustments and keeps the response finite at the endpoints.

| Contrast slider | Gain |
|---:|---:|
| −100 | 0.25 |
| −50 | 0.5 |
| 0 | 1.0 |
| +50 | 2.0 |
| +100 | 4.0 |

Negative contrast compresses tonal differences, positive contrast expands them. Zero contrast leaves them unchanged. The minimum setting does not flatten the image completely, and the maximum setting is not a threshold operation. These are deliberate design choices; the gain range may be tuned after visual testing.

### 4.2. contrast pivot

Use the same neutral gray as the fixed pivot in both modes:

```text
Oklab lightness:    p = 0.5
Relative luminance: p = 0.125
```

For a neutral sRGB colour, Oklab lightness is approximately the cube root of relative luminance, so `0.5^3 = 0.125`. Both pivots therefore correspond to approximately the same displayed neutral gray (sRGB 99/255).

Using a luminance pivot of 0.5 would instead anchor contrast around a much brighter gray (sRGB 188/255). Matching the pivots avoids this unnecessary discrepancy. It does not make the two transfer functions perceptually equivalent.

### 4.3. endpoint behaviour

The transformation is monotonic for any permitted settings. Pixels can reach pure black or white through deliberate clipping. At zero contrast, raising Oklab lightness lifts blacks and lowering it suppresses whites; this is the intended behaviour of an additive brightness adjustment. In relative luminance mode, exposure alone leaves pure black unchanged at every setting, while negative exposure lowers white and positive exposure can clip bright tones. Nonzero contrast may still lift blacks.

No soft clipping is performed. Users who need highlight or shadow roll-off should use okLevels or okCurves.

## 5. colour processing

### 5.1. Oklab lightness

1. Decode sRGB to linear RGB.
2. Convert to Oklab `(L, a, b)`.
3. Calculate the new lightness `L_new` using the tonal transformation with pivot 0.5.
4. Retain the original opponent-colour components if the resulting colour is in gamut.
5. Otherwise, convert to Oklch and reduce chroma at fixed `L_new` and hue until the result is in gamut.
6. Convert back to linear RGB and encode to sRGB.

```text
L_new = tone_lightness(L, lightness, contrast)
C = hypot(a, b)
C_new = min(C, C_max(L_new, h))
```

Here `C_max` is the maximum in-gamut chroma at the requested lightness and hue, supplied by the shared gamut-mapping library. An in-gamut test should precede boundary lookup. Verify the final RGB result and correct for lookup-table approximation if necessary.

This is the absolute-chroma preservation mode used by okLevels. No chroma-mode selector is necessary for this plugin. Hue and chroma are unchanged where the gamut permits; at pure black or white chroma must be zero, and hue is undefined.

### 5.2. Relative luminance

Calculate relative luminance from linear sRGB:

```text
Y = 0.2126 * R + 0.7152 * G + 0.0722 * B
Y_new = tone_luminance(Y, exposure, contrast)
```

The coefficients are for the sRGB/Rec. 709 primaries. Do not apply them directly to gamma-encoded RGB. Other RGB working spaces would require their corresponding luminance coefficients.

Initially reconstruct the colour by scaling linear RGB uniformly:

```text
rgb_scaled = rgb * (Y_new / Y)
```

With zero contrast and no clipping, this is equivalent to multiplying each linear RGB channel by `2^e`. This preserves RGB chromaticity and produces exactly the requested relative luminance, up to floating-point error. It also preserves Oklab hue before gamut mapping, but scales Oklab L and chroma together rather than holding chroma constant.

If the input luminance is zero (or effectively zero), there is no meaningful chromaticity to retain. Return the neutral linear RGB colour `(Y_new, Y_new, Y_new)` instead.

### 5.3. luminance-preserving gamut handling

Uniform RGB scaling can push a brightened colour beyond the upper RGB gamut boundary. Independent channel clipping would change the requested relative luminance and can introduce unwanted colour shifts.

Instead, blend the scaled colour toward a neutral gray of the same relative luminance by the minimum amount necessary to enter gamut.

```text
gray = (Y_new, Y_new, Y_new)
d = rgb_scaled - gray
rgb_out = gray + t * d
```

Choose the largest feasible `t` in [0, 1]. For each channel:

```text
if d_i > 0: t <= (1 - Y_new) / d_i
if d_i < 0: t <= Y_new / (-d_i)
```

Take the minimum of all applicable bounds and 1, then clamp `t` to [0, 1]. Both endpoints of the interpolation have luminance `Y_new`, so every intermediate result has that same luminance. In-gamut scaled colours bypass this operation entirely.

Unlike the Oklab mode, this gamut mapping preserves the direction of colour displacement from neutral in linear RGB, not necessarily Oklch hue. It is chosen to prioritize accurate luminance, simplicity and speed. At target luminance zero or one, return pure black or white directly.

A constant-luminance, constant-Oklch-hue gamut mapper could be investigated later if visual tests reveal objectionable hue drift. It is not an MVP requirement.

## 6. reference implementation

Pseudocode assumes normalized, straight-alpha sRGB input and a shared library for colour conversion and gamut mapping. Adapt pixel access and alpha representation to the host API.

```text
function tone_lightness(L, lightness, contrast):
    gain = exp2(2 * contrast / 100)
    return clamp(0.5 + gain * (L - 0.5) + lightness / 100, 0, 1)

function tone_luminance(Y, exposure, contrast):
    gain = exp2(2 * contrast / 100)
    return clamp((0.125 + gain * (Y - 0.125)) * exp2(exposure), 0, 1)

function adjust(pixel, settings):
    active_brightness = settings.lightness if settings.mode == OKLAB_LIGHTNESS
                        else settings.exposure
    if active_brightness == 0 and settings.contrast == 0:
        return pixel
    if pixel.alpha == 0:
        return pixel

    rgb = srgb_to_linear(pixel.rgb)

    if settings.mode == OKLAB_LIGHTNESS:
        lab = linear_rgb_to_oklab(rgb)
        L_new = tone_lightness(lab.L, settings.lightness,
                               settings.contrast)

        if L_new == lab.L:
            return pixel
        if L_new <= 0:
            result = (0, 0, 0)
        else if L_new >= 1:
            result = (1, 1, 1)
        else:
            result = gamut_map_oklab(L_new, lab.a, lab.b)
            # returns linear RGB, preserving L and hue

    else:
        Y = dot(rgb, (0.2126, 0.7152, 0.0722))
        Y_new = tone_luminance(Y, settings.exposure,
                               settings.contrast)

        if Y_new == Y:
            return pixel
        if Y_new <= 0:
            result = (0, 0, 0)
        else if Y_new >= 1:
            result = (1, 1, 1)
        else if Y <= 1e-8:
            result = (Y_new, Y_new, Y_new)
        else:
            scaled = rgb * (Y_new / Y)
            result = gamut_map_at_constant_Y(scaled, Y_new)

    encoded = linear_to_srgb(result)
    return pixel_with_rgb_and_original_alpha(encoded, pixel.alpha)
```

A final numerical clamp may correct tiny floating-point excursions, but must not be used as the primary gamut-mapping algorithm. Quantize only at the output stage. If the host uses premultiplied alpha, unpremultiply before colour processing and premultiply afterward as required.

```mermaid
flowchart TD
    A[Source sRGB pixel] --> B{Neutral settings or transparent?}
    B -->|Yes| C[Return original pixel]
    B -->|No| D[Decode to linear RGB]
    D --> E{Processing mode}
    E -->|Oklab lightness| F[Convert to Oklab]
    F --> G[Adjust L]
    G --> H[Hue-preserving chroma reduction if needed]
    E -->|Relative luminance| I[Calculate Y]
    I --> J[Apply contrast and exposure to Y, then scale RGB]
    J --> K[Constant-Y gamut handling if needed]
    H --> M[Encode to sRGB]
    K --> M
    M --> N[Output with original alpha]
```

## 7. performance

- Precalculate contrast gain, lightness offset and exposure multiplier when settings change, not per pixel.
- Reuse the shared sRGB decoding table for 8-bit input.
- Reuse the suite's Oklab conversion and gamut-boundary implementation.
- Skip gamut mapping when the reconstructed colour is already in gamut.
- Process pixels independently using the host's supported parallel or GPU rendering model.
- Return the source pixel directly for neutral settings, fully transparent pixels, and unchanged tonal values.

A histogram, image-wide analysis pass or persistent per-pixel cache is unnecessary. The luminance mode is especially inexpensive because it requires no Oklab conversion, cube roots, trigonometry or gamut-boundary search.

The implementation must verify paint.net SDK compatibility and its source colour/alpha conventions. Initial scope assumes sRGB SDR input; wide-gamut and HDR support are not specified here.

## 8. testing and demonstrations

| Test | Expected result |
|---|---|
| Both active sliders zero, either mode | Pixel-identical output |
| Exposure only, +1 EV or −1 EV | In-gamut, unclipped luminance doubles or halves respectively |
| Exposure only, pure black | Remains pure black at every EV setting |
| Exposure only, two unclipped luminance values | Their luminance ratio remains constant |
| Contrast and exposure combined | Contrast is applied first; clamp only the final target luminance |
| Neutral grayscale ramp | Monotonic tonal mapping; no colour cast |
| Neutral pivot, contrast only | Pivot gray remains unchanged in both modes within quantization tolerance |
| Uniform Oklab lightness colour wheel | Oklab-mode contrast/brightness produces uniform output L, subject to numerical tolerance |
| Saturated coloured ramps | Oklab mode retains hue and absolute chroma where possible |
| In-gamut luminance scaling | Target Y and original linear RGB chromaticity preserved |
| Out-of-gamut luminance scaling | Target Y preserved; chromatic displacement reduced only as needed |
| Pure black and near-black | No division by zero, NaNs or unintended colour cast |
| Pure white and extreme adjustments | Finite, in-gamut output |
| Transparent and semi-transparent pixels | Alpha unchanged; fully transparent pixels passed through |
| Mode switching and repeated previews | Render from source, not cumulatively from previous preview |

### demonstration images

1. **Uniform-lightness colour wheel:** compare Oklab mode with paint.net's Brightness / Contrast at a matched tonal change. Measure variation in Oklab lightness and hue drift. Use modest adjustments as well as a clipping stress test.
2. **Grayscale ramp:** compare an additive Oklab lightness adjustment with multiplicative exposure at a matched midgray output. This reveals their distinct shadow and highlight responses without confounding colour changes. Include a +1 EV and −1 EV example to demonstrate the linear-light scaling.
3. **Coloured lightness ramps:** increase contrast and compare hue preservation, clipping and chroma behaviour across all three adjustments.
4. **Dark portrait or saturated artwork:** show the practical effect at approximately matched output lightness, rather than assuming equal slider values imply equivalent transformations.

Measure L and Y errors against each mode's own requested target. Compare hue errors only for pixels with meaningful chroma, and report out-of-gamut pixels separately. In luminance mode, measure linear RGB chromaticity error before gamut mapping and luminance error after it.

The native adjustment must be tested in paint.net itself before making quantitative claims about its behaviour. A generic RGB brightness/contrast implementation is not a substitute for a verified native render.

## 9. MVP and acceptance criteria

The initial release is complete when the two processing modes, two sliders, live preview and reset behaviour work reliably, and the colour processing passes the tests above.

No advanced panel or separate gamut-mapping options are needed. The plugin should remain the simplest adjustment in the suite: use Lightness / Contrast for quick global corrections, okLevels for endpoint and gamma control, and okCurves for more elaborate tonal and colour-dependent adjustments.

### provisional decisions

- The contrast gain range of 0.25× to 4×, additive Oklab lightness response, and exposure range of ±4 EV in 0.1 EV steps are proposed defaults, not measured equivalents of paint.net's built-in adjustment. Contrast-before-exposure and separate remembered values for the two brightness modes are also provisional UI and processing choices.
- Both contrast pivots use the same neutral gray; this choice should be evaluated against practical images.
- Relative luminance mode deliberately prioritizes target luminance and linear RGB chromaticity over exact Oklch hue preservation during gamut mapping.
- The paint.net SDK integration and preview performance are unverified.
