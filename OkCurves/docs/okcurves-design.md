# okCurves — paint.net plugin design

## 1. objective

Provide an Oklab/Oklch curves adjustment that retains the appearance and interaction model of paint.net's built-in Curves dialog and the transfer-map approach associated with Curves+. The plugin should feel like an expanded Curves adjustment, not a miniature colour-grading application.

Use the perceptual adjustments suite's shared colour conversion, gamut mapping and rendering infrastructure. The default map is perceptual lightness, with additional maps exposed through a single dropdown.

The screenshot supplied for the design is the visual reference: a transfer-map dropdown, square graph, channel checkboxes, control-point instructions, and Reset / OK / Cancel buttons. No particular Curves+ implementation or SDK capability is assumed.

## 2. interface

```text
┌──────────────────────────────────────┐
│ okCurves                          ×  │
│ Transfer Map                         │
│ [ Lightness → Lightness          ▾ ] │
│ ┌──────────────────────────────────┐ │
│ │        ┊       ┊       ┊       ●│ │
│ │        ┊       ┊       ┊    ╱   │ │
│ │ ·······┼·······┼·······┼·╱···· │ │
│ │        ┊       ┊      ╱┊        │ │
│ │ ·······┼·······●·······┼······ │ │
│ │        ┊    ╱  ┊       ┊        │ │
│ │ ·······┼·╱·····┼·······┼······ │ │
│ │        ╱       ┊       ┊        │ │
│ │●    ╱  ┊       ┊       ┊        │ │
│ └──────────────────────────────────┘ │
│ 0            input lightness     100 │
│ ☑ Lightness    ☐ Histogram           │
│ Tip: Right-click to remove points.   │
│ [Reset]            [OK]     [Cancel] │
└──────────────────────────────────────┘
```

The graph remains square when the dialog is resized. Use the host theme, a restrained four-division grid, and high-contrast curves. The default view contains no colour wheels, separate grading panels or secondary curve editors.

For hue-dependent maps, replace the horizontal axis labels with a continuous hue strip and degree markings. For signed and multiplier maps, place the neutral line at the centre. A vertical chroma or lightness legend may be added if useful, without displacing the graph.

The selected transfer map determines the active adjustment, the graph axes, identity line, histogram and channel checkboxes. Changing maps retains each map's draft points for the duration of the dialog, but **only the selected map is applied**. This is a deliberate v1 simplification: combining different maps requires applying the plugin more than once. In the two-channel opponent-colour map, both channel curves are applied together.

### example: hue-dependent chroma

```text
Transfer Map
[ Hue → Chroma                    ▾ ]
 2× ┌────────────────────────────────┐
    │       ╭─●─╮                    │
 1× │●──────╯───╰───────────────╮───●│ neutral
    │                  ╰─●─────╯    │
 0× └────────────────────────────────┘
    0°          180°              360°
    [ continuous Oklch hue strip     ]
    ☑ Chroma    ☐ Histogram
```

The left and right endpoints of hue-dependent maps represent the same hue. Moving either endpoint must move the other.

### primary controls

| control | behaviour |
|---|---|
| transfer map | selects one input/output mapping or the opponent-channel group |
| curve graph | click to add points; drag to move them; right-click to delete interior points |
| channel checkboxes | select curves for editing in multi-channel maps; do not disable rendering |
| histogram | optional faint input distribution behind the curve |
| point tooltip | displays coordinates in the active map's units |
| reset | resets the current map to its identity; a context-menu action can reset all drafts |
| ok | commits the selected map |
| cancel | discards changes |

An optional graph context menu may offer interpolation, selected-point numeric editing, histogram visibility and gamut-mapping preferences. Keep these out of the main interface.

## 3. transfer maps

The dropdown is the central organizing feature. Use explicit input → output names rather than ambiguous labels such as "Chroma" for every chroma-related operation.

### primary maps

