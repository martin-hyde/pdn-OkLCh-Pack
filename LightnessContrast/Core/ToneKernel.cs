using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace LightnessContrast.Core;

public sealed class ToneKernel : IPixelKernel
{
    public ToneSettings Settings { get; }
    public bool IsIdentity => Settings.IsIdentity;
    private readonly double contrastGain, exposureGain;
    private readonly OklabTone tone;
    public ToneKernel(ToneSettings settings)
    {
        Settings = settings.Validated();
        tone = new(Settings.Lightness, Settings.Contrast);
        contrastGain = tone.ContrastGain;
        exposureGain = Math.Pow(2, Settings.Exposure);
    }
    // Clamp only after brightness/exposure, so contrast does not clip early.
    public double ToneLightness(double L) => tone.Apply(L);
    public double ToneLuminance(double Y) => Math.Clamp((.125 + contrastGain * (Y - .125)) * exposureGain, 0, 1);
    public static double Luminance(Triple rgb) => .2126 * rgb.X + .7152 * rgb.Y + .0722 * rgb.Z;

    public static Triple MapOklab(double L, double a, double b)
    {
        if (L <= 0) return new(0, 0, 0);
        if (L >= 1) return new(1, 1, 1);
        if (a == 0 && b == 0) return new(L * L * L, L * L * L, L * L * L);
        var rgb = ToRgb(L, a, b);
        if (InGamut(rgb)) return rgb;
        double chroma = Math.Sqrt(a * a + b * b);
        double limit = Math.Min(chroma, MaxChroma(L, a / chroma, b / chroma));
        rgb = ToRgb(L, a * limit / chroma, b * limit / chroma);
        // Verify the shared boundary result; correct numerical boundary excursions.
        if (!InGamut(rgb))
        {
            double low = 0, high = limit;
            for (int i = 0; i < 24; i++)
            {
                double mid = (low + high) / 2;
                if (InGamut(ToRgb(L, a * mid / chroma, b * mid / chroma))) low = mid; else high = mid;
            }
            rgb = ToRgb(L, a * low / chroma, b * low / chroma);
        }
        return rgb;
    }

    public static Triple MapLuminance(Triple scaled, double Y)
    {
        if (Y <= 0) return new(0, 0, 0);
        if (Y >= 1) return new(1, 1, 1);
        if (InGamut(scaled)) return scaled;
        double t = 1;
        static double Bound(double channel, double Y) => channel > Y ? (1 - Y) / (channel - Y) : channel < Y ? Y / (Y - channel) : 1;
        t = Math.Min(t, Bound(scaled.X, Y)); t = Math.Min(t, Bound(scaled.Y, Y)); t = Math.Min(t, Bound(scaled.Z, Y));
        t = Math.Clamp(t, 0, 1);
        return new(Y + t * (scaled.X - Y), Y + t * (scaled.Y - Y), Y + t * (scaled.Z - Y));
    }

    // Straight-alpha BGRA32 from paint.net's public bitmap API; only RGB changes.
    public void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (IsIdentity || source[3] == 0) { source[..4].CopyTo(output); return; }
        var linear = new Triple(Linear[source[2]], Linear[source[1]], Linear[source[0]]);
        var result = TransformLinear(linear);
        if (result == linear) { source[..4].CopyTo(output); return; }
        byte alpha = source[3];
        output[0] = Byte(Encode(Math.Clamp(result.Z, 0, 1)));
        output[1] = Byte(Encode(Math.Clamp(result.Y, 0, 1)));
        output[2] = Byte(Encode(Math.Clamp(result.X, 0, 1))); output[3] = alpha;
    }

    public Triple TransformLinear(Triple rgb)
    {
        if (IsIdentity) return rgb;
        if (Settings.Mode == ToneMode.OklabLightness)
        {
            var lab = rgb.X == rgb.Y && rgb.Y == rgb.Z ? new Triple(Math.Cbrt(rgb.X), 0, 0) : ToLab(rgb.X, rgb.Y, rgb.Z);
            double L = ToneLightness(lab.X);
            return L == lab.X ? rgb : MapOklab(L, lab.Y, lab.Z);
        }
        double Y = Luminance(rgb), target = ToneLuminance(Y);
        if (target == Y) return rgb;
        if (target <= 0) return new(0, 0, 0);
        if (target >= 1) return new(1, 1, 1);
        if (Y <= 1e-8) return new(target, target, target);
        double gain = target / Y;
        return MapLuminance(new(rgb.X * gain, rgb.Y * gain, rgb.Z * gain), target);
    }
}
