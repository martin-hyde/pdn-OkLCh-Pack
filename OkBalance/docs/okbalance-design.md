# okBalance — paint.net plugin design

## 1. objective

Provide a three-way colour balance adjustment using Oklab. Users should be able to tint shadows, midtones and highlights independently, without unintentionally changing perceptual lightness. Each tonal range also has a separate lightness control for deliberate tonal correction.

The plugin belongs to the perceptual adjustments suite alongside okLevels, Chroma / Hue and okCurves. It should reuse their colour conversion, gamut mapping and rendering infrastructure, while introducing a reusable two-dimensional colour wheel and tonal weighting functions.

Unlike conventional RGB colour balance, okBalance performs colour correction directly on the Oklab a/b opponent-colour plane. Oklch is used internally to keep the resulting colour within the output gamut while preserving its intended hue.

### scope

- Independent colour balance for shadows, midtones and highlights.
- Two-dimensional colour wheels with synchronized numerical controls.
- Independent lightness offsets for each tonal range.
- Smooth, adjustable overlap between tonal ranges.
- Optional adjustment strength and tonal range preview.
- Hue-preserving gamut mapping, exact neutral-state passthrough and unmodified alpha.

Temperature/tint, automatic white balance, RGB lift/gamma/gain, arbitrary tonal masks, selective hue ranges and image-to-image colour matching are outside the initial scope. These are distinct operations and should not turn this adjustment into a general-purpose grading application.

## 2. interface

Use three colour wheels side by side, with one lightness slider below each wheel. All three ranges are visible and editable simultaneously. There should be no requirement to switch between shadow, midtone and highlight tabs.

```text
┌──────────────────────────────────────────────────────────────────┐
│ okBalance                                                     ×  │
│                                                                  │
│       Shadows              Midtones             Highlights       │
│       ╭──────╮             ╭──────╮             ╭──────╮          │
│     ╱    │    ╲          ╱    │    ╲          ╱    │    ╲        │
│    │ ────●──── │        │ ────●──── │        │ ────●──── │       │
│     ╲    │    ╱          ╲    │    ╱          ╲    │    ╱        │
│       ╰──────╯             ╰──────╯             ╰──────╯          │
│                                                                  │
│ Lightness [ 0.0 ]    Lightness [ 0.0 ]    Lightness [ 0.0 ]      │
│ ├──────●──────┤      ├──────●──────┤      ├──────●──────┤         │
│                                                                  │
│    [ Reset ]            [ Reset ]            [ Reset ]            │
│                                                                  │
│ Tonal range overlap   ├────────────●────────────┤ [ 50% ]        │
│ Strength              ├────────────────────────● [100% ]        │
│                                                                  │
│ ▸ Advanced adjustments                                           │
│                                                                  │
│ [ Reset All ]                                 [ OK ] [ Cancel ] │
└──────────────────────────────────────────────────────────────────┘
```

The mockup is schematic. The actual wheels are coloured and circular, with a neutral centre and a crosshair. Their size should scale with dialog width and DPI, rather than being fixed in device pixels. Use the host theme and native-looking numeric inputs, sliders and buttons.

### primary controls

| Control | Default | Range | Step | Behaviour |
|---|---:|---:|---:|---|
| Shadow colour wheel | Centre | Radius 0–100% | Continuous | Add a/b offset to dark tones |
| Midtone colour wheel | Centre | Radius 0–100% | Continuous | Add a/b offset to middle tones |
| Highlight colour wheel | Centre | Radius 0–100% | Continuous | Add a/b offset to bright tones |
| Shadow lightness | 0.0 | −25 to +25 | 0.1 | Add a weighted lightness offset |
| Midtone lightness | 0.0 | −25 to +25 | 0.1 | Add a weighted lightness offset |
| Highlight lightness | 0.0 | −25 to +25 | 0.1 | Add a weighted lightness offset |
| Tonal range overlap | 50% | 0–100% | 1% | Control how gradually adjacent ranges blend |
| Strength | 100% | 0–100% | 1% | Scale all colour and lightness offsets |

Lightness is displayed on the suite's 0–100 Oklab scale. An offset of +10 means an increase of 0.10 at full tonal weight and strength, not a 10% multiplication. The initial ±25 range is deliberately narrower than the full lightness range in Chroma / Hue: okBalance is intended for correction and grading rather than extreme exposure changes.