| map | horizontal axis | vertical axis | neutral mapping |
|---|---|---|---|
| lightness → lightness | L, 0–100 | L, 0–100 | diagonal |
| chroma → chroma | C, 0–0.40 | C, 0–0.40 | diagonal |
| opponent channels (a/b) | a or b, −0.40–0.40 | a or b, −0.40–0.40 | two diagonals |
| hue → hue | h, 0–360° | hue offset, −180–180° | horizontal at 0° |
| hue → chroma | h, 0–360° | chroma multiplier, 0–2× | horizontal at 1× |
| hue → lightness | h, 0–360° | lightness offset, −50–50 | horizontal at 0 |
| lightness → chroma | L, 0–100 | chroma multiplier, 0–2× | horizontal at 1× |
| lightness → hue | L, 0–100 | hue offset, −180–180° | horizontal at 0° |
| chroma → lightness | C, 0–0.40 | lightness offset, −50–50 | horizontal at 0 |
| chroma → hue | C, 0–0.40 | hue offset, −180–180° | horizontal at 0° |

The dropdown should group direct curves first and cross-component curves by their input component. The proposed numeric bounds target sRGB images; they are display and editing ranges, not universal Oklab gamut bounds. The internal lightness scale is 0–1.

The opponent-channel group is an Oklab operation, not an Oklch operation. Its two curves are independently editable and share a signed coordinate range. It can intentionally introduce a colour cast into neutral pixels, unlike hue rotation or chroma multiplication.

Do not include a conventional RGB mode initially: paint.net already has one. A compatibility mode could be added later if there is a demonstrated workflow benefit.

### why offset and multiplier curves?

A direct hue → hue mapping plotted as absolute output hue would have an awkward discontinuity at 360°. Plotting a rotation instead produces a natural zero-centred graph and permits smooth adjustments across red.

Chroma cross-maps use a multiplier, not an absolute destination chroma. An absolute destination would flatten colour differences and colourize some neutral pixels. A multiplier preserves relative differences until gamut mapping intervenes.

Lightness cross-maps use additive offsets, rather than forcing all colours of a given hue to the same brightness.

The familiar diagonal remains appropriate for direct lightness, chroma and opponent-channel transfer functions.

## 4. mathematical specification

Decode straight-alpha sRGB into linear RGB, then convert to Oklab. Let the source pixel be `(L, a, b)` and derive:

```text
C = sqrt(a*a + b*b)
h = wrapDegrees(atan2(b, a) * 180/pi)
```

Use source values as curve inputs. For a single map, output components not explicitly adjusted retain their source values, except for necessary gamut mapping.

| map | operation before gamut mapping |
|---|---|
| lightness → lightness | `L2 = f(L)` |
| chroma → chroma | `C2 = f(C)` |
| opponent channels | `a2 = fa(a); b2 = fb(b)` |
| hue → hue | `h2 = wrapDegrees(h + f(h))` |
| hue → chroma | `C2 = C * f(h)` |
| hue → lightness | `L2 = L + f(h)` |
| lightness → chroma | `C2 = C * f(L)` |
| lightness → hue | `h2 = wrapDegrees(h + f(L))` |
| chroma → lightness | `L2 = L + f(C)` |
| chroma → hue | `h2 = wrapDegrees(h + f(C))` |

Functions operate in internal units: divide displayed lightness values and offsets by 100 before evaluation. Hue offsets are in degrees. Chroma is expressed in absolute Oklab units.

Clamp output lightness to `[0,1]` and chroma to nonnegative values. Do not clamp chroma to a fixed RGB-independent upper bound as a substitute for gamut mapping.

### achromatic and nearly achromatic pixels

Hue is undefined at zero chroma. For hue-dependent adjustments, blend the adjustment strength smoothly from zero to full strength as chroma rises. A provisional gate is:

```text
w = smoothstep(0.001, 0.02, C)
```

For hue offset and lightness offset maps, multiply the offset by `w`. For hue-dependent chroma multipliers, interpolate from 1 to the requested multiplier using `w`. This avoids arbitrary colour-dependent changes and visible speckling in nearly neutral regions. The thresholds should be validated visually.

Hue rotations must not colourize neutral pixels. Chroma multipliers likewise preserve zero chroma. For the direct chroma curve, lock its first point at `(0,0)` in v1; adding chroma to grayscale requires an explicit hue assignment and belongs in a separate colourization tool. The opponent-channel map is the intentional exception.

### gamut handling

Use the shared hue-preserving mapper from Perceptual Levels and Chroma / Hue. For the modified lightness and hue, find the maximum in-gamut chroma `Cmax(L2,h2)` and reduce excessive chroma to that boundary. Keep in-gamut results unchanged. For opponent-channel adjustments, derive the resulting hue and chroma from the adjusted `a` and `b` before mapping.

