namespace ChromaHue.Core;

public enum ChromaPreservation { Absolute, GamutRelative }
public enum RgbGamut { Srgb }

// Render tokens and analysis workers share immutable snapshots.
public sealed record ChromaSettings
{
    public double HueDegrees { get; init; }
    public double Chroma { get; init; } = 1;
    public double Vibrance { get; init; }
    public double Lightness { get; init; }
    public ChromaPreservation Preservation { get; init; }
    public RgbGamut Gamut { get; init; }

    public bool IsIdentity => HueDegrees == 0 && Chroma == 1 && Vibrance == 0 && Lightness == 0;

    public ChromaSettings Validated()
    {
        if (!Enum.IsDefined(Preservation) || Gamut != RgbGamut.Srgb)
            throw new ArgumentException("Unsupported chroma preservation or RGB gamut.");
        return this with
        {
            HueDegrees = Limit(HueDegrees, -180, 180), Chroma = Limit(Chroma, 0, 2),
            Vibrance = Limit(Vibrance, -1, 1), Lightness = Limit(Lightness, -1, 1)
        };
    }

    private static double Limit(double value, double min, double max) => double.IsFinite(value)
        ? Math.Clamp(value, min, max) : throw new ArgumentException("Adjustment values must be finite.");
}