A range's Reset button resets only its wheel and lightness slider. Reset All restores every setting, including overlap, strength and advanced options. OK commits the adjustment and Cancel discards it.

### 2.1. colour wheel interaction

The colour wheel represents the two-dimensional Oklab a/b plane, rather than an HSL colour picker.

- Centre: no colour offset.
- Right: positive a (red/magenta direction).
- Left: negative a (green direction).
- Up: positive b (yellow direction).
- Down: negative b (blue direction).
- Angular position: direction of the added colour vector.
- Radial distance: strength of the added colour vector.

Dragging a marker beyond the wheel constrains it to the circumference. Clicking a position moves the marker directly to it. Double-clicking the centre resets only the colour vector. Keyboard navigation and numerical inputs must allow the same adjustment without a mouse.

The wheel does not set a pixel's hue or chroma to the selected colour. It adds the corresponding opponent-colour vector to the existing pixel. Consequently, a warm offset can increase the chroma of a warm colour, reduce the chroma of an opposing colour or rotate the hue of an intermediate colour.

Use a tooltip showing the current a/b offsets, direction in degrees and radial strength. Do not label radial strength as saturation: it is the magnitude of the adjustment, not the resulting chroma of the pixel.

### 2.2. colour wheel rendering

Render the wheels at different fixed reference lightnesses to suggest their intended tonal ranges:

| Wheel | Reference L |
|---|---:|
| Shadows | 0.25 |
| Midtones | 0.50 |
| Highlights | 0.75 |

The same wheel position must represent the same numerical a/b offset in all three wheels. Use the shared gamut mapper when rendering the wheel background. Do not scale the numerical adjustment by the available gamut at the wheel's reference lightness; that would give the three controls different meanings.

Colours near the perimeter may require chroma reduction for display. The wheel graphic is a visual guide to the direction of the adjustment, not a guarantee of the final colour. The main canvas preview is authoritative.

### 2.3. advanced adjustments

```text
│ ▾ Advanced adjustments                                           │
│ Shadows / midtones boundary               [ 33.3 ]               │
│ Midtones / highlights boundary            [ 66.7 ]               │
│                                                                  │
│             Tonal weighting (input lightness)                    │
│  1 ┌────────────────────────────────────────────────────────┐    │
│    │──────╮        ╭────────────╮          ╭───────────────│    │
│    │      ╰───╮ ╭──╯            ╰──╮  ╭────╯               │    │
│  0 └────────────────────────────────────────────────────────┘    │
│    0                         50                         100      │
│                                                                  │
│ Wheel values      Shadows       Midtones       Highlights        │
│ a                 [ 0.000 ]     [ 0.000 ]      [ 0.000 ]         │
│ b                 [ 0.000 ]     [ 0.000 ]      [ 0.000 ]         │
│                                                                  │
│ Preview: [ Adjusted image                            ▾ ]        │
└──────────────────────────────────────────────────────────────────┘
```

| Control | Default | Range / behaviour |
|---|---|---|
| Shadow/midtone boundary | 33.3 | 10–90; must precede second boundary by at least 10 units |
| Midtone/highlight boundary | 66.7 | 10–90; must follow first boundary by at least 10 units |
| a/b numeric fields | 0.000 | Signed Oklab offsets; constrained to wheel radius |
| Tonal weighting graph | Visible in advanced panel | Shows the actual three weight functions |
| Preview | Adjusted image | Adjusted image, shadow mask, midtone mask, highlight mask, gamut warning |

The weighting graph is read-only in the first release. The boundaries can be changed using numeric inputs or ordinary sliders. If one boundary reaches the other boundary's minimum separation, stop it there rather than moving the other boundary unexpectedly.

The diagnostic preview selection must never affect the committed image. Switching to a mask temporarily displays that mask in grayscale; OK must render the normal adjustment, not the diagnostic view. If paint.net's effect API cannot reliably support a separate diagnostic preview, omit the canvas diagnostics from v1 and retain the weighting graph.

## 3. colour model

Input and output are assumed to be encoded sRGB. Use the suite's shared conversion functions rather than reimplementing the Oklab matrices in each plugin.

```text
encoded sRGB → linear RGB → Oklab (L, a, b)
```

Oklab separates approximately perceptual lightness from the two opponent-colour coordinates:

```text
L: lightness, nominally 0–1
 a: green to red/magenta opponent coordinate
 b: blue to yellow opponent coordinate
```

The polar form is Oklch:

