# perceptual levels — paint.net plugin design

## 1. objective

Create a direct upgrade to paint.net's built-in Levels adjustment, retaining its familiar interface while introducing perceptual lightness adjustment, hue-preserving gamut mapping, soft clipping, and independent shadow and highlight gamma. The default workflow should be no more complicated than the original Levels dialog.

## 2. interface

Retain the opposing vertical input and output histograms, gradient bars, draggable handles, numeric fields, colour swatches, and RGB channel checkboxes (where applicable).

```text
┌──────────────────────────────────────────────────────────────┐
│ Perceptual Levels                                         ×  │
│                                                              │
│ Colour space: [ Oklab — perceptual lightness           ▾ ]   │
│                                                              │
│ Input histogram       Input      Output     Output histogram │
│             ▏         [92.0] ▓  ▓ [100.0]   ▏                │
│          ▂▃▅▏          swatch ▓  ▓  swatch   ▏▃▂              │
│        ▂▅██▏                 ▒  ▒           ▏██▅             │
│       ▅████▏                 ▒  ▒ [ 1.00]   ▏████▅           │
│         ▅██▏                 ░  ░  swatch   ▏███▃            │
│           ▃▏          swatch ░  ░  swatch   ▏▃▂              │
│             ▏         [ 8.0] ░  ░ [  0.0]   ▏                │
│                                                              │
│ Chroma preservation: [ Absolute                       ▾ ]   │
│                                                              │
│ ▸ Advanced adjustments                                      │
│                                                              │
│ [ Auto ▾ ] [ Reset ]                       [ OK ] [ Cancel ] │
└──────────────────────────────────────────────────────────────┘
```

The mockup is schematic, not a pixel-accurate layout. The upper and lower handles control white and black points; the middle output handle controls gamma, following the existing Levels convention. Histograms must reflect the selected colour space. In perceptual mode, swatches are neutral lightness references rather than representations of every affected colour.

### advanced adjustments (collapsed by default)

| Control | Default | Range / behaviour |
|---|---:|---|
| Shadow softness | 0% | 0–100% |
| Highlight softness | 0% | 0–100% |
| Split gamma | Off | Replaces the single gamma control when enabled |
| Shadow gamma | 1.00 | 0.10–10.00 (proposed) |
| Midpoint | 50% | Interior of normalized tonal range |
| Highlight gamma | 1.00 | 0.10–10.00 (proposed) |

Numeric inputs and draggable handles must remain synchronized. Preview updates should be cancellable or coalesced while dragging. Reset restores neutral settings in the selected mode. Cancel discards the adjustment.

## 3. colour space modes

| Mode | Adjustment | Histogram |
|---|---|---|
| Oklab (default) | Perceptual lightness | Oklab L |
| RGB | Conventional per-channel levels in encoded sRGB | Overlaid RGB |
| Linear RGB | Per-channel levels in linear-light RGB | Overlaid linear RGB |

In RGB modes, display the original red, green, and blue channel checkboxes. Disabled channels pass through unchanged. Hide chroma preservation controls in these modes.

Oklab and Oklch need not be separate user-facing modes: they share the same lightness component. Oklch is used internally to manage chroma and hue.

Display lightness as 0–100 in perceptual mode, 0–255 in conventional RGB mode, and 0–100% in linear RGB mode. Internal computations use normalized values.

## 4. tonal transformation

### parameters

| Parameter | Default (normalized) |
|---|---:|
| Input black point | 0 |
| Input white point | 1 |
| Output black point | 0 |
| Output white point | 1 |
| Gamma | 1 |

For input intensity or lightness `x`, conventional levels performs:

```text
n = clamp((x - input_black) / (input_white - input_black), 0, 1)
m = pow(n, 1 / gamma)
y = output_black + m * (output_white - output_black)
```

Require `input_black < input_white`, `output_black <= output_white`, and `gamma > 0`. Gamma above 1 brightens midtones. Gamma below 1 darkens them.

