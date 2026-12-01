namespace OkCurves.Core;

public enum TransferMap
{
    LightnessToLightness, ChromaToChroma, OpponentChannels,
    HueToHue, HueToChroma, HueToLightness,
    LightnessToChroma, LightnessToHue, ChromaToLightness, ChromaToHue
}

public enum InputComponent { Lightness, Chroma, Opponent, Hue }

public sealed record MapInfo(string Name, InputComponent Input, string Channel, string InputLabel,
    string OutputLabel, double InputMin, double InputMax, double OutputMin, double OutputMax, bool Diagonal)
{
    public bool Periodic => Input == InputComponent.Hue;
    public double Neutral(double x) => Diagonal ? x : .5;
    public double InputValue(double x) => InputMin + x * (InputMax - InputMin);
    public double OutputValue(double y) => OutputMin + y * (OutputMax - OutputMin);

    public static MapInfo For(TransferMap map) => map switch
    {
        TransferMap.LightnessToLightness => new("Lightness → Lightness", InputComponent.Lightness, "Lightness", "Input lightness", "Output lightness", 0, 100, 0, 100, true),
        TransferMap.ChromaToChroma => new("Chroma → Chroma", InputComponent.Chroma, "Chroma", "Input chroma", "Output chroma", 0, .4, 0, .4, true),
        TransferMap.OpponentChannels => new("Opponent channels (a/b)", InputComponent.Opponent, "a", "Input a / b", "Output a / b", -.4, .4, -.4, .4, true),
        TransferMap.HueToHue => new("Hue → Hue", InputComponent.Hue, "Hue", "Input hue (°)", "Hue offset (°)", 0, 360, -180, 180, false),
        TransferMap.HueToChroma => new("Hue → Chroma", InputComponent.Hue, "Chroma", "Input hue (°)", "Chroma multiplier (×)", 0, 360, 0, 2, false),
        TransferMap.HueToLightness => new("Hue → Lightness", InputComponent.Hue, "Lightness", "Input hue (°)", "Lightness offset", 0, 360, -50, 50, false),
        TransferMap.LightnessToChroma => new("Lightness → Chroma", InputComponent.Lightness, "Chroma", "Input lightness", "Chroma multiplier (×)", 0, 100, 0, 2, false),
        TransferMap.LightnessToHue => new("Lightness → Hue", InputComponent.Lightness, "Hue", "Input lightness", "Hue offset (°)", 0, 100, -180, 180, false),
        TransferMap.ChromaToLightness => new("Chroma → Lightness", InputComponent.Chroma, "Lightness", "Input chroma", "Lightness offset", 0, .4, -50, 50, false),
        TransferMap.ChromaToHue => new("Chroma → Hue", InputComponent.Chroma, "Hue", "Input chroma", "Hue offset (°)", 0, .4, -180, 180, false),
        _ => throw new ArgumentOutOfRangeException(nameof(map))
    };
}

public sealed record CurvesSettings
{
    public TransferMap Map { get; init; }
    public Curve First { get; init; } = Curve.Identity(TransferMap.LightnessToLightness);
    public Curve Second { get; init; } = Curve.Identity(TransferMap.OpponentChannels);
    public bool GamutRelative { get; init; }
    public bool IsIdentity => First.IsIdentity(Map) && (Map != TransferMap.OpponentChannels || Second.IsIdentity(Map));

    public void Validate()
    {
        if (!Enum.IsDefined(Map)) throw new ArgumentException("Unknown transfer map.");
        if (First is null || Second is null) throw new ArgumentException("Missing curve.");
        First.Validate(Map);
        Second.Validate(TransferMap.OpponentChannels);
    }

    public static CurvesSettings Identity(TransferMap map) => new() { Map = map, First = Curve.Identity(map) };
}
