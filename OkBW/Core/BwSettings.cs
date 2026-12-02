namespace OkBW.Core;

public enum FilterPreset { None, Yellow, Orange, Red, Green, Blue, Custom }

public readonly record struct HueWeights(int Red = 0, int Orange = 0, int Yellow = 0, int Green = 0,
    int Cyan = 0, int Blue = 0, int Purple = 0, int Magenta = 0)
{
    public bool IsZero => this == default;
    public int At(int index) => index switch
    {
        0 => Red, 1 => Orange, 2 => Yellow, 3 => Green, 4 => Cyan, 5 => Blue, 6 => Purple, 7 => Magenta,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
    public HueWeights With(int index, int value) => index switch
    {
        0 => this with { Red = value }, 1 => this with { Orange = value }, 2 => this with { Yellow = value },
        3 => this with { Green = value }, 4 => this with { Cyan = value }, 5 => this with { Blue = value },
        6 => this with { Purple = value }, 7 => this with { Magenta = value }, _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
}

public sealed record BwSettings
{
    public int Lightness { get; init; }
    public int Contrast { get; init; }
    public int Chroma { get; init; }
    public HueWeights Hues { get; init; }
    // UI metadata only; pixel processing uses the weights, never this label.
    public FilterPreset Filter { get; init; }
    public BwSettings Validated()
    {
        static void Slider(int value) { if (value < -100 || value > 100) throw new ArgumentOutOfRangeException(nameof(BwSettings)); }
        Slider(Lightness); Slider(Contrast); Slider(Chroma);
        for (int i = 0; i < 8; i++) Slider(Hues.At(i));
        if (!Enum.IsDefined(Filter)) throw new ArgumentOutOfRangeException(nameof(Filter));
        return this;
    }
    public BwSettings WithHue(int index, int value) => (this with { Hues = Hues.With(index, value), Filter = FilterPreset.Custom }).Validated();
    public BwSettings WithFilter(FilterPreset filter) => (this with
    {
        Filter = filter,
        Hues = filter switch
        {
            FilterPreset.None => default,
            FilterPreset.Yellow => new(10, 15, 20, 5, -15, -30, -20, -5),
            FilterPreset.Orange => new(25, 35, 20, -10, -35, -50, -30, 0),
            FilterPreset.Red => new(45, 25, 5, -30, -60, -65, -35, 15),
            FilterPreset.Green => new(-35, -20, 10, 40, 15, -10, -25, -35),
            FilterPreset.Blue => new(-35, -45, -40, -15, 20, 40, 25, -5),
            FilterPreset.Custom => Hues,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        }
    }).Validated();
}

public static class HueAnchors
{
    public const int Count = 8;
    public static double Angle(int index) => index switch
    { 0 => 25, 1 => 55, 2 => 100, 3 => 145, 4 => 195, 5 => 255, 6 => 290, 7 => 335, 8 => 385, _ => throw new ArgumentOutOfRangeException(nameof(index)) };
    public static string Name(int index) => index switch
    { 0 => "Red", 1 => "Orange", 2 => "Yellow", 3 => "Green", 4 => "Cyan", 5 => "Blue", 6 => "Purple", 7 => "Magenta", _ => throw new ArgumentOutOfRangeException(nameof(index)) };
}