In perceptual mode, apply this transformation only to Oklab L; in RGB modes, apply it independently to enabled channels.

### soft clipping

Introduce adjustable toe and shoulder regions around the nominal input black and white points. The toe compresses shadows instead of immediately clipping them; the shoulder does the equivalent for highlights. At zero softness, the transformation is identical to conventional hard clipping.

The following is a candidate smooth approximation to hard clipping, applied before gamma:

```text
P(t, s):
    if s == 0: return max(t, 0)
    if t <= -s: return 0
    if t >=  s: return t
    return (t + s)^2 / (4 * s)

n = (x - input_black) / (input_white - input_black)
m = P(n, shadow_width) - P(n - 1, highlight_width)
```

Constrain the widths so their transition regions do not overlap. Clamp the result to [0, 1] as a numerical safeguard. With nonzero softness, nominal input points no longer necessarily map exactly to output endpoints; label and document this behaviour. The precise mapping from UI percentages to widths should be tuned against representative images before release.

### split gamma

Replace the single gamma control with independently adjustable shadow and highlight gamma values separated by a normalized midpoint `p`.

A reference piecewise function is:

```text
if n <= p:
    m = p * pow(n / p, 1 / shadow_gamma)
else:
    m = 1 - (1 - p) * pow((1 - n) / (1 - p), 1 / highlight_gamma)
```

This preserves the pivot and endpoints, but can introduce a derivative discontinuity at the pivot. Use a monotonic cubic transition around the pivot to smooth the join. The exact smoothing width and interpolation method remain implementation decisions; test extreme gamma settings for monotonicity and banding. Both gamma values at 1 must produce the identity transformation.

## 5. chroma preservation

Convert Oklab's a and b components into chroma and hue:

```text
C = sqrt(a*a + b*b)
h = atan2(b, a)
```

Let `L` and `C` denote original lightness and chroma, `L_new` the transformed lightness, and `Cmax(L, h)` the maximum in-gamut chroma for a specified lightness and hue in the target RGB colour space.

| Mode | Desired output chroma |
|---|---|
| Absolute (default) | `C` |
| Proportional | `C * L_new / L` |
| Gamut-relative | `C * Cmax(L_new, h) / Cmax(L, h)` |
| Adaptive | Interpolation between absolute and gamut-relative chroma |

For the initial adaptive implementation, use a 50/50 blend. This weight is provisional; it need not be exposed in the UI.

All modes preserve Oklch hue and constrain the final chroma to the valid target gamut by reducing chroma at fixed lightness and hue:

```text
C_out = min(C_desired, Cmax(L_new, h))
a_out = C_out * cos(h)
b_out = C_out * sin(h)
```

Handle neutral colours, zero denominators, black and white explicitly. Neutral colours must remain neutral. At exact black or white, chroma is zero. Avoid introducing chroma through numerical noise.

Gamut-relative mode can increase chroma substantially where the new lightness permits a wider gamut. Absolute chroma is the more conservative default. Proportional and gamut-relative are heuristics, not guarantees of invariant perceived saturation.

## 6. auto levels

Retain the Auto button with a small dropdown for configuration.

| Setting | Default |
|---|---:|
| Shadow clipping percentile | 0.5% |
| Highlight clipping percentile | 0.5% |
| Automatic gamma | Off |
| Ignore fully transparent pixels | On |
| Respect current selection | On |

In perceptual mode, auto levels uses only the lightness distribution, without attempting colour-cast correction. Set input endpoints to the configured histogram quantiles; leave output endpoints and gamma unchanged unless their corresponding automatic behaviour is enabled. If the quantiles coincide (e.g. a flat image), leave the adjustment neutral rather than dividing by zero.

In RGB modes, define whether automatic endpoints are shared across enabled channels or calculated independently. Shared endpoints are a conservative default; independent endpoints can correct colour casts but should be an explicit option. The automatic gamma estimator is not specified and should remain disabled until implemented and tested.

## 7. rendering pipeline

