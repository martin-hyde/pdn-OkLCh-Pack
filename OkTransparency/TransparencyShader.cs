using ComputeSharp;
using ComputeSharp.D2D1;
using PerceptualColor;

namespace OkTransparency;

public sealed record TransparencySettings
{
    public int? TargetRgb { get; init; }
    public MatchSettings Match { get; init; } = new();
    public bool PreviewMask { get; init; }
    public bool Decontaminate { get; init; }

    internal Triple LinearTarget => ColorMatchShader.DecodeRgb(TargetRgb ?? 0xffffff);

    internal string? Error => ColorMatchShader.Error(Match, ColorMatchShader.TargetLab(LinearTarget));
    internal bool IsIdentity => Error != null || (!PreviewMask && Match.Strength == 0);
}

[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct TransparencyShader : ID2D1PixelShader
{
    private readonly float3 matte, target, weights;
    private readonly float tolerance, softness, strength, targetChroma;
    private readonly int mode, invert, preview, decontaminate;

    private readonly int displayP3;

    internal TransparencyShader(TransparencySettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        var match = settings.Match;
        var linear = settings.LinearTarget;
        var lab = ColorMatchShader.TargetLab(linear);
        matte = new((float)linear.X, (float)linear.Y, (float)linear.Z);
        target = new((float)lab.X, (float)lab.Y, (float)lab.Z);
        targetChroma = (float)Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
        weights = new(match.LightnessWeight, match.ChromaWeight, match.HueWeight);
        tolerance = match.Tolerance;
        softness = match.Softness;
        strength = match.Strength;
        mode = (int)match.Mode;
        invert = match.Invert ? 1 : 0;
        preview = settings.PreviewMask ? 1 : 0;
        decontaminate = settings.Decontaminate && !match.Invert ? 1 : 0;
    }

    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        float amount = 0;
        if (pixel.W > 0 && strength > 0)
            amount = ColorMatchShader.Amount(ShaderColor.NeutralLab(pixel.XYZ), target, targetChroma,
                mode, weights, tolerance, softness, strength, invert);

        if (preview != 0)
        {
            // Map coverage to the same numeric gray value in the sRGB preview.
            float gray = ShaderColor.Decode(amount);
            return new(gray, gray, gray, 1);
        }

        if (amount == 0) return pixel;
        float retained = 1 - amount;
        float3 rgb = pixel.XYZ;
        if (decontaminate != 0 && retained >= 1 / 255f)
            rgb = ShaderColor.ClampToTarget((rgb - amount * matte) / retained, displayP3);
        return new(rgb, pixel.W * retained);
    }
}
