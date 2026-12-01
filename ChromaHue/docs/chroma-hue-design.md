# chroma / hue — paint.net plugin design

## 1. objective

Create a perceptual replacement for paint.net's built-in Hue / Saturation adjustment using Oklab and Oklch. Hue rotation should preserve perceptual lightness, chroma should be adjustable independently of lightness, and highly saturated colours should remain within the output RGB gamut without independent channel clipping.

The plugin belongs to the perceptual adjustments suite alongside Perceptual Levels. It should reuse that plugin's colour conversion, gamut boundary and rendering infrastructure. The ordinary workflow should remain as simple as the built-in Hue / Saturation dialog.

### scope

- Global hue rotation, chroma scaling, lightness adjustment and vibrance.
- Hue-preserving gamut mapping with absolute and gamut-relative chroma modes.
- Familiar slider-based interface with synchronized numeric inputs and colour previews.
- Real-time preview, exact neutral-state passthrough and preservation of alpha.

Selective colour ranges, colour replacement, colourization of grayscale images, tonal range masks, curves and temperature/tint are outside the initial scope. They are better handled by separate adjustments.

## 2. interface

Use the conventional Hue / Saturation arrangement of horizontal sliders, with a fourth slider for vibrance. The main difference is that saturation becomes chroma, and hue is represented using a perceptually ordered colour strip.

```text
┌──────────────────────────────────────────────────────────────┐
│ Chroma / Hue                                              ×  │
│                                                              │
│ Original hue       ░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░   │
│ Adjusted hue       ░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░   │
│                                                              │
│ Hue               ├────────────●────────────┤ [   0 ° ] ↕   │
│ Chroma            ├────────────●────────────┤ [ 100 % ] ↕   │
│ Vibrance          ├────────────●────────────┤ [   0 % ] ↕   │
│ Lightness         ├────────────●────────────┤ [   0   ] ↕   │
│                                                              │
│ ▸ Advanced adjustments                                      │
│                                                              │
│ [ Reset ]                                 [ OK ] [ Cancel ]  │
└──────────────────────────────────────────────────────────────┘
```

The mockup is schematic. The two strips are coloured, not grayscale. Advanced adjustments are collapsed by default.

### primary controls

| Control | Default | Range | Step | Behaviour |
|---|---:|---:|---:|---|
| Hue | 0° | −180° to +180° | 1° | Rotate Oklch hue |
| Chroma | 100% | 0–200% | 1% | Multiply chroma; 0% produces grayscale |
| Vibrance | 0% | −100% to +100% | 1% | Preferentially adjust less saturated colours |
| Lightness | 0 | −100 to +100 | 1 | Add to Oklab lightness on its 0–100 display scale |

All four sliders have neutral values at the centre of their tracks. Numeric fields and sliders remain synchronized. Double-clicking a slider label or using its reset affordance restores that individual parameter. Reset restores every parameter to its default, including advanced settings. Cancel discards the effect.

Chroma is explicitly displayed as a multiplier rather than an absolute chroma coordinate: 150% means 1.5 times the baseline chroma, subject to vibrance and gamut constraints. It is not 150% of the destination gamut.

Lightness is an additive offset, not a percentage multiplier. Its tooltip should say so. At extreme offsets, clipping to black or white is intentional.

### hue preview

Render two continuous colour strips spanning 0–360° in Oklch hue order. Generate the first from a fixed reference lightness and chroma (proposed: L = 0.70, C = 0.10). Generate the second by passing the same reference colours through the complete adjustment pipeline, including gamut mapping.

The strips visualize the mapping from original hue to output colour at a fixed reference lightness. They are not histograms or a representation of all colours in the selected image. The main canvas preview is authoritative. At 0% chroma, the adjusted strip becomes neutral gray; at zero hue rotation, corresponding positions use the same hue unless they become achromatic.

### advanced adjustments

```text
│ ▾ Advanced adjustments                                      │
│ Chroma preservation: [ Absolute                       ▾ ]   │
│ ☐ Show gamut warning                                        │
```

| Control | Default | Behaviour |
|---|---|---|
| Chroma preservation | Absolute | Absolute or gamut-relative baseline chroma |
| Show gamut warning | Off | Display the percentage of eligible pixels whose requested chroma exceeds the destination gamut |