```mermaid
flowchart TD
    A[Source pixel] --> B[Decode sRGB to linear RGB]
    B --> C[Convert to Oklab]
    C --> D[Normalize input lightness]
    D --> E[Apply toe and shoulder or hard clip]
    E --> F[Apply gamma or split gamma]
    F --> G[Remap output lightness]
    G --> H[Calculate desired Oklch chroma]
    H --> I[Reduce chroma to fit target gamut]
    I --> J[Convert Oklab to linear RGB]
    J --> K[Encode sRGB and quantize]
    K --> L[Output pixel with original alpha]
```

Conventional RGB bypasses perceptual conversion; linear RGB uses only decoding, per-channel tonal remapping, and encoding. Preserve alpha and correctly handle the host's straight or premultiplied alpha representation. Fully transparent pixels should pass through unchanged by default.

Use floating-point precision throughout intermediate calculations; quantize only when writing final output pixels. Neutral settings should take an exact identity fast path, avoiding conversion and rounding entirely.

## 8. histograms and performance

| Operation | Proposed optimization |
|---|---|
| sRGB linearization | 256-entry lookup table for 8-bit input |
| Conventional RGB remapping | 256-entry lookup table per channel |
| Lightness transformation | 4,096-entry interpolated lookup table |
| Gamut boundary | Precomputed lightness–hue table with interpolation and final gamut verification |
| Histogram calculation | Parallel, thread-local histograms |
| Input histogram | Cache until source, selection, or mode changes |
| Output histogram | Recompute from transformed pixels during preview |
| Rendering | Parallel CPU rendering or GPU shader, depending on host API |
| Neutral settings | Bypass conversion and remapping |

The gamut table can be generated by finding the maximum chroma whose inverse Oklab conversion falls within the target linear RGB gamut. Validate interpolated results and reduce chroma further where necessary; independent RGB clipping should be limited to numerical error.

For interactive previews, coalesce rapid updates, optionally render a reduced-resolution histogram while dragging, and calculate the exact output histogram when input settles. Histogram sampling and rendering must respect the active selection. Use identical transformation logic for preview and final rendering.

## 9. development roadmap

| Version | Deliverable |
|---|---|
| 0.1 | Conventional RGB levels and familiar interface |
| 0.2 | Oklab lightness conversion and perceptual histograms |
| 0.3 | Chroma preservation modes and gamut mapping |
| 0.4 | Soft clipping and split gamma |
| 0.5 | Auto levels, optimization, regression testing |
| 1.0 | Production release |

### acceptance tests

- Neutral settings produce bit-identical output.
- Conventional RGB mode reproduces the built-in Levels behaviour to within verified rounding tolerances.
- Grayscale gradients remain grayscale and monotonically ordered.
- Perceptual modes preserve Oklch hue within conversion and quantization tolerances.
- Saturated colours remain in gamut without channel-wise clipping artefacts.
- Exact output black and white remain achromatic where applicable.
- Soft clipping and split gamma remain monotonic across valid parameter combinations.
- Transparent images preserve alpha and avoid edge halos.
- Auto levels handles flat, empty, transparent, and narrowly distributed selections safely.
- Preview and final rendering agree.

Use saturated colour ramps, skin tones, underexposed photographs, monochrome artwork, transparent textures, and smooth skies as visual regression fixtures. Benchmark responsiveness on large images before fixing performance targets.

## 10. scope and implementation constraints

Exclude exposure, temperature, tint, general saturation controls, local contrast, arbitrary curve editing, and histogram equalization. These belong in separate adjustments.

The paint.net SDK's current custom-dialog, histogram access, selection access, and GPU rendering capabilities have not been verified. The architecture assumes that the necessary dialog and rendering integration can be implemented; verify the target SDK and supported paint.net versions before committing to a specific API or CPU/GPU implementation.

Softness scaling, pivot smoothing, adaptive chroma weighting, and automatic gamma estimation are provisional algorithm choices, not validated production specifications.

The guiding principle is that the perceptual adjustment should be a better Levels tool by default, not merely a Levels tool with more controls.
