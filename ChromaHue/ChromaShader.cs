using PerceptualColor;
using ComputeSharp;
using ComputeSharp.D2D1;
using ChromaHue.Core;
using static PerceptualColor.ShaderColor;

namespace ChromaHue;

[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct ChromaShader : ID2D1PixelShader
{
    private readonly float4 adjustments; // cos, sin, chroma multiplier, lightness offset
    private readonly float vibrance;
    private readonly int relative;
    private readonly int moved;
    private readonly int identity;

    private readonly int displayP3;
    public ChromaShader(ChromaSettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        var s = settings.Validated();
        double angle = s.HueDegrees * Math.PI / 180;
        adjustments = new((float)Math.Cos(angle), (float)Math.Sin(angle), (float)s.Chroma, (float)s.Lightness);
        vibrance = (float)s.Vibrance;
        relative = s.Preservation == ChromaPreservation.GamutRelative ? 1 : 0;
        moved = s.HueDegrees != 0 || s.Lightness != 0 ? 1 : 0;
        identity = s.IsIdentity ? 1 : 0;
    }

    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (pixel.W == 0 || identity != 0) return pixel;
        float3 rgb = pixel.XYZ;
        if (rgb.X == rgb.Y && rgb.Y == rgb.Z)
        {
            float lightness = Hlsl.Saturate(CubeRoot(rgb.X) + adjustments.W);
            float gray = lightness * lightness * lightness;
            return new(gray, gray, gray, pixel.W);
        }
        float3 lab = ToLab(rgb);
        float L = Hlsl.Saturate(lab.X + adjustments.W);
        if (L <= 0) return new(0, 0, 0, pixel.W);
        if (L >= 1) return new(1, 1, 1, pixel.W);
        float C = Hlsl.Length(lab.YZ);
        if (C <= .000001f || adjustments.Z == 0)
        {
            float gray = L * L * L;
            return new(gray, gray, gray, pixel.W);
        }
        float2 direction = new((lab.Y * adjustments.X - lab.Z * adjustments.Y) / C,
            (lab.Y * adjustments.Y + lab.Z * adjustments.X) / C);
        float scaled = C * adjustments.Z;
        bool needsBoundary = vibrance != 0 || (relative != 0 && moved != 0);
        float limit = RadialGamut.Boundary(L, direction, needsBoundary ? .5f : scaled, displayP3);
        if (relative != 0 && moved != 0)
        {
            float sourceLimit = RadialGamut.Boundary(lab.X, lab.YZ / C, .5f, displayP3);
            scaled = (sourceLimit <= .000000001f ? 0 : Hlsl.Saturate(C / sourceLimit)) * limit * adjustments.Z;
        }
        float q = limit <= .000000001f ? 1 : Hlsl.Saturate(scaled / limit);
        float desired = scaled * (1 + vibrance * (1 - q));
        float output = Hlsl.Min(desired, limit);
        float3 result = ToRgb(new(L, output * direction.X, output * direction.Y));
        // The boundary is verified directly; saturation removes only numerical residue.
        result = ClampToTarget(result, displayP3);
        return new(result, pixel.W);
    }
}