The gamut warning is a diagnostic readout, not an overlay painted onto the image. It counts pixels requiring final chroma reduction, not all pixels whose RGB values changed. If the warning is enabled, label results from a sampled preview as approximate. Calculate the exact count when the settings settle, subject to host API support. Hide the readout when disabled.

Do not expose independent RGB clipping as a gamut mapping option. It would undermine the primary purpose of the adjustment.

## 3. colour model

Oklab is the Cartesian working space and Oklch is its cylindrical representation. For Oklab components `L`, `a`, `b`:

```text
C = sqrt(a*a + b*b)
h = atan2(b, a)
```

The inverse conversion is:

```text
a = C * cos(h)
b = C * sin(h)
```

Use radians internally and degrees in the UI. Normalize hue to `[0, 2*pi)` when indexing a gamut table or rendering a hue strip.

Oklab lightness is normalized to `[0, 1]`. Chroma is nonnegative and has no universal maximum independent of lightness, hue and output gamut. In particular, treating C = 1 as maximum saturation would be incorrect.

Oklab and Oklch share the same lightness coordinate. Oklch is useful here because hue rotation and chroma scaling become simple polar transformations. Oklab is useful for efficient Cartesian operations and conversion to and from RGB.

The initial implementation targets sRGB. The shared backend should accept an explicit RGB gamut so future support for other host colour profiles does not require redesigning the adjustment. Verify paint.net's actual pixel format and colour-management behaviour before implementation.

## 4. adjustment model

### parameters

| Symbol | Meaning | Internal default |
|---|---|---:|
| `theta` | Hue rotation in radians | 0 |
| `m` | Chroma multiplier | 1 |
| `v` | Vibrance | 0 |
| `d` | Lightness offset | 0 |
| `mode` | Chroma preservation mode | Absolute |

Convert UI values as follows:

```text
theta = hue_degrees * pi / 180
m = chroma_percent / 100
v = vibrance_percent / 100
d = lightness_offset / 100
```

Require finite values and constrain them to the documented UI ranges before rendering.

### 4.1. hue rotation

```text
h_new = wrap(h + theta, 2*pi)
```

Hue rotation changes neither L nor C by itself. It may, however, place the colour outside the destination gamut; the gamut mapper then reduces chroma at fixed L and h.

For the absolute mode, when no gamut lookup or vibrance computation is needed, hue rotation can be performed directly in the Oklab a/b plane:

```text
a_rotated = a*cos(theta) - b*sin(theta)
b_rotated = a*sin(theta) + b*cos(theta)
```

Precompute sine and cosine once per parameter change. Preserve the sign convention consistently across the UI and backend. Positive hue rotates from the positive a-axis towards the positive b-axis.

### 4.2. lightness

```text
L_new = clamp(L + d, 0, 1)
```

Lightness changes independently of the other user controls. The resulting chroma may nevertheless need adjustment because the available gamut depends on lightness.

At L = 0 or L = 1, the only in-gamut sRGB colour at that exact lightness is achromatic black or white. Set chroma to zero in those cases.

Use Perceptual Levels for more advanced tonal manipulation. Do not add gamma, contrast or clipping softness to this dialog.

### 4.3. chroma preservation baseline

Define `Cmax(L, h)` as the chroma at the first boundary of the destination RGB gamut when moving outward from neutral at fixed lightness and hue. Define relative chroma `r` as:

```text
r = clamp(C / Cmax(L, h), 0, 1)
```

This measures the fraction of available chroma, not a rigorously uniform measure of perceived saturation.

| Mode | Baseline chroma after hue/lightness change |
|---|---|
| Absolute (default) | `C_base = C` |
| Gamut-relative | `C_base = r * Cmax(L_new, h_new)` |

Absolute is the conservative default. When a user rotates hue or changes lightness, the plugin attempts to preserve absolute Oklch chroma and only reduces it if necessary. Gamut-relative mode preserves the fraction of available chroma instead. It may increase chroma automatically when the destination has more gamut headroom, even if the chroma slider remains at 100%.

When hue and lightness are unchanged, both modes should yield the same baseline for valid input colours, within numerical tolerance. Use the original chroma directly in that case to prevent approximation error. Handle zero gamut width and neutral colours without dividing by zero.

### 4.4. chroma scaling

```text
C_scaled = C_base * m
```

Multiplicative scaling is preferable to additive chroma offsets because neutral colours remain neutral. At 0% chroma, all pixels become grayscale at their adjusted Oklab lightness.