```text
C = sqrt(a*a + b*b)
h = atan2(b, a) mod 2π
```

Unlike Chroma / Hue, okBalance intentionally changes the hue and chroma of existing colours and may introduce chroma into neutral pixels. The desired invariant is lightness when the lightness sliders are neutral, not the original hue or chroma.

The working representation is Cartesian Oklab. Do not convert to polar coordinates simply to blend the three wheels; that would complicate neutral handling, wraparound and cancellation of opposing tints.

## 4. mathematical specification

### 4.1. wheel coordinates

Let `(x_i, y_i)` be the normalized wheel coordinate for tonal range `i`, with positive y pointing upward and a maximum radius of one.

```text
r_i = sqrt(x_i*x_i + y_i*y_i) <= 1

A_i = k * x_i
B_i = k * y_i
D_i = lightness_slider_i / 100
```

Proposed wheel scale:

```text
k = 0.10 Oklab units
```

This is a maximum radial offset, not a per-axis bound. At a diagonal position, the sum of the squared coordinates must still be at most one. A candidate alternative for testing is `k = 0.15` if the initial wheel lacks sufficient range for stylized grading.

A pointer position is mapped as follows:

```text
x = (pointer_x - centre_x) / radius
y = (centre_y - pointer_y) / radius

if length(x, y) > 1:
    (x, y) = (x, y) / length(x, y)
```

Store the authoritative wheel state as the actual signed `A_i, B_i` offsets. Numeric entry, pointer interaction, keyboard input and reset must update the same state.

If numeric entry would exceed the radius, project the pair onto the circumference and show the resulting numerical values. Internally retain full floating-point precision even though the UI rounds the displayed values.

### 4.2. tonal weighting

Each source pixel receives three weights determined by its original Oklab lightness. The weights must be nonnegative and sum to one:

```text
w_s + w_m + w_h = 1
```

This is preferable to three unrelated masks, which could amplify an adjustment where they overlap or leave tonal gaps between ranges.

Use two ordered transition centres:

```text
p = 1/3    # shadow-to-midtone boundary
q = 2/3    # midtone-to-highlight boundary
```

Define the smoothstep function:

```text
smoothstep(e0, e1, v):
    t = clamp((v - e0) / (e1 - e0), 0, 1)
    return t*t*(3 - 2*t)
```

The overlap slider is normalized to `o` in `[0, 1]`. Define the half-width of each transition:

```text
m = min(p, 1 - q, (q - p) / 2)
d = m * (0.10 + 0.90 * o)
```

Use the same half-width for both transitions. This ensures that both fit inside the valid lightness range and that a fully weighted midtone region remains possible. At maximum overlap the two transition intervals meet at the centre between the two boundaries.

```text
t1 = smoothstep(p - d, p + d, L)
t2 = smoothstep(q - d, q + d, L)

w_s = 1 - t1
w_m = t1 - t2
w_h = t2
```

The boundaries must satisfy `0.1 <= p < q <= 0.9` and `q - p >= 0.1`. These constraints guarantee a positive transition width. Because the transitions are ordered, `t1 >= t2` for every valid L. Thus all weights are nonnegative.

With default boundaries and 50% overlap, the transition half-width is approximately 0.0917. Selected examples:

| Source L | Shadow weight | Midtone weight | Highlight weight |
|---:|---:|---:|---:|
| 0.00 | 1 | 0 | 0 |
| 0.20 | 1 | 0 | 0 |
| 0.333... | 0.5 | 0.5 | 0 |
| 0.50 | 0 | 1 | 0 |
| 0.666... | 0 | 0.5 | 0.5 |
| 0.80 | 0 | 0 | 1 |
| 1.00 | 0 | 0 | 1 |

At 0% overlap, a small transition remains rather than producing a hard discontinuity. This is intentional: a hard switch at an arbitrary tonal boundary is likely to produce visible banding.

The overlap parameter controls the width of each adjacent crossfade, not the percentage of pixels shared by two masks. The actual pixel population depends on the source image's lightness distribution.

### 4.3. colour balance

Let `s` be the normalized strength slider. The three tonal ranges contribute simultaneously:

```text
Δa = s * (w_s*A_s + w_m*A_m + w_h*A_h)
Δb = s * (w_s*B_s + w_m*B_m + w_h*B_h)

 a_target = a + Δa
 b_target = b + Δb
```

Example: tinting shadows blue and highlights yellow.

