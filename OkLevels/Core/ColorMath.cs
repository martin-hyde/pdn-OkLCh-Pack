using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkLevels.Core;

public static class ColorMath
{
    public static Triple Transform(double r, double g, double b, LevelsSettings s)
    {
        if (s.IsIdentity) return new(r, g, b);
        if (s.Mode != ColorMode.Oklab)
        {
            bool linear = s.Mode == ColorMode.LinearRgb;
            double Channel(double c, bool enabled) => !enabled ? c : linear ? Encode(ToneCurve.Map(Decode(c), s)) : ToneCurve.Map(c, s);
            return new(Channel(r, s.Red), Channel(g, s.Green), Channel(b, s.Blue));
        }
        if (r == g && g == b)
        {
            double lightness = ToneCurve.Map(Math.Cbrt(Decode(r)), s);
            double neutral = Encode(lightness * lightness * lightness);
            return new(neutral, neutral, neutral);
        }
        Triple lab = ToLab(Decode(r), Decode(g), Decode(b));
        double L = ToneCurve.Map(lab.X, s);
        if (L <= 0) return new(0, 0, 0);
        if (L >= 1) return new(1, 1, 1);
        double C = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
        if (C < 1e-6 || (r == g && g == b))
        {
            double neutral = Encode(L * L * L);
            return new(neutral, neutral, neutral);
        }
        double ca = lab.Y / C, cb = lab.Z / C;
        double desired = C;
        if (s.Chroma == ChromaMode.Proportional) desired = lab.X <= 1e-6 ? 0 : C * L / lab.X;
        if (s.Chroma is ChromaMode.GamutRelative or ChromaMode.Adaptive)
        {
            double oldMax = MaxChroma(lab.X, ca, cb);
            double relative = oldMax <= 1e-6 ? 0 : C * MaxChroma(L, ca, cb) / oldMax;
            desired = s.Chroma == ChromaMode.Adaptive ? (C + relative) * .5 : relative;
        }
        Triple rgb = ToRgb(L, desired * ca, desired * cb);
        if (!InGamut(rgb))
        {
            desired = Math.Min(desired, MaxChroma(L, ca, cb));
            rgb = ToRgb(L, desired * ca, desired * cb);
        }
        return new(Encode(Math.Clamp(rgb.X, 0, 1)), Encode(Math.Clamp(rgb.Y, 0, 1)), Encode(Math.Clamp(rgb.Z, 0, 1)));
    }

    public static void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output, LevelsSettings settings)
    {
        if (source[3] == 0 || settings.IsIdentity) { source[..4].CopyTo(output); return; }
        var rgb = Transform(source[2] / 255d, source[1] / 255d, source[0] / 255d, settings);
        output[0] = Byte(rgb.Z); output[1] = Byte(rgb.Y); output[2] = Byte(rgb.X); output[3] = source[3];
    }
}