Do not constrain `C_scaled` to the gamut yet. Gamut reduction is performed after the vibrance stage; this avoids an unnecessary intermediate clipping operation.

### 4.5. vibrance

A global chroma multiplier treats every colour proportionally. Vibrance should instead produce a stronger relative change in colours that occupy a smaller fraction of the available gamut.

Use a bounded, gamut-relative quadratic weighting as the initial implementation:

```text
C_limit = Cmax(L_new, h_new)
q = clamp(C_scaled / C_limit, 0, 1)
C_desired = C_scaled * (1 + v * (1 - q))
```

For a valid in-gamut baseline, the equivalent normalized transformation is:

```text
q_out = q + v * q * (1 - q)
```

Properties:

- `v = 0` is the identity.
- Positive vibrance increases lower-relative-chroma colours by a larger factor.
- Negative vibrance reduces lower-relative-chroma colours by a larger factor.
- Neutral colours stay neutral; colours at the gamut boundary are unchanged by vibrance alone.
- The normalized transformation remains monotonic throughout the entire slider range.
- For in-gamut inputs, positive vibrance alone cannot move chroma outside the gamut.
- If the chroma multiplier already exceeds the gamut, vibrance leaves that excess unchanged; final gamut mapping resolves it.

| Relative chroma before vibrance | −100% | 0% | +100% |
|---:|---:|---:|---:|
| 0.10 | 0.01 | 0.10 | 0.19 |
| 0.25 | 0.0625 | 0.25 | 0.4375 |
| 0.50 | 0.25 | 0.50 | 0.75 |
| 0.75 | 0.5625 | 0.75 | 0.9375 |
| 0.90 | 0.81 | 0.90 | 0.99 |
| 1.00 | 1.00 | 1.00 | 1.00 |

The relative boost is strongest at low chroma; the absolute change is largest around the middle of the normalized range. Negative vibrance is intentionally not a second desaturation slider: it can leave the most saturated colours untouched even at its minimum. Use the chroma slider to desaturate the entire image.

The exact response is a proposed design choice, not an established definition of vibrance. Do not add automatic skin-tone protection in v1. Such heuristics can produce inconsistent results on illustrated assets and non-photographic colours.

## 5. gamut mapping

### maximum available chroma

At fixed `L` and `h`, convert candidate Oklch colours to linear RGB. A candidate is in gamut when all three linear RGB components lie in `[0, 1]`, allowing a small numerical tolerance for floating-point error.

Find the boundary by searching outward from neutral, bracketing the first exit from the gamut and refining the bracket. An offline lookup table can accelerate the search at render time.

```text
C_limit = Cmax(L_new, h_new)
C_out = min(max(C_desired, 0), C_limit)
```

This preserves the requested Oklab lightness and Oklch hue as closely as the target gamut permits. It sacrifices chroma instead of independently clipping RGB channels.

| Strategy | Effect | Initial release |
|---|---|---|
| Fixed-lightness, fixed-hue chroma reduction | Predictable boundary clamp | Included |
| Soft gamut compression | May preserve chroma differences near the boundary | Deferred |
| Independent RGB clipping | Can shift hue and lightness | Not offered |

Hard chroma limiting can collapse multiple highly saturated colours onto the same boundary colour. This can destroy chroma distinctions. A soft compression strategy is worth investigating after v1, but it must not introduce non-neutral behaviour when adjustments are reset.

### boundary lookup implementation

Use a shared `Cmax` table indexed by normalized lightness and periodic hue. A candidate resolution is 257 lightness samples × 720 hue samples (approximately 723 KiB using float32). Include exact lightness endpoints and wrap hue interpolation at 360°.

Bilinear interpolation is an approximation: it may overestimate or underestimate the boundary. Verify the final inverse conversion. If the result is out of gamut beyond the numerical tolerance, reduce chroma using a bracketed search at the exact output lightness and hue. Tune table resolution and search tolerances using measured error and rendering cost, not the candidate resolution alone.

Only clip RGB components directly to correct tiny numerical residuals after gamut mapping. Larger excursions indicate an error or an inadequate boundary estimate.

## 6. rendering pipeline

```mermaid
flowchart TD
    A[Source pixel] --> B[Decode sRGB to linear RGB]
    B --> C[Convert to Oklab / Oklch]
    C --> D[Rotate hue and offset lightness]
    D --> E[Determine baseline chroma]
    E --> F[Apply chroma multiplier]
    F --> G[Apply gamut-relative vibrance]
    G --> H[Map chroma to destination gamut]
    H --> I[Convert to linear RGB]
    I --> J[Encode sRGB and quantize]
    J --> K[Output pixel with original alpha]
```