```text
Shadow offset:    A_s =  0.000, B_s = -0.040
Midtone offset:   A_m =  0.000, B_m =  0.000
Highlight offset:A_h =  0.000, B_h = +0.030
Strength:         s = 1.0
```

A pixel at `L = p` receives half of the shadow offset, or `Δb = -0.020`. A pixel in the fully weighted highlight region receives `Δb = +0.030`.

Opposing colour vectors cancel naturally in Cartesian space. No angular interpolation or special treatment of the 360° hue seam is necessary.

If all three wheels have identical offsets, every pixel receives the same offset regardless of the tonal boundaries or overlap setting. This follows from the partition-of-unity property of the weights.

### 4.4. lightness adjustment

Use the same original-lightness weights for the three lightness sliders:

```text
ΔL = s * (w_s*D_s + w_m*D_m + w_h*D_h)
L_target = clamp(L + ΔL, 0, 1)
```

All weights are evaluated before any component is changed. Do not recompute them from `L_target`, and do not apply the three ranges sequentially. Otherwise adjusting one range could move a pixel into another range and change the result in non-obvious ways.

When all three lightness offsets are zero, `L_target = L` exactly in the working colour space. If the wheels are centred and only the lightness sliders are moved, retain the original a/b vector before gamut mapping, consistent with the absolute chroma mode in okLevels.

Large opposing lightness offsets combined with narrow tonal transitions can produce a nonmonotonic lightness mapping. This is a possible consequence of independently adjustable ranges, not a colour-conversion error. Show a tooltip or advanced warning if the transfer function reverses locally. Do not silently change the user's settings. Users can increase overlap or reduce the offsets to correct this.

### 4.5. strength

Strength scales the adjustment vector before gamut mapping. It is not an encoded-RGB opacity blend between the original and fully adjusted images.

```text
strength = 0%   → exact original pixel
strength = 50%  → half the requested Oklab offset
strength = 100% → full requested Oklab offset
```

This keeps the control perceptually interpretable. Due to gamut mapping and lightness clipping, halfway strength will not necessarily produce exactly half of the final measured colour difference.

### 4.6. neutrals and endpoints

- An originally gray pixel may be tinted when its active colour wheels are non-neutral. This is required for colour grading grayscale imagery.
- A gray pixel remains gray when only lightness is adjusted.
- Pure black and white cannot carry chroma in the sRGB gamut at their original lightness. They remain black or white unless a lightness offset moves them away from those endpoints.
- A near-zero target chroma has no meaningful hue. Return the neutral colour at the target lightness rather than inventing an angle.
- Fully transparent pixels should pass through unchanged, including any underlying RGB data where the host representation permits this.

## 5. gamut mapping

Adding an opponent-colour vector may produce a colour outside sRGB. Use the same hue-preserving chroma reduction policy as the other perceptual adjustments.

```text
C_target = sqrt(a_target*a_target + b_target*b_target)
h_target = atan2(b_target, a_target) mod 2π
C_limit  = Cmax(L_target, h_target)

C_out = min(C_target, C_limit)
```

Recover the mapped opponent coordinates:

```text
a_out = C_out * cos(h_target)
b_out = C_out * sin(h_target)
```

Equivalently, multiply both target opponent coordinates by `C_out / C_target`. The latter avoids additional trigonometric operations once the gamut limit is known.

The mapper preserves the **target** hue after colour balance, not the source hue. This distinction matters because changing hue is one of the intended effects of okBalance.

### gamut boundary implementation

Reuse the shared `Cmax(L, h)` implementation and periodic lightness–hue lookup table described in the Chroma / Hue specification. Define the boundary as the first exit from the destination gamut when moving radially outward from neutral at fixed L and h.

- Test whether the requested colour is already in gamut before computing a boundary.
- If it is out of gamut, obtain an initial estimate from the shared lookup table and validate the result against linear RGB.
- Use the shared boundary refinement or safe fallback when interpolation overestimates the limit.
- Clamp final RGB values only to remove small numerical residuals; larger excursions indicate a mapping error.
- Do not independently clip the requested RGB channels as a creative mapping method.

No separate gamut-relative chroma mode is proposed for v1. Unlike a purely tonal adjustment, a/b translation explicitly changes absolute chroma. Applying an additional gamut-relative rescaling would change the meaning of the wheels and could compromise cancellation of opposing offsets. The pack can still share the same boundary calculation and gamut mapper without exposing identical controls in every plugin.

