using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkCurves.Core;

public sealed class CurvesKernel
{
    public CurvesSettings Settings { get; }
    public bool IsIdentity { get; }
    private readonly bool displayP3;
    private readonly CurveLut first, second;
    public CurvesKernel(CurvesSettings settings, bool displayP3 = false)
    {
        this.displayP3 = displayP3;
        settings.Validate(); Settings = settings; IsIdentity = settings.IsIdentity;
        first = new(settings.First, MapInfo.For(settings.Map).Periodic);
        second = new(settings.Second, false);
    }

    public static double Wrap(double degrees) => degrees - 360 * Math.Floor(degrees / 360);
    public static double NeutralGate(double chroma)
    {
        double t = Math.Clamp((chroma - .001) / .019, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public Triple Transform(double r, double g, double b)
    {
        if (IsIdentity) return new(r, g, b);
        var lab = ToLab(Decode(r), Decode(g), Decode(b));
        // The forward matrix has tiny residuals on grays; retain exact neutrality.
        if (r == g && g == b) lab = new(Math.Cbrt(Decode(r)), 0, 0);
        return TransformLab(lab);
    }

    private Triple TransformLab(Triple source)
    {
        double L = source.X, C = Math.Sqrt(source.Y * source.Y + source.Z * source.Z);
        double h = C < 1e-12 ? 0 : Wrap(Math.Atan2(source.Z, source.Y) * 180 / Math.PI);
        double targetL = L, targetC = C, targetH = h;
        double gate = NeutralGate(C);
        switch (Settings.Map)
        {
            case TransferMap.LightnessToLightness: targetL = first.Evaluate(L); break;
            case TransferMap.ChromaToChroma: targetC = .4 * first.Evaluate(C / .4); break;
            case TransferMap.OpponentChannels:
                double a = .8 * first.Evaluate((source.Y + .4) / .8) - .4;
                double b = .8 * second.Evaluate((source.Z + .4) / .8) - .4;
                targetC = Math.Sqrt(a * a + b * b);
                targetH = targetC < 1e-12 ? 0 : Wrap(Math.Atan2(b, a) * 180 / Math.PI);
                break;
            case TransferMap.HueToHue: targetH += (first.Evaluate(h / 360) * 360 - 180) * gate; break;
            case TransferMap.HueToChroma: targetC *= 1 + (first.Evaluate(h / 360) * 2 - 1) * gate; break;
            case TransferMap.HueToLightness: targetL += (first.Evaluate(h / 360) - .5) * gate; break;
            case TransferMap.LightnessToChroma: targetC *= first.Evaluate(L) * 2; break;
            case TransferMap.LightnessToHue: targetH += first.Evaluate(L) * 360 - 180; break;
            case TransferMap.ChromaToLightness: targetL += first.Evaluate(C / .4) - .5; break;
            case TransferMap.ChromaToHue: targetH += first.Evaluate(C / .4) * 360 - 180; break;
        }
        targetL = Math.Clamp(targetL, 0, 1); targetC = Math.Max(0, targetC);
        targetH = Wrap(targetH);
        double ca = Math.Cos(targetH * Math.PI / 180), cb = Math.Sin(targetH * Math.PI / 180);
        bool changesLightnessOrHue = Settings.Map is not (TransferMap.ChromaToChroma or TransferMap.HueToChroma or TransferMap.LightnessToChroma or TransferMap.OpponentChannels);
        if (Settings.GamutRelative && changesLightnessOrHue && C > 1e-12)
        {
            double oldMax = MaxChroma(L, Math.Cos(h * Math.PI / 180), Math.Sin(h * Math.PI / 180), displayP3);
            targetC = oldMax > 1e-6 ? C * MaxChroma(targetL, ca, cb, displayP3) / oldMax : 0;
        }
        if (targetC < 1e-12)
        {
            double gray = Encode(targetL * targetL * targetL);
            return new(gray, gray, gray);
        }
        var rgb = ToRgb(targetL, targetC * ca, targetC * cb);
        if (!InGamut(displayP3 ? ToDisplayP3(rgb) : rgb))
        {
            targetC = Math.Min(targetC, MaxChroma(targetL, ca, cb, displayP3));
            rgb = ToRgb(targetL, targetC * ca, targetC * cb);
        }
        rgb = ClampLinearRgb(rgb, displayP3);
        return new(Encode(rgb.X), Encode(rgb.Y), Encode(rgb.Z));
    }

    public void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (IsIdentity || source[3] == 0) { source[..4].CopyTo(output); return; }
        // Use the shared 8-bit decode table in the hot path.
        var lab = ToLab(Linear[source[2]], Linear[source[1]], Linear[source[0]]);
        if (source[0] == source[1] && source[1] == source[2]) lab = new(Math.Cbrt(Linear[source[0]]), 0, 0);
        var rgb = TransformLab(lab);
        byte alpha = source[3];
        output[0] = Byte(rgb.Z); output[1] = Byte(rgb.Y); output[2] = Byte(rgb.X); output[3] = alpha;
    }
}
