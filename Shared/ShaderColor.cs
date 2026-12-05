using ComputeSharp;

namespace PerceptualColor;

// Shared shader equivalents of ColorConversion; compiled directly into each effect.
internal static class ShaderColor
{
    public static float PowPositive(float value, float exponent) => Hlsl.Pow(Hlsl.Abs(value), exponent);
    public static float CubeRoot(float value) => Hlsl.Sign(value) * PowPositive(value, 1 / 3f);
    public static float Decode(float c) => c == 1 ? 1 : c <= .04045f ? c / 12.92f : PowPositive((c + .055f) / 1.055f, 2.4f);
    public static float Encode(float c) => c == 1 ? 1 : c <= .0031308f ? c * 12.92f : 1.055f * PowPositive(c, 1 / 2.4f) - .055f;

    public static float3 ToLab(float3 rgb)
    {
        float l = CubeRoot(Hlsl.Dot(rgb, new float3(.4122214708f, .5363325363f, .0514459929f)));
        float m = CubeRoot(Hlsl.Dot(rgb, new float3(.2119034982f, .6806995451f, .1073969566f)));
        float s = CubeRoot(Hlsl.Dot(rgb, new float3(.0883024619f, .2817188376f, .6299787005f)));
        return new(.2104542553f * l + .7936177850f * m - .0040720468f * s,
            1.9779984951f * l - 2.4285922050f * m + .4505937099f * s,
            .0259040371f * l + .7827717662f * m - .8086757660f * s);
    }

    public static float3 ToRgb(float3 lab)
    {
        float l = lab.X + .3963377774f * lab.Y + .2158037573f * lab.Z;
        float m = lab.X - .1055613458f * lab.Y - .0638541728f * lab.Z;
        float s = lab.X - .0894841775f * lab.Y - 1.2914855480f * lab.Z;
        l *= l * l; m *= m * m; s *= s * s;
        return new(4.0767416621f * l - 3.3077115913f * m + .2309699292f * s,
            -1.2684380046f * l + 2.6097574011f * m - .3413193965f * s,
            -.0041960863f * l - .7034186147f * m + 1.7076147010f * s);
    }

    public static float3 ToDisplayP3(float3 rgb) => new(
        (0.8224619687f * rgb.X) + (0.1775380313f * rgb.Y),
        (0.0331941989f * rgb.X) + (0.9668058011f * rgb.Y),
        (0.0170826307f * rgb.X) + (0.0723974407f * rgb.Y) + (0.9105199286f * rgb.Z));

    public static float3 FromDisplayP3(float3 rgb) => new(
        (1.2249401763f * rgb.X) + (-0.2249401763f * rgb.Y),
        (-0.0420569547f * rgb.X) + (1.0420569547f * rgb.Y),
        (-0.0196375546f * rgb.X) + (-0.0786360456f * rgb.Y) + (1.0982736002f * rgb.Z));

    public static float3 ToTarget(float3 rgb, int displayP3) => displayP3 != 0 ? ToDisplayP3(rgb) : rgb;

    public static float3 ClampToTarget(float3 rgb, int displayP3) => displayP3 != 0
        ? FromDisplayP3(Hlsl.Saturate(ToDisplayP3(rgb))) : Hlsl.Saturate(rgb);

    public static bool InGamut(float3 rgb) => rgb.X >= 0 && rgb.X <= 1 && rgb.Y >= 0 && rgb.Y <= 1 && rgb.Z >= 0 && rgb.Z <= 1;

    public static float3 NeutralLab(float3 rgb) => rgb.X == rgb.Y && rgb.Y == rgb.Z
        ? new float3(CubeRoot(rgb.X), 0, 0) : ToLab(rgb);

    public static float3 MapLab(float3 lab) => MapLab(lab, 0);

    public static float3 MapLab(float3 lab, int displayP3)
    {
        if (lab.X <= 0) return new(0, 0, 0);
        if (lab.X >= 1) return new(1, 1, 1);
        if (lab.Y == 0 && lab.Z == 0) return new(lab.X * lab.X * lab.X, lab.X * lab.X * lab.X, lab.X * lab.X * lab.X);
        float3 rgb = ToRgb(lab);
        if (!InGamut(ToTarget(rgb, displayP3)))
        {
            float c = Hlsl.Length(lab.YZ);
            if (c < .000000001f) return new(lab.X * lab.X * lab.X, lab.X * lab.X * lab.X, lab.X * lab.X * lab.X);
            float limit = Hlsl.Min(c, MaxChroma(lab.X, lab.YZ / c, displayP3));
            rgb = ToRgb(new(lab.X, lab.Y * limit / c, lab.Z * limit / c));
        }
        return ClampToTarget(rgb, displayP3);
    }

    public static float MaxChroma(float L, float2 direction, int displayP3) =>
        displayP3 != 0 ? RadialGamut.Boundary(L, direction, .5f, displayP3) : MaxSrgbChroma(L, direction);

    private static float MaxSrgbChroma(float L, float2 direction)
    {
        if (L <= 0 || L >= 1) return 0;
        float x = .3963377774f * direction.X + .2158037573f * direction.Y;
        float y = -.1055613458f * direction.X - .0638541728f * direction.Y;
        float z = -.0894841775f * direction.X - 1.2914855480f * direction.Y;
        float high = .5f;
        high = BoundAtExtrema(L, direction, new(x, y, z), new(4.0767416621f, -3.3077115913f, .2309699292f), high);
        high = BoundAtExtrema(L, direction, new(x, y, z), new(-1.2684380046f, 2.6097574011f, -.3413193965f), high);
        high = BoundAtExtrema(L, direction, new(x, y, z), new(-.0041960863f, -.7034186147f, 1.7076147010f), high);
        float low = 0;
        for (int i = 0; i < 20; i++)
        {
            float c = (low + high) * .5f;
            if (InGamut(ToRgb(new(L, c * direction.X, c * direction.Y)))) low = c; else high = c;
        }
        return low;
    }

    private static float BoundAtExtrema(float L, float2 direction, float3 slopes, float3 weights, float high)
    {
        float A = 3 * Hlsl.Dot(weights, slopes * slopes * slopes);
        float B = 6 * L * Hlsl.Dot(weights, slopes * slopes);
        float C = 3 * L * L * Hlsl.Dot(weights, slopes);
        if (Hlsl.Abs(A) < .000000000001f)
            return Hlsl.Abs(B) < .000000000001f ? high : BoundAt(L, direction, -C / B, high);
        float discriminant = B * B - 4 * A * C;
        if (discriminant < 0) return high;
        float q = -.5f * (B + (B >= 0 ? 1 : -1) * Hlsl.Sqrt(discriminant));
        high = BoundAt(L, direction, q / A, high);
        return q == 0 ? high : BoundAt(L, direction, C / q, high);
    }

    private static float BoundAt(float L, float2 direction, float candidate, float high) =>
        candidate > 0 && candidate < high && !InGamut(ToRgb(new(L, candidate * direction.X, candidate * direction.Y))) ? candidate : high;
}