Hard chroma limiting may flatten variation among highly saturated colours near the same gamut boundary. A shared soft chroma compression policy could be evaluated after v1, but should not be introduced in only one plugin without considering consistency across the suite.

## 6. rendering pipeline

```mermaid
flowchart TD
    A[Source sRGB pixel] --> B{Neutral settings or alpha zero?}
    B -->|Yes| Z[Return source unchanged]
    B -->|No| C[Linearize RGB and convert to Oklab]
    C --> D[Evaluate weights from source lightness]
    D --> E[Blend shadow, midtone and highlight offsets]
    E --> F[Scale by strength and apply L, a, b offsets]
    F --> G[Clamp target lightness]
    G --> H[Hue-preserving gamut mapping]
    H --> I[Convert to encoded sRGB]
    I --> J[Quantize and restore original alpha]
```

### reference pseudocode

```text
prepare(settings):
    validate boundaries and clamp wheel coordinates
    build optional tonal-weight or combined-offset lookup table
    determine if all offsets are zero or strength is zero

render_pixel(source, prepared):
    if prepared.is_neutral or source.alpha == 0:
        return source

    L, a, b = srgb_to_oklab(source.rgb)
    w_s, w_m, w_h = tonal_weights(L, prepared)

    delta_L = prepared.strength * (
        w_s * prepared.shadow.L +
        w_m * prepared.midtone.L +
        w_h * prepared.highlight.L
    )

    delta_a = prepared.strength * (
        w_s * prepared.shadow.a +
        w_m * prepared.midtone.a +
        w_h * prepared.highlight.a
    )

    delta_b = prepared.strength * (
        w_s * prepared.shadow.b +
        w_m * prepared.midtone.b +
        w_h * prepared.highlight.b
    )

    if delta_L == 0 and delta_a == 0 and delta_b == 0:
        return source

    L_target = clamp(L + delta_L, 0, 1)
    a_target = a + delta_a
    b_target = b + delta_b

    rgb_linear = gamut_map_oklab_to_linear_srgb(
        L_target, a_target, b_target
    )

    rgb = encode_and_quantize_srgb(rgb_linear)
    return pixel(rgb, source.alpha)
```

The pseudocode assumes straight-alpha colour components. If the host supplies premultiplied pixels, unpremultiply before colour conversion and restore the representation after encoding. Alpha itself must remain unchanged. Source reads and destination writes must respect the host's selection and rendering semantics.

Use float32 or better for internal processing and quantize only at the final output stage. Validate nonfinite settings before rendering. A neutral settings bypass must occur before colour conversion to guarantee bit-exact identity.

### diagnostic previews

When supported by the host, display the chosen mask as a neutral grayscale image, with white representing weight 1 and black representing weight 0. For a perceptually meaningful display use `Oklab(weight, 0, 0)` converted to sRGB, rather than treating the weight itself as an encoded RGB value.

The gamut warning should highlight pixels whose requested colour requires meaningful chroma reduction. Use a separate diagnostic threshold above numerical noise. These previews must respect selection and transparency, and never be written into the final image.

## 7. performance and architecture

The adjustment is local to each pixel, with no dependence on neighbouring pixels. It should therefore fit the same rendering architecture as Chroma / Hue and okLevels.

| Component | Implementation |
|---|---|
| Colour conversion | Shared sRGB / linear RGB / Oklab implementation |
| Gamut mapping | Shared boundary lookup and refinement |
| Colour wheels | Reusable control with cached, DPI-aware rendered backgrounds |
| Tonal weights | Analytic smoothstep functions or a one-dimensional lookup table |
| Adjustment vectors | Precomputed combined L/a/b offsets indexed by original lightness |
| Rendering | Parallel, independent pixels; GPU path if supported |
| Neutral state | Exact source-copy fast path |
| Preview updates | Coalesce rapid wheel movements and cancel obsolete render requests where supported |

For a CPU renderer, a 4,096-entry table containing combined `ΔL`, `Δa` and `Δb` values uses 48 KiB of float32 storage. Build it once per settings change and use linear interpolation during rendering. The exact analytic formula should remain the reference implementation. Confirm that lookup-table interpolation does not cause measurable discontinuities or visually detectable banding near narrow transitions. If the table error is excessive, increase resolution or evaluate the weights directly.

Cache wheel backgrounds independently of the marker and current adjustment values. Regenerate them only when the wheel's size, display settings or reference lightness changes. The graph can be sampled directly from the same analytic weighting functions used by the renderer.

