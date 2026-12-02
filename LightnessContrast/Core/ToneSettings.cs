namespace LightnessContrast.Core;

public enum ToneMode { OklabLightness, RelativeLuminance }

// Both brightness values are stored so switching mode never converts their units.
public sealed record ToneSettings
{
    public ToneMode Mode { get; init; }
    public int Lightness { get; init; }
    public double Exposure { get; init; }
    public int Contrast { get; init; }
    public bool IsIdentity => Contrast == 0 && (Mode == ToneMode.OklabLightness ? Lightness == 0 : Exposure == 0);
    public ToneSettings Validated()
    {
        if (!Enum.IsDefined(Mode) || Lightness < -100 || Lightness > 100 || Contrast < -100 || Contrast > 100 ||
            !double.IsFinite(Exposure) || Exposure < -4 || Exposure > 4)
            throw new ArgumentOutOfRangeException(nameof(ToneSettings));
        return this;
    }
}
