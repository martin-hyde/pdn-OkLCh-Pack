namespace OkLevels.Core;

public enum ColorMode { Oklab, Rgb, LinearRgb }
public enum ChromaMode { Absolute, Proportional, GamutRelative, Adaptive }

// Immutable snapshots are safe to share with histogram workers and render tokens.
public sealed record LevelsSettings
{
    public ColorMode Mode { get; init; }
    public ChromaMode Chroma { get; init; }
    public double InputBlack { get; init; }
    public double InputWhite { get; init; } = 1;
    public double OutputBlack { get; init; }
    public double OutputWhite { get; init; } = 1;
    public double Gamma { get; init; } = 1;
    public double ShadowSoftness { get; init; }
    public double HighlightSoftness { get; init; }
    public bool SplitGamma { get; init; }
    public double ShadowGamma { get; init; } = 1;
    public double HighlightGamma { get; init; } = 1;
    public double Midpoint { get; init; } = .5;
    public bool Red { get; init; } = true;
    public bool Green { get; init; } = true;
    public bool Blue { get; init; } = true;

    public bool IsIdentity => (Mode != ColorMode.Oklab && !Red && !Green && !Blue) ||
        (InputBlack == 0 && InputWhite == 1 && OutputBlack == 0 && OutputWhite == 1 &&
        ShadowSoftness == 0 && HighlightSoftness == 0 &&
        (SplitGamma ? ShadowGamma == 1 && HighlightGamma == 1 : Gamma == 1));

    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Chroma)) throw new ArgumentException("Unknown color mode.");
        Unit(InputBlack); Unit(InputWhite); Unit(OutputBlack); Unit(OutputWhite);
        Unit(ShadowSoftness); Unit(HighlightSoftness);
        if (InputBlack >= InputWhite || OutputBlack > OutputWhite) throw new ArgumentException("Invalid levels endpoints.");
        if (!double.IsFinite(Midpoint) || Midpoint < .01 || Midpoint > .99) throw new ArgumentOutOfRangeException(nameof(Midpoint));
        foreach (double g in new[] { Gamma, ShadowGamma, HighlightGamma })
            if (!double.IsFinite(g) || g < .1 || g > 10) throw new ArgumentOutOfRangeException(nameof(Gamma));
    }

    private static void Unit(double x)
    {
        if (!double.IsFinite(x) || x < 0 || x > 1) throw new ArgumentOutOfRangeException(nameof(x));
    }
}

public sealed record AutoOptions
{
    public double ShadowPercent { get; init; } = .5;
    public double HighlightPercent { get; init; } = .5;
    public bool IgnoreTransparent { get; init; } = true;
    public bool RespectSelection { get; init; } = true;
}
