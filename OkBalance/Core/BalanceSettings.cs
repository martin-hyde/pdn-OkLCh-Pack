namespace OkBalance.Core;

public readonly record struct BalanceOffset(double A = 0, double B = 0, double Lightness = 0)
{
    public const double MaxRadius = .1;
    public BalanceOffset Validated()
    {
        if (!double.IsFinite(A) || !double.IsFinite(B) || !double.IsFinite(Lightness) || Math.Abs(Lightness) > .25)
            throw new ArgumentOutOfRangeException(nameof(BalanceOffset));
        double radius = Math.Sqrt(A * A + B * B);
        // Rescale before taking the norm so very large finite inputs cannot overflow.
        double largest = Math.Max(Math.Abs(A), Math.Abs(B));
        if (largest > MaxRadius)
        {
            double x = A / largest, y = B / largest;
            double scale = MaxRadius / Math.Sqrt(x * x + y * y);
            return new(x * scale, y * scale, Lightness);
        }
        return radius > MaxRadius ? new(A * MaxRadius / radius, B * MaxRadius / radius, Lightness) : this;
    }
}

public sealed record BalanceSettings
{
    public BalanceOffset Shadow { get; init; }
    public BalanceOffset Midtone { get; init; }
    public BalanceOffset Highlight { get; init; }
    public double ShadowBoundary { get; init; } = 1d / 3;
    public double HighlightBoundary { get; init; } = 2d / 3;
    public double Overlap { get; init; } = .5;
    public double Strength { get; init; } = 1;
    public bool IsIdentity => Strength == 0 || (Shadow == default && Midtone == default && Highlight == default);

    public BalanceSettings Validated()
    {
        if (!double.IsFinite(ShadowBoundary) || !double.IsFinite(HighlightBoundary) ||
            ShadowBoundary < .1 || HighlightBoundary > .9 || HighlightBoundary - ShadowBoundary < .1 - 1e-12 ||
            !double.IsFinite(Overlap) || Overlap < 0 || Overlap > 1 ||
            !double.IsFinite(Strength) || Strength < 0 || Strength > 1)
            throw new ArgumentOutOfRangeException(nameof(BalanceSettings));
        return this with { Shadow = Shadow.Validated(), Midtone = Midtone.Validated(), Highlight = Highlight.Validated() };
    }

    public BalanceOffset Range(int index) => index switch { 0 => Shadow, 1 => Midtone, 2 => Highlight, _ => throw new ArgumentOutOfRangeException(nameof(index)) };
    public BalanceSettings WithRange(int index, BalanceOffset value) => index switch
    {
        0 => this with { Shadow = value.Validated() }, 1 => this with { Midtone = value.Validated() },
        2 => this with { Highlight = value.Validated() }, _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
}
