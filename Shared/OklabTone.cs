namespace PerceptualColor;

// Prepared once per settings change; accepts weighted L outside [0,1].
public readonly struct OklabTone
{
    public double ContrastGain { get; }
    public double LightnessOffset { get; }
    public OklabTone(int lightness, int contrast)
    {
        if (lightness < -100 || lightness > 100 || contrast < -100 || contrast > 100)
            throw new ArgumentOutOfRangeException(nameof(lightness));
        ContrastGain = Math.Pow(2, 2 * contrast / 100d);
        LightnessOffset = lightness / 100d;
    }
    // The sole clamp comes after all color-dependent and global adjustments.
    public double Apply(double lightness) => Math.Clamp(.5 + ContrastGain * (lightness - .5) + LightnessOffset, 0, 1);
}