### reference pseudocode

```text
adjust(pixel, settings):
    if pixel.alpha == 0 or settings_are_neutral(settings):
        return pixel

    # Decode straight (unassociated) RGB.
    L, a, b = srgb_to_oklab(pixel.rgb)
    C = hypot(a, b)
    L_new = clamp(L + settings.lightness_offset, 0, 1)

    if C <= neutral_epsilon or settings.chroma_multiplier == 0:
        return encode_oklab(L_new, 0, 0, pixel.alpha)

    if L_new == 0 or L_new == 1:
        return encode_oklab(L_new, 0, 0, pixel.alpha)

    h = wrap(atan2(b, a), 2*pi)
    h_new = wrap(h + settings.hue_rotation, 2*pi)

    C_limit = gamut_max_chroma(L_new, h_new)
    C_base = C

    if settings.mode == GAMUT_RELATIVE and (L_new != L or h_new != h):
        C_source_limit = gamut_max_chroma(L, h)
        if C_source_limit > epsilon:
            r = clamp(C / C_source_limit, 0, 1)
            C_base = r * C_limit
        else:
            C_base = 0

    C_scaled = C_base * settings.chroma_multiplier
    if C_limit <= epsilon:
        C_out = 0
    else:
        q = clamp(C_scaled / C_limit, 0, 1)
        C_desired = C_scaled * (1 + settings.vibrance * (1 - q))
        C_out = min(C_desired, C_limit)

        # Optional diagnostics: C_desired > C_limit + tolerance.
        C_out = verify_and_refine_gamut(L_new, h_new, C_out)

    a_out = C_out * cos(h_new)
    b_out = C_out * sin(h_new)
    return encode_oklab(L_new, a_out, b_out, pixel.alpha)
```

`encode_oklab` converts to linear RGB, encodes sRGB, rounds to the target format and retains the original alpha. Implement straight/premultiplied conversion at the host boundary as required. Fully transparent pixels pass through unchanged; partially transparent pixels are adjusted using their unassociated colour values.

Use a small numerical neutral threshold rather than a creative desaturation threshold. A provisional `neutral_epsilon` of `1e-6` in Oklab chroma is suitable for testing with float32, but verify it against grayscale ramps and near-neutral colours. An exactly neutral RGB input should remain neutral by construction. Do not assign an arbitrary hue to a neutral pixel or introduce chroma where none existed.

## 7. performance and architecture

Reuse the backend developed for Perceptual Levels. Separate the colour science implementation from the paint.net host adapter and interface.

| Component | Responsibility |
|---|---|
| Colour conversion | sRGB transfer functions, Oklab matrices, polar conversion |
| Gamut mapper | Gamut table generation, periodic interpolation, exact verification |
| Adjustment kernel | Hue, lightness, chroma preservation, multiplier and vibrance |
| Effect settings | Immutable validated parameter snapshot and neutral-state detection |
| Preview / diagnostics | Parameter update coalescing, reference strips, gamut warning |
| Host adapter | Plugin registration, selection, pixel formats, cancellation and rendering |

| Operation | Proposed optimization |
|---|---|
| sRGB decoding | 256-entry lookup table for 8-bit input |
| Hue rotation | Precomputed sine and cosine; Cartesian fast path when appropriate |
| Gamut boundary | Shared precomputed lightness–hue table |
| Gamut verification | Only refine out-of-gamut candidates |
| Chroma-only or grayscale output | Skip unnecessary polar operations when possible |
| Neutral settings | Exact pixel passthrough |
| Rendering | Host-supported parallel CPU rendering or GPU shader |
| Diagnostics | Per-worker counters merged after rendering |

For the absolute mode with zero vibrance, an optimized kernel can rotate and scale the a/b components directly and test whether the resulting Oklab colour is in gamut before performing a gamut lookup. Retain the reference kernel as an oracle in tests.

Keep intermediate calculations at float32 precision or better; quantize only once at output. Compare the optimized implementation with a float64 reference. Parameter updates should be cancellable or coalesced while dragging, and the interface should never publish stale diagnostic counts after settings change.

The preview and final render must use the same colour transformation. Avoid caching a transformed preview and using it as the source for later previews; always render from the unmodified source pixels.

