using static PerceptualColor.ShaderColor;
using ComputeSharp;
using ComputeSharp.D2D1;
using OkLevels.Core;

namespace OkLevels;

[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct LevelsShader : ID2D1PixelShader
{
    private readonly float4 endpoints;
    private readonly float4 gammas;
    private readonly float2 softness;
    private readonly int mode;
    private readonly int chroma;
    private readonly int split;
    private readonly int3 channels;

    private readonly int displayP3;
    public LevelsShader(LevelsSettings s, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        endpoints = new((float)s.InputBlack, (float)s.InputWhite, (float)s.OutputBlack, (float)s.OutputWhite);
        gammas = new((float)s.Gamma, (float)s.ShadowGamma, (float)s.HighlightGamma, (float)s.Midpoint);
        softness = new((float)s.ShadowSoftness * .5f, (float)s.HighlightSoftness * .5f);
        mode = (int)s.Mode; chroma = (int)s.Chroma; split = s.SplitGamma ? 1 : 0;
        channels = new(s.Red ? 1 : 0, s.Green ? 1 : 0, s.Blue ? 1 : 0);
    }

    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (pixel.W == 0) return pixel;
        float3 rgb = pixel.XYZ;
        if (mode != 0)
        {
            float3 working = mode == 1 ? new float3(Encode(rgb.X), Encode(rgb.Y), Encode(rgb.Z)) : rgb;
            float3 mapped = new(Tone(working.X), Tone(working.Y), Tone(working.Z));
            if (mode == 1) mapped = new(Decode(mapped.X), Decode(mapped.Y), Decode(mapped.Z));
            return new(channels.X != 0 ? mapped.X : rgb.X, channels.Y != 0 ? mapped.Y : rgb.Y,
                channels.Z != 0 ? mapped.Z : rgb.Z, pixel.W);
        }
        if (rgb.X == rgb.Y && rgb.Y == rgb.Z)
        {
            float lightness = Tone(CubeRoot(rgb.X));
            float neutral = lightness * lightness * lightness;
            return new(neutral, neutral, neutral, pixel.W);
        }
        float3 lab = NeutralLab(rgb);
        float L = Tone(lab.X);
        if (L <= 0) return new(0, 0, 0, pixel.W);
        if (L >= 1) return new(1, 1, 1, pixel.W);
        float C = Hlsl.Length(lab.YZ);
        if (C < .000001f || (rgb.X == rgb.Y && rgb.Y == rgb.Z))
        {
            float neutral = L * L * L;
            return new(neutral, neutral, neutral, pixel.W);
        }
        float2 direction = lab.YZ / C;
        float desired = C;
        if (chroma == 1) desired = lab.X <= .000001f ? 0 : C * L / lab.X;
        if (chroma >= 2)
        {
            float oldMax = MaxChroma(lab.X, direction, displayP3);
            float relative = oldMax <= .000001f ? 0 : C * MaxChroma(L, direction, displayP3) / oldMax;
            desired = chroma == 3 ? (C + relative) * .5f : relative;
        }
        float3 result = ToRgb(new(L, desired * direction.X, desired * direction.Y));
        if (!InGamut(ToTarget(result, displayP3)))
        {
            desired = Hlsl.Min(desired, MaxChroma(L, direction, displayP3));
            result = ToRgb(new(L, desired * direction.X, desired * direction.Y));
        }
        result = ClampToTarget(result, displayP3); // Only floating-point residue remains after chroma reduction.
        return new(result, pixel.W);
    }

    private float Tone(float x)
    {
        float n = (x - endpoints.X) / (endpoints.Y - endpoints.X);
        n = Hlsl.Saturate(Positive(n, softness.X) - Positive(n - 1, softness.Y));
        float m = split != 0 ? Split(n) : PowPositive(n, 1 / gammas.X);
        return endpoints.Z + m * (endpoints.W - endpoints.Z);
    }

    private static float Positive(float t, float s)
    {
        if (s == 0) return Hlsl.Max(t, 0);
        if (t <= -s) return 0;
        if (t >= s) return t;
        return (t + s) * (t + s) / (4 * s);
    }

    private float Split(float x)
    {
        float p = gammas.W, gs = gammas.Y, gh = gammas.Z;
        if (gs == 1 && gh == 1) return x;
        float w = Hlsl.Min(.04f, .2f * Hlsl.Min(p, 1 - p));
        float a = p - w, b = p + w;
        if (x <= a) return p * PowPositive(x / p, 1 / gs);
        if (x >= b) return 1 - (1 - p) * PowPositive((1 - x) / (1 - p), 1 / gh);
        float ya = p * PowPositive(a / p, 1 / gs);
        float yb = 1 - (1 - p) * PowPositive((1 - b) / (1 - p), 1 / gh);
        float left = (p - ya) / w, right = (yb - p) / w;
        float dl = Hlsl.Min(PowPositive(a / p, 1 / gs - 1) / gs, 1.5f * left);
        float dr = Hlsl.Min(PowPositive((1 - b) / (1 - p), 1 / gh - 1) / gh, 1.5f * right);
        float center = Hlsl.Min(2 / (gs + gh), 1.5f * Hlsl.Min(left, right));
        return x <= p ? Hermite((x - a) / w, ya, p, dl * w, center * w) :
            Hermite((x - p) / w, p, yb, center * w, dr * w);
    }

    private static float Hermite(float t, float a, float b, float da, float db) =>
        (2 * t * t * t - 3 * t * t + 1) * a + (t * t * t - 2 * t * t + t) * da +
        (-2 * t * t * t + 3 * t * t) * b + (t * t * t - t * t) * db;

}