Avoid polar conversion and boundary lookups for colours already within gamut. This is especially valuable for ordinary white-balance corrections, which may affect many pixels without pushing them outside sRGB.

### settings model

```text
OkBalanceSettings
    Shadow:    { A: float, B: float, Lightness: float }
    Midtone:   { A: float, B: float, Lightness: float }
    Highlight: { A: float, B: float, Lightness: float }
    ShadowMidtoneBoundary: float = 1/3
    MidtoneHighlightBoundary: float = 2/3
    Overlap: float = 0.5
    Strength: float = 1.0
```

Store all values in normalized internal units, not formatted strings. Use immutable render settings or snapshots to ensure a rendering worker never observes a partially updated state. Dialog-only state, such as expansion of the advanced section or diagnostic preview mode, should be kept separate from the committed effect settings.

The custom dialog, settings persistence, repeat-effect behaviour and optional GPU implementation are contingent on the available paint.net SDK. Confirm the supported API before choosing between CPU and GPU rendering or committing to a particular UI framework. Do not depend on undocumented host internals.

## 8. development roadmap

| Version | Features |
|---|---|
| 0.1 | Shared colour backend integration; three additive a/b offsets; fixed tonal boundaries |
| 0.2 | Three colour wheels, synchronized numeric inputs and independent lightness sliders |
| 0.3 | Adjustable overlap, custom boundaries, strength and weighting graph |
| 0.4 | Gamut mapping validation, preview optimization and reset behaviour |
| 0.5 | Diagnostic previews if supported; regression tests and packaging |
| 1.0 | Stable release with documentation and demonstration images |

### minimum viable release

The initial public release requires the three wheels, three lightness sliders, overlap, strength, shared hue-preserving gamut mapping and reset behaviour. Custom boundaries, direct numeric a/b entry and diagnostic previews can be deferred if their implementation delays the core adjustment. Fixed default boundaries are sufficient for the basic three-way workflow.

## 9. acceptance tests

### numerical correctness

| Test | Expected result |
|---|---|
| All wheels centred and lightness sliders zero | Pixel-identical output for every input, regardless of overlap or boundaries |
| Strength = 0 | Pixel-identical output, regardless of other settings |
| Tonal weights sampled over L = 0–1 | Each weight is nonnegative within numerical tolerance; their sum is one |
| Same colour vector in all three ranges | Uniform a/b offset before gamut mapping |
| Same lightness offset in all three ranges | Uniform additive L offset before endpoint clipping |
| Opposing vectors of equal magnitude and equal weight | Exact or numerically near-exact cancellation |
| Colour wheels active, lightness offsets zero | Target L equals source L; gamut mapping preserves that L |
| Only lightness offsets active | Target a/b equals source a/b before gamut mapping |
| Neutral input with nonzero colour vector | Appropriate tint appears unless constrained by the gamut |
| Neutral input with lightness-only adjustment | Remains neutral |
| Pure black and white with colour-only adjustment | Remain black and white |
| Fully transparent pixels | Exact passthrough |
| Partially transparent pixels | Original alpha retained |
| Out-of-gamut target | Valid sRGB output, with target lightness and hue preserved before quantization |
| Weight boundary continuity | No jumps in the combined adjustment; continuous first derivative |
| Minimum and maximum allowed boundaries and overlap | No division by zero, negative weights, infinities or NaNs |
| Analytic versus lookup-table renderer | Error within the suite's declared numerical tolerance |
| Repeat with identical input and settings | Deterministic output |

Suggested pre-quantization tolerances for initial testing: `1e-6` for the weight sum, `1e-5` for Oklab lightness and the mapped radial direction (where chroma is non-negligible), and `1e-6` for final linear RGB gamut residuals. These are provisional engineering targets rather than measured implementation capabilities. For 8-bit output, measure error separately after quantization; hue angle becomes unstable close to neutral and should not be treated as an absolute error metric there.

Test with a dense RGB grid, grayscale ramps, saturated colour ramps, randomized settings and extreme legal control values. Validate both the raw target and mapped output to distinguish weighting errors from gamut or quantization errors.

### interface behaviour

