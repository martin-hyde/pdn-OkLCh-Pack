using ComputeSharp;
using ComputeSharp.D2D1;
using static PerceptualColor.ShaderColor;
using OkBalance.Core;
namespace OkBalance;
[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct BalanceShader : ID2D1PixelShader
{
    private readonly float3 shadow, midtone, highlight;
    private readonly float p, q, inverseWidth;
    private readonly int identity;
    private readonly int displayP3;
    public BalanceShader(BalanceSettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        var s = settings.Validated();
        shadow = new((float)(s.Shadow.Lightness * s.Strength), (float)(s.Shadow.A * s.Strength), (float)(s.Shadow.B * s.Strength));
        midtone = new((float)(s.Midtone.Lightness * s.Strength), (float)(s.Midtone.A * s.Strength), (float)(s.Midtone.B * s.Strength));
        highlight = new((float)(s.Highlight.Lightness * s.Strength), (float)(s.Highlight.A * s.Strength), (float)(s.Highlight.B * s.Strength));
        p = (float)s.ShadowBoundary; q = (float)s.HighlightBoundary;
        double width = Math.Min(s.ShadowBoundary, Math.Min(1 - s.HighlightBoundary, (s.HighlightBoundary - s.ShadowBoundary) / 2)) * (.1 + .9 * s.Overlap);
        inverseWidth = (float)(1 / (2 * width)); identity = s.IsIdentity ? 1 : 0;
    }
    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (identity != 0 || pixel.W == 0) return pixel;
        float3 lab = NeutralLab(pixel.XYZ);
        float a = Hlsl.Saturate((lab.X - p) * inverseWidth + .5f);
        float b = Hlsl.Saturate((lab.X - q) * inverseWidth + .5f);
        a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        float3 target = lab + (1 - a) * shadow + (a - b) * midtone + b * highlight;
        target.X = Hlsl.Saturate(target.X);
        return new(MapLab(target, displayP3), pixel.W);
    }
}
