using ComputeSharp;
using ComputeSharp.D2D1;
using static PerceptualColor.ShaderColor;
using LightnessContrast.Core;
namespace LightnessContrast;
[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct ToneShader : ID2D1PixelShader
{
    private readonly float offset, gain, exposure;
    private readonly int mode, identity;
    private readonly int displayP3;
    public ToneShader(ToneSettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        var s = settings.Validated(); offset = s.Lightness / 100f;
        gain = (float)Math.Pow(2, 2 * s.Contrast / 100d); exposure = (float)Math.Pow(2, s.Exposure);
        mode = (int)s.Mode; identity = s.IsIdentity ? 1 : 0;
    }
    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (identity != 0 || pixel.W == 0) return pixel;
        float3 rgb = pixel.XYZ;
        if (mode == 0)
        {
            float3 lab = NeutralLab(rgb);
            float L = Hlsl.Saturate(.5f + gain * (lab.X - .5f) + offset);
            if (L == lab.X) return pixel;
            return new(MapLab(new(L, lab.Y, lab.Z), displayP3), pixel.W);
        }
        float Y = Hlsl.Dot(rgb, new float3(.2126f, .7152f, .0722f));
        float target = Hlsl.Saturate((.125f + gain * (Y - .125f)) * exposure);
        if (target == Y) return pixel;
        if (target <= 0) return new(0, 0, 0, pixel.W);
        if (target >= 1) return new(1, 1, 1, pixel.W);
        if (Y <= .00000001f) return new(target, target, target, pixel.W);
        float3 scaled = rgb * (target / Y);
        float3 gamutRgb = ToTarget(scaled, displayP3);
        float t = Hlsl.Min(Bound(gamutRgb.X, target), Hlsl.Min(Bound(gamutRgb.Y, target), Bound(gamutRgb.Z, target)));
        return new(Hlsl.Lerp(new float3(target, target, target), scaled, Hlsl.Saturate(t)), pixel.W);
    }
    private static float Bound(float channel, float Y) => channel > Y ? (1 - Y) / (channel - Y) : channel < Y ? Y / (Y - channel) : 1;
}
