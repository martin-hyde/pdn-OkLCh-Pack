using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace ChromaHue.Core;

public readonly record struct MappedLab(Triple Lab, bool GamutReduced);

// Float64 reference for the GPU pipeline, strips and optional diagnostics.
public sealed class ChromaKernel
{
    public ChromaSettings Settings { get; }
    private readonly double cosine, sine;

    public ChromaKernel(ChromaSettings settings)
    {
        Settings = settings.Validated();
        double angle = Settings.HueDegrees * Math.PI / 180;
        cosine = Math.Cos(angle); sine = Math.Sin(angle);
    }

    public MappedLab MapLab(Triple lab)
    {
        var s = Settings;
        if (s.IsIdentity) return new(lab, false);
        double L = Math.Clamp(lab.X + s.Lightness, 0, 1);
        double C = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
        if (C <= 1e-6 || s.Chroma == 0) return new(new(L, 0, 0), false);
        double a = (lab.Y * cosine - lab.Z * sine) / C;
        double b = (lab.Y * sine + lab.Z * cosine) / C;
        double scaled = C * s.Chroma;
        double limit = MaxChroma(L, a, b);
        if (s.Preservation == ChromaPreservation.GamutRelative && (s.HueDegrees != 0 || s.Lightness != 0))
        {
            double sourceLimit = MaxChroma(lab.X, lab.Y / C, lab.Z / C);
            scaled = (sourceLimit <= 1e-9 ? 0 : Math.Clamp(C / sourceLimit, 0, 1)) * limit * s.Chroma;
        }
        double q = limit <= 1e-9 ? 1 : Math.Clamp(scaled / limit, 0, 1);
        double desired = scaled * (1 + s.Vibrance * (1 - q));
        double output = Math.Min(desired, limit);
        return new(new(L, output * a, output * b), desired > limit + 1e-6);
    }

    public Triple Transform(double r, double g, double b, out bool gamutReduced)
    {
        gamutReduced = false;
        if (Settings.IsIdentity) return new(r, g, b);
        // Exact RGB neutrals do not acquire a hue from matrix roundoff.
        if (r == g && g == b)
        {
            double L = Math.Clamp(Math.Cbrt(Decode(r)) + Settings.Lightness, 0, 1);
            double gray = Encode(L * L * L);
            return new(gray, gray, gray);
        }
        MappedLab mapped = MapLab(ToLab(Decode(r), Decode(g), Decode(b)));
        gamutReduced = mapped.GamutReduced;
        Triple rgb = ToRgb(mapped.Lab.X, mapped.Lab.Y, mapped.Lab.Z);
        return new(Encode(Math.Clamp(rgb.X, 0, 1)), Encode(Math.Clamp(rgb.Y, 0, 1)), Encode(Math.Clamp(rgb.Z, 0, 1)));
    }

    public void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (source[3] == 0 || Settings.IsIdentity) { source[..4].CopyTo(output); return; }
        Triple rgb = Transform(source[2] / 255d, source[1] / 255d, source[0] / 255d, out _);
        output[0] = Byte(rgb.Z); output[1] = Byte(rgb.Y); output[2] = Byte(rgb.X); output[3] = source[3];
    }
}
