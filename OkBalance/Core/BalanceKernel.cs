using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkBalance.Core;

public sealed class BalanceKernel
{
    public BalanceSettings Settings { get; }
    public bool IsIdentity { get; }
    private readonly double halfWidth;
    private readonly double shadowStart, shadowEnd, highlightStart, highlightEnd, inverseWidth;
    private readonly Triple shadowDelta, midtoneDelta, highlightDelta;

    public BalanceKernel(BalanceSettings settings)
    {
        Settings = settings.Validated();
        halfWidth = Math.Min(Settings.ShadowBoundary, Math.Min(1 - Settings.HighlightBoundary,
            (Settings.HighlightBoundary - Settings.ShadowBoundary) / 2)) * (.1 + .9 * Settings.Overlap);
        IsIdentity = Settings.IsIdentity;
        shadowStart = Settings.ShadowBoundary - halfWidth; shadowEnd = Settings.ShadowBoundary + halfWidth;
        highlightStart = Settings.HighlightBoundary - halfWidth; highlightEnd = Settings.HighlightBoundary + halfWidth;
        inverseWidth = 1 / (2 * halfWidth);
        Triple Prepare(BalanceOffset offset) => new(Settings.Strength * offset.Lightness, Settings.Strength * offset.A, Settings.Strength * offset.B);
        shadowDelta = Prepare(Settings.Shadow); midtoneDelta = Prepare(Settings.Midtone); highlightDelta = Prepare(Settings.Highlight);
    }

    public Triple Weights(double lightness)
    {
        static double Transition(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        double first = Transition((lightness - Settings.ShadowBoundary + halfWidth) / (2 * halfWidth));
        double second = Transition((lightness - Settings.HighlightBoundary + halfWidth) / (2 * halfWidth));
        return new(1 - first, first - second, second);
    }

    // All three offsets use original lightness, before any component is changed.
    public Triple TargetLab(Triple source)
    {
        if (IsIdentity) return source;
        var w = Weights(source.X); var s = Settings;
        return new(Math.Clamp(source.X + s.Strength * (w.X * s.Shadow.Lightness + w.Y * s.Midtone.Lightness + w.Z * s.Highlight.Lightness), 0, 1),
            source.Y + s.Strength * (w.X * s.Shadow.A + w.Y * s.Midtone.A + w.Z * s.Highlight.A),
            source.Z + s.Strength * (w.X * s.Shadow.B + w.Y * s.Midtone.B + w.Z * s.Highlight.B));
    }

    private Triple PreparedTargetLab(Triple source)
    {
        Triple delta;
        // Transition intervals cannot overlap. Most pixels need one prepared
        // offset; a transition needs only one smoothstep and one interpolation.
        if (source.X <= shadowStart) delta = shadowDelta;
        else if (source.X >= highlightEnd) delta = highlightDelta;
        else if (source.X >= shadowEnd && source.X <= highlightStart) delta = midtoneDelta;
        else
        {
            bool first = source.X < shadowEnd;
            double t = (source.X - (first ? shadowStart : highlightStart)) * inverseWidth;
            t = Math.Clamp(t, 0, 1); t = t * t * (3 - 2 * t);
            var low = first ? shadowDelta : midtoneDelta; var high = first ? midtoneDelta : highlightDelta;
            delta = new(low.X + t * (high.X - low.X), low.Y + t * (high.Y - low.Y), low.Z + t * (high.Z - low.Z));
        }
        return new(Math.Clamp(source.X + delta.X, 0, 1), source.Y + delta.Y, source.Z + delta.Z);
    }

    public static Triple MapToGamut(Triple target)
    {
        if (target.X <= 0 || target.X >= 1) return new(Math.Clamp(target.X, 0, 1), 0, 0);
        double chroma = Math.Sqrt(target.Y * target.Y + target.Z * target.Z);
        if (chroma < 1e-12) return new(target.X, 0, 0);
        if (InGamut(ToRgb(target.X, target.Y, target.Z))) return target;
        // The shared mapper brackets the first radial exit, including blue reentry.
        double limit = Math.Min(chroma, MaxChroma(target.X, target.Y / chroma, target.Z / chroma));
        return new(target.X, target.Y * limit / chroma, target.Z * limit / chroma);
    }

    public Triple MapLab(Triple source) => IsIdentity ? source : MapToGamut(TargetLab(source));
    public static Triple EncodedRgb(Triple lab)
    {
        var mapped = MapToGamut(lab);
        if (mapped.Y == 0 && mapped.Z == 0)
        {
            double gray = mapped.X <= 0 ? 0 : mapped.X >= 1 ? 1 : Encode(mapped.X * mapped.X * mapped.X);
            return new(gray, gray, gray);
        }
        var rgb = ToRgb(mapped.X, mapped.Y, mapped.Z);
        return new(Encode(Math.Clamp(rgb.X, 0, 1)), Encode(Math.Clamp(rgb.Y, 0, 1)), Encode(Math.Clamp(rgb.Z, 0, 1)));
    }

    public Triple Transform(double r, double g, double b)
    {
        if (IsIdentity) return new(r, g, b);
        var source = r == g && g == b ? new Triple(Math.Cbrt(Decode(r)), 0, 0) : ToLab(Decode(r), Decode(g), Decode(b));
        return EncodedRgb(TargetLab(source));
    }

    public void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (IsIdentity || source[3] == 0) { source[..4].CopyTo(output); return; }
        var lab = source[0] == source[1] && source[1] == source[2]
            ? new Triple(Math.Cbrt(Linear[source[0]]), 0, 0) : ToLab(Linear[source[2]], Linear[source[1]], Linear[source[0]]);
        var target = PreparedTargetLab(lab);
        if (target == lab) { source[..4].CopyTo(output); return; }
        var rgb = EncodedRgb(target); byte alpha = source[3];
        output[0] = Byte(rgb.Z); output[1] = Byte(rgb.Y); output[2] = Byte(rgb.X); output[3] = alpha;
    }

    public bool HasLightnessReversal()
    {
        // Each transition is a smoothstep. Its greatest slope is at its center;
        // the two intervals do not overlap, so these two tests are exhaustive.
        double peak = .75 / halfWidth * Settings.Strength;
        return 1 + peak * (Settings.Midtone.Lightness - Settings.Shadow.Lightness) < 0 ||
            1 + peak * (Settings.Highlight.Lightness - Settings.Midtone.Lightness) < 0;
    }
}