- All three wheels are simultaneously visible and independently editable.
- Numeric entry, keyboard input and dragging update the same wheel state.
- A wheel's marker cannot leave its circular range.
- Resetting one range does not affect the other two.
- Reset All restores the default adjustment and advanced settings.
- Advanced controls remain collapsed by default.
- The weighting graph accurately follows changes in overlap and boundaries.
- Preview updates remain responsive during continuous dragging.
- Cancel does not alter the source; OK applies exactly the displayed adjustment (excluding diagnostics).
- Preview, committed render and repeat-effect output agree for identical settings.
- The dialog remains usable with high DPI, dark/light themes and keyboard-only navigation.

## 10. demonstration images

### 10.1. three-way toning on a grayscale ramp

Use a horizontal ramp generated from uniform Oklab lightness, not an encoded-sRGB ramp. Set the shadow wheel toward blue, the highlight wheel toward yellow and leave the midtone wheel centred. Keep all lightness sliders at zero.

```text
Original:   black ─────── neutral grayscale ─────── white
Adjusted:   black ─── cool shadows ─ gray ─ warm highlights ─── white
```

Show the source, adjusted image, lightness-only view of the result and the tonal weighting graph. This is the clearest technical demonstration of independent colour and lightness correction. The lightness-only view should match the source within quantization tolerance.

Suggested settings:

| Range | a offset | b offset | Lightness |
|---|---:|---:|---:|
| Shadows | 0.000 | −0.045 | 0 |
| Midtones | 0.000 | 0.000 | 0 |
| Highlights | +0.010 | +0.035 | 0 |

### 10.2. coloured lightness ramps

Use six horizontal ramps of different fixed hues and varying perceptual lightness. Generate the source using valid in-gamut colours. Apply a mild green or magenta midtone correction, leaving the other two wheels neutral.

This demonstrates that okBalance operates on the existing colour vector rather than simply colourizing every pixel toward one destination hue. The affected portion should be in the same lightness region across every row.

### 10.3. overlap comparison

Apply blue shadows and warm midtones to a continuous grayscale ramp. Compare 0%, 50% and 100% overlap at otherwise identical settings. Display the associated tonal weight curves alongside each result.

The low-overlap result should have relatively narrow transitions without hard discontinuities. The high-overlap result should blend more gradually. Gamut mapping can affect the visible tint near the endpoints but should not change the intended weighting functions.

### 10.4. practical photograph

Use a portrait or indoor photograph with a visible warm colour cast in the shadows and relatively neutral highlights. Correct the affected tonal range with an opposing colour vector, leaving the remaining wheels and lightness sliders neutral. A second example could use cool shadows and warm highlights for stylized grading.

For comparison with conventional RGB-based colour balance tools, match the approximate intended tint at one or more reference patches instead of matching arbitrary slider values. Measure mean absolute Oklab lightness change and show lightness-only views. If the comparison tool provides a preserve-luminosity option, test that option as well and identify its settings. The purpose is to establish a measurable advantage, not to assume every RGB-based implementation behaves identically.

## 11. design principles and open questions

- Colour wheels should add colour, not replace it.
- The three tonal ranges should form a smooth, normalized partition of input lightness.
- Lightness should remain independent of colour balance unless deliberately adjusted.
- Gamut mapping should preserve the intended adjusted hue rather than the original hue.
- The regular workflow should require only three wheels and their lightness controls. More precise tonal weighting belongs in the advanced section.
- Share the suite's conversion and mapping infrastructure without forcing identical user-facing controls into every plugin.

Provisional decisions requiring testing:

| Decision | Initial proposal | Reason to revisit |
|---|---|---|
| Maximum colour offset | 0.10 Oklab units | Determine whether correction is sufficiently fine and grading sufficiently strong |
| Lightness range | ±25 units | Evaluate clipping and tonal reversal at extreme settings |
| Tonal boundaries | 33.3 and 66.7 | Evaluate whether equal-width Oklab ranges feel natural on photographs |
| Overlap function | Bounded smoothstep crossfades | Compare with wider or alternative weighting functions if the transitions feel too localized |
| Strength semantics | Scale the Oklab offset | Assess whether users expect opacity-like blending instead |
| Gamut mapping | Shared hue-preserving chroma reduction | Evaluate chroma flattening with saturated inputs |
| Diagnostics and custom dialog | Optional, SDK-dependent | Confirm support without undocumented host behaviour |

The mathematical model is specified here, but has not been implemented or benchmarked. Wheel ranges, tonal defaults, numerical tolerances and UI layout remain subject to empirical testing. Paint.net SDK compatibility has not been verified in this design document.
