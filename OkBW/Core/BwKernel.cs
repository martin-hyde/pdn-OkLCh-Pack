using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkBW.Core;

public sealed class BwKernel : IPixelKernel
{
    public BwSettings Settings { get; }
    // Even at defaults, colored source pixels must become gray.
    public bool IsIdentity => false;
    private readonly OklabTone tone;
    private readonly bool anyHue, anyWeight, neutralTone;
    private readonly double chromaWeight;
    private readonly double[] weights;

    public BwKernel(BwSettings settings)
    {
        Settings = settings.Validated(); tone = new(Settings.Lightness, Settings.Contrast);
        anyHue = !Settings.Hues.IsZero; anyWeight = anyHue || Settings.Chroma != 0;
        neutralTone = Settings.Lightness == 0 && Settings.Contrast == 0;
        chromaWeight = Settings.Chroma / 100d;
        weights = Enumerable.Range(0, 8).Select(i => Settings.Hues.At(i) / 100d).ToArray();
    }

    public double HueWeight(double degrees)
    {
        double h = degrees - 360 * Math.Floor(degrees / 360);
        if (h < 25) h += 360;
        int index = 0;
        while (index < 7 && h >= HueAnchors.Angle(index + 1)) index++;
        double u = (h - HueAnchors.Angle(index)) / (HueAnchors.Angle(index + 1) - HueAnchors.Angle(index));
        double s = Smoothstep(u);
        return weights[index] + s * (weights[(index + 1) % 8] - weights[index]);
    }
    private static double Smoothstep(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    public static double HueGate(double chroma) => Smoothstep((chroma - .005) / .075);

    public double TargetLightness(Triple lab)
    {
        double delta = 0;
        if (anyWeight)
        {
            double chroma = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
            if (anyHue && chroma > .005)
            {
                double hue = Math.Atan2(lab.Z, lab.Y) * (180 / Math.PI);
                delta = .25 * HueWeight(hue) * HueGate(chroma);
            }
            delta += .25 * chromaWeight * Math.Clamp(chroma / .25, 0, 1);
        }
        return tone.Apply(lab.X + delta);
    }

    public void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        // Preserve invisible source data, matching the other CPU adjustments.
        if (source[3] == 0) { source[..4].CopyTo(output); return; }
        bool neutral = source[0] == source[1] && source[1] == source[2];
        if (neutral && neutralTone) { source[..4].CopyTo(output); return; }
        var lab = neutral ? new Triple(Math.Cbrt(Linear[source[0]]), 0, 0)
            : ToLab(Linear[source[2]], Linear[source[1]], Linear[source[0]]);
        double L = TargetLightness(lab);
        byte gray = Byte(Encode(L * L * L)), alpha = source[3];
        output[0] = gray; output[1] = gray; output[2] = gray; output[3] = alpha;
    }
}