Preserve absolute chroma by default when lightness or hue is changed. Optionally expose gamut-relative chroma preservation as an advanced setting. Apply that compensation only on maps which change lightness or hue, not on maps whose purpose is explicit chroma adjustment. In the gamut-relative mode, scale the original chroma by `Cmax(L2,h2)/Cmax(L,h)` with a safe guard near zero and retain the exact neutral state.

No independent RGB clipping except a final tiny numerical clamp after verified gamut mapping. Alpha is unchanged. Handle fully transparent pixels according to the suite's shared policy.

## 5. curve editor implementation

### control points

- Store points in normalized graph coordinates or typed internal units with consistent serialization.
- Keep the first and last x coordinates fixed at the map boundaries. Their y coordinates are editable except where explicitly locked, such as the direct chroma origin.
- Keep interior points ordered by x; prevent crossing and duplicate x coordinates. Enforce a small minimum separation independent of display zoom.
- Allow non-monotonic curves. Inverting or selectively flattening tonal ranges is a valid artistic operation.
- Right-click deletes interior control points. Endpoints cannot be deleted.
- Arrow keys move a selected point; Shift increases step size. Delete removes an interior point.
- Show exact values on hover or drag, and support numeric point editing through a context menu.

### interpolation

Default to a shape-preserving piecewise cubic Hermite interpolant (PCHIP or equivalent) rather than an unconstrained cubic spline. It should preserve the shape of the point sequence without overshooting adjacent values. This does not mean the entire transfer curve must be monotonic: individual rising and falling segments are allowed.

Offer linear interpolation as an optional mode. Do not require Bézier handles or freehand curves in v1.

For hue-dependent curves, construct a periodic interpolant over the complete circle. Enforce equal endpoint values and matching endpoint slopes; compute the seam derivative using wrapped neighboring intervals with the same shape-preserving slope rules as the interior. A naive nonperiodic PCHIP with tied endpoint values is insufficient because the derivative can still jump at the seam. Hue offsets are ordinary signed scalar values; wrap only the final adjusted hue, not the interpolation values.

### histogram overlay

The histogram corresponds to the horizontal input axis, not the output component:

| input | histogram |
|---|---|
| lightness | Oklab L distribution |
| chroma | Oklch C distribution |
| hue | circular hue distribution, weighted by the near-neutral gate |
| opponent channels | separate a and b distributions |

Use a subtle fill beneath the curve. Ignore fully transparent pixels and respect the current selection. Prefer alpha weighting for partially transparent pixels and selection coverage where available. Cache the histogram while the source and selection are unchanged. A log-scaled display is optional; histogram scaling does not affect the curve.

### axis previews

Generate hue strips using Oklch at a fixed reference lightness and chroma, gamut mapped into the display space. They are hue-coordinate legends, not a preview of the selected image. Signed opponent maps may use muted opposing-colour labels or axis tints; do not suggest these axes are literal RGB channels.

## 6. rendering pipeline

```mermaid
flowchart TD
    A[Source sRGB pixel] --> B[Decode linear RGB]
    B --> C[Convert to Oklab]
    C --> D{Selected transfer map}
    D -->|Opponent channels| E[Evaluate a and b curves]
    D -->|Lightness / chroma / hue| F[Derive source Oklch and evaluate curve]
    E --> G[Derive target L, C, h]
    F --> G
    G --> H[Clamp lightness and map chroma into gamut]
    H --> I[Convert to linear RGB and encode sRGB]
    I --> J[Preserve alpha and write pixel]
```

An identity map must return the source pixel byte-for-byte, without a colour-space round trip.

### reference pseudocode

```text
prepare(selectedMap, points, settings):
    if isIdentity(selectedMap, points):
        return IdentityRenderer
    return compileCurvesToLUT(selectedMap, points, settings)

render(pixel, state):
    if state.isIdentity or pixel.alpha == 0:
        return pixel

    source = srgbToOklab(pixel.rgb)
    target = evaluateSelectedMap(source, state)
    target.L = clamp(target.L, 0, 1)
    target.C = max(0, target.C)

    if state.gamutRelative and state.mapChangesLightnessOrHue:
        target = preserveRelativeChroma(source, target)

    target = gamutMapPreserveHue(target)
    rgb = oklabToSrgb(oklchToOklab(target))
    return pack(rgb, pixel.alpha)
```