Respect the active selection and the host's blending of partial selection coverage. Do not apply selection coverage twice. The gamut warning counts eligible source pixels processed within the selection, excluding fully transparent pixels. Define counting consistently for partial selection coverage (proposed: count each pixel with nonzero coverage once).

Paint.net's current SDK support for custom dialogs, live preview diagnostics and GPU rendering has not been verified. Use the normal property-based effect UI if custom controls are unavailable; omit the hue strips and diagnostic readout rather than blocking the core adjustment. The mathematical kernel should be independent of that UI decision.

## 8. development roadmap

| Version | Deliverable |
|---|---|
| 0.1 | Shared backend integration; basic hue rotation and chroma scaling |
| 0.2 | Lightness offset, neutral handling, hue-preserving gamut mapping |
| 0.3 | Vibrance and gamut-relative chroma preservation |
| 0.4 | Final interface, hue preview strips, optional gamut diagnostics |
| 0.5 | Performance optimization, regression tests, host integration testing |
| 1.0 | Production release |

### acceptance tests

| Test | Expected result |
|---|---|
| All parameters neutral, either preservation mode | Byte-identical output, including alpha |
| Hue rotation by +180° and −180° | Equivalent output within quantization tolerance |
| Hue rotation with an in-gamut destination | Target Oklab L and C preserved before quantization |
| Hue rotation across a narrow gamut region | C reduced only as necessary; L and h preserved |
| Hue rotation of a grayscale ramp | No chroma introduced; unchanged gray values apart from permitted rounding |
| Chroma at 0% | Equal RGB channels at the adjusted perceptual lightness |
| Chroma at 50% | Half the baseline chroma, with vibrance off and in-gamut result |
| Chroma at 200% | Requested doubling, constrained only by gamut when vibrance is off |
| Vibrance at ±100% | Monotonic transfer, no negative chroma, no chroma introduced into gray |
| Vibrance at 0% | No independent change to chroma |
| Lightness at ±100 | Pure white or black respectively, retaining alpha |
| Gamut-relative hue/lightness adjustment | Preserves relative chroma to within lookup accuracy when no other controls change |
| Gamut-relative mode at neutral hue/lightness | Same result as absolute mode |
| Hue wrapping around 0° / 360° | No discontinuity in gamut table or colour preview |
| Fully transparent pixels | Byte-identical passthrough |
| Partially transparent pixels | Original alpha retained, no premultiplication artifacts |
| Active and feathered selections | Only selected coverage affected, no double blending |
| Rapid parameter changes | No stale preview or diagnostic updates |
| Reset and Cancel | Reset restores defaults; Cancel leaves source unchanged |

Use representative test images: grayscale ramps, Oklch hue wheels at several lightness levels, saturated sRGB primaries and secondaries, near-neutral gradients, skin tones, landscapes, game textures, pixel art and semitransparent edges.

Numerical tests should measure hue and lightness preservation before quantization, with circular hue distance and hue comparisons excluded for near-neutral colours. Repeat comparisons after 8-bit encoding with quantization-aware tolerances; do not require exact perceptual coordinates from quantized RGB. Test the gamut boundary over a dense lightness–hue grid, including very dark and very bright colours. Establish measured performance targets on a reference machine using 1080p, 4K and larger images before declaring the effect production-ready.

## 9. design decisions and open questions

- Oklch hue rotation is not identical to HSL hue rotation. The plugin intentionally does not emulate legacy HSL output.
- Absolute chroma preservation is the default because automatic increases in chroma during hue rotation can be surprising. Gamut-relative mode remains available for users who prefer a more consistent fraction of available chroma.
- Chroma is multiplicative; grayscale colourization is deliberately excluded.
- Lightness uses a simple additive offset, with intentional endpoint clipping. More advanced tonal controls belong to Perceptual Levels.
- The proposed vibrance equation is simple, bounded and explainable, but its visual response and negative behaviour should be tested with photographs and graphic assets before finalizing slider semantics.
- Soft gamut compression is deferred. Hard chroma limiting is predictable but can flatten distinctions between highly saturated colours.
- UI ranges, hue-strip reference colour, numerical tolerances, table resolution and performance targets are provisional. SDK-specific UI and rendering support remains unverified.

The principal success criterion is that users can change the hue of a coloured object without unintentionally changing its perceptual lightness or muddying its colour, except where the destination gamut makes full chroma preservation impossible.
