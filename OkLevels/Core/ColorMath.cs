using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkLevels.Core;

public static class ColorMath
{
    public static Triple Transform(double r, double g, double b, LevelsSettings s, bool displayP3 = false)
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
            double oldMax = MaxChroma(lab.X, ca, cb, displayP3);
            double relative = oldMax <= 1e-6 ? 0 : C * MaxChroma(L, ca, cb, displayP3) / oldMax;
            desired = s.Chroma == ChromaMode.Adaptive ? (C + relative) * .5 : relative;
        }
        Triple rgb = ToRgb(L, desired * ca, desired * cb);
        if (!InGamut(displayP3 ? ToDisplayP3(rgb) : rgb))
        {
            desired = Math.Min(desired, MaxChroma(L, ca, cb, displayP3));
            rgb = ToRgb(L, desired * ca, desired * cb);
        }
        rgb = ClampLinearRgb(rgb, displayP3);
        return new(Encode(rgb.X), Encode(rgb.Y), Encode(rgb.Z));
    }
}