The evaluator returns a target Oklch representation even for the opponent-channel map. For zero chroma, the chosen internal hue is immaterial. If the host supplies premultiplied data, convert to straight RGB before the colour transform and repremultiply when required.

## 7. performance and shared backend

| operation | proposed optimization |
|---|---|
| curve evaluation | precompute a 4096-sample floating-point LUT per changed curve |
| hue curve evaluation | circular LUT with wrapped interpolation |
| sRGB decoding | 256-entry lookup table for 8-bit input |
| gamut boundary | shared lightness/hue LUT with conservative correction or exact fallback |
| histogram | cached parallel accumulation using thread-local bins |
| interactive preview | immutable parameter snapshots, cancellable rendering, reuse prepared LUTs |
| identity operation | exact source copy, skip colour-space conversion |

Use float32 or better throughout rendering; quantize only at the output. Reuse source Oklab/Oklch data where the host's rendering model permits, but benchmark the memory cost before caching full-resolution float buffers. Never derive the output histogram or image from an already quantized previous preview.

The shared backend should expose conversion, gamut boundary estimation, hue wrapping, achromatic gating and identity checks. The curve editor and interpolator can be a separate reusable component. Host-specific rendering and UI code should not be mixed into the colour math.

The exact paint.net effect API, custom-dialog support and GPU path have not been verified. CPU reference rendering is sufficient for the first implementation; GPU acceleration can follow if supported and demonstrably useful.

## 8. development roadmap

| version | deliverable |
|---|---|
| 0.1 | standard-looking curve editor, point interactions, lightness curve |
| 0.2 | shared Oklab/Oklch renderer, direct chroma and opponent-channel curves |
| 0.3 | all hue-based maps, periodic interpolation, hue legend |
| 0.4 | remaining lightness/chroma cross-maps, histogram overlays |
| 0.5 | gamut mapping integration, optional gamut-relative preservation, performance and usability testing |
| 1.0 | production packaging, documentation and regression tests |

Multiple simultaneously active cross-maps, curve presets, import/export and an output histogram are candidates for later versions, not prerequisites for the core plugin. If stacked maps are added, define evaluation order explicitly and distinguish source-coordinate evaluation from sequential transformations.

## 9. acceptance tests

| test | required result |
|---|---|
| identity | each neutral map produces byte-identical pixels including alpha |
| grayscale ramp | lightness curve behaves as specified without colour casts |
| non-monotonic lightness curve | tonal inversions remain possible; interpolation does not overshoot segments |
| chroma curve origin | grayscale pixels remain grayscale |
| hue rotation | in-gamut output retains lightness and chroma within numerical tolerance |
| hue seam | curve value and first derivative match at 0/360°; no visible red seam |
| low-chroma hue mask | no colour-dependent lightness speckling in nearly neutral pixels |
| hue → chroma | 0× fully desaturates sufficiently chromatic pixels in the selected hue range; neutral regions remain unchanged |
| hue → lightness | targeted colours change lightness without unrelated hue shifts |
| opponent channels | a/b remapping can tint neutral pixels intentionally |
| gamut boundary | saturated target colours return in-gamut RGB; hue preserved where defined |
| endpoints | black/white clipping is intentional; no NaN, infinity or division by zero |
| transparency | alpha remains unchanged; transparent pixels do not pollute histogram |
| map switching | draft points persist, only selected map affects preview and final rendering |
| interaction | deletion, reset, dragging, keyboard editing and resize work consistently |
| preview parity | committed output matches final preview for identical parameters |

Test on colour wheels, smooth gradients, photographs of skin and foliage, neon-coloured artwork, low-chroma textures and transparent assets. Compare LUT rendering with direct high-precision evaluation. Establish tolerances and performance targets using real test images instead of assuming a particular host rendering speed.

## 10. design principles

The plugin's main distinction should be its transfer maps, not its interface. A user who opens okCurves for a simple contrast adjustment should encounter almost exactly the same workflow as in the built-in Curves dialog.

Retain one graph, one dropdown and familiar control-point interactions. Use additional UI only where the underlying mapping requires it (hue strip, signed axis or channel toggles). Avoid turning okCurves into a node editor or duplicating the other adjustments in the perceptual suite.

The initial decisions to support one map per invocation, use PCHIP-style interpolation, and keep direct chroma's origin locked are design proposals rather than limitations of Oklab. Revisit them if testing identifies a concrete workflow that justifies additional complexity.
