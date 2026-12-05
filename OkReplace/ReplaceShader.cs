using ComputeSharp;
using ComputeSharp.D2D1;
using PerceptualColor;

namespace OkReplace;

public sealed record ReplaceSettings
{
    public int? SourceRgb { get; init; }
    public int? ReplacementRgb { get; init; }
    public ReplacementMode ReplacementMode { get; init; }
    public MatchSettings Match { get; init; } = new();
    public bool PreviewMask { get; init; }

    internal int Source => SourceRgb ?? 0xffffff;
    internal int Replacement => ReplacementRgb ?? Source;
    internal Triple SourceLab => ColorMatchShader.TargetLab(ColorMatchShader.DecodeRgb(Source));
    internal string? Error => ColorMatchShader.Error(Match, SourceLab);
    internal bool IsIdentity => Error != null || (!PreviewMask &&
        (Match.Strength == 0 || (ReplacementMode == ReplacementMode.RelativeShift && Source == Replacement)));
}

[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct ReplaceShader : ID2D1PixelShader
{
    private const int RelativeShift = (int)ReplacementMode.RelativeShift;
    private const int ExactColor = (int)ReplacementMode.ExactColor;
    private readonly float3 source, destination, destinationRgb, shift, weights;
    private readonly float tolerance, softness, strength, sourceChroma;
    private readonly int matchMode, replacementMode, invert, preview;

    private readonly int displayP3;

    internal ReplaceShader(ReplaceSettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        var match = settings.Match;
        var target = settings.SourceLab;
        var linear = ColorMatchShader.DecodeRgb(settings.Replacement);
        var replacement = ColorMatchShader.TargetLab(linear);
        source = new((float)target.X, (float)target.Y, (float)target.Z);
        destination = new((float)replacement.X, (float)replacement.Y, (float)replacement.Z);
        destinationRgb = new((float)linear.X, (float)linear.Y, (float)linear.Z);
        shift = new((float)(replacement.X - target.X), (float)(replacement.Y - target.Y), (float)(replacement.Z - target.Z));
        sourceChroma = (float)Math.Sqrt(target.Y * target.Y + target.Z * target.Z);
        weights = new(match.LightnessWeight, match.ChromaWeight, match.HueWeight);
        tolerance = match.Tolerance;
        softness = match.Softness;
        strength = match.Strength;
        matchMode = (int)match.Mode;
        replacementMode = (int)settings.ReplacementMode;
        invert = match.Invert ? 1 : 0;
        preview = settings.PreviewMask ? 1 : 0;
    }

    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (preview == 0 && (pixel.W <= 0 || strength == 0 ||
            (replacementMode == RelativeShift && Hlsl.Dot(shift, shift) == 0))) return pixel;

        float3 lab = new(0, 0, 0);
        float amount = 0;
        if (pixel.W > 0 && strength > 0)
        {
            lab = ShaderColor.NeutralLab(pixel.XYZ);
            amount = ColorMatchShader.Amount(lab, source, sourceChroma, matchMode,
                weights, tolerance, softness, strength, invert);
        }

        if (preview != 0)
        {
            float gray = ShaderColor.Decode(amount);
            return new(gray, gray, gray, 1);
        }

        if (amount == 0) return pixel;
        float3 delta = shift;
        if (replacementMode != RelativeShift)
        {
            delta = destination - lab;
            if (replacementMode != ExactColor) delta.X = 0;
        }
        if (Hlsl.Dot(delta, delta) == 0) return pixel;

        float3 fromSource = lab - source;
        if (amount == 1 && (replacementMode == ExactColor ||
            (replacementMode == RelativeShift && Hlsl.Dot(fromSource, fromSource) <= 1e-12f)))
            return new(destinationRgb, pixel.W);

        float3 adjusted = lab + amount * delta;
        adjusted.X = Hlsl.Saturate(adjusted.X);
        return new(ShaderColor.MapLab(adjusted, displayP3), pixel.W);
    }
}
