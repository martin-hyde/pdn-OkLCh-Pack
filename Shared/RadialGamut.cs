using ComputeSharp;
using static PerceptualColor.ShaderColor;

namespace PerceptualColor;

// At fixed Oklab lightness and hue, each linear RGB channel is a cubic in chroma.
// Expand that cubic once, rather than repeating the full inverse matrix in every
// bisection. Channel extrema still bracket the first exit, including blue reentry.
internal static class RadialGamut
{
    public static float Boundary(float L, float2 direction, float requested, int displayP3)
    {
        if (L <= 0 || L >= 1) return 0;
        float3 slopes = new(.3963377774f * direction.X + .2158037573f * direction.Y,
            -.1055613458f * direction.X - .0638541728f * direction.Y,
            -.0894841775f * direction.X - 1.2914855480f * direction.Y);
        float3 cubic = ToTarget(Mix(slopes * slopes * slopes), displayP3);
        float3 quadratic = 3 * L * ToTarget(Mix(slopes * slopes), displayP3);
        float3 linear = 3 * L * L * ToTarget(Mix(slopes), displayP3);
        float constant = L * L * L;
        float high = Hlsl.Min(.5f, requested);
        high = BoundAtExtrema(cubic.X, quadratic.X, linear.X, constant, high);
        high = BoundAtExtrema(cubic.Y, quadratic.Y, linear.Y, constant, high);
        high = BoundAtExtrema(cubic.Z, quadratic.Z, linear.Z, constant, high);
        // With no vibrance or relative preservation, only the requested chroma
        // matters. Skip the search when the entire segment remains in gamut.
        if (InGamut(Evaluate(cubic, quadratic, linear, constant, high))) return high;
        float low = 0;
        for (int i = 0; i < 20; i++)
        {
            float c = (low + high) * .5f;
            if (InGamut(Evaluate(cubic, quadratic, linear, constant, c))) low = c; else high = c;
        }
        return low;
    }

    private static float3 Mix(float3 value) => new(
        4.0767416621f * value.X - 3.3077115913f * value.Y + .2309699292f * value.Z,
        -1.2684380046f * value.X + 2.6097574011f * value.Y - .3413193965f * value.Z,
        -.0041960863f * value.X - .7034186147f * value.Y + 1.7076147010f * value.Z);

    private static float3 Evaluate(float3 a, float3 b, float3 c, float d, float x) => ((a * x + b) * x + c) * x + d;
    private static float Channel(float a, float b, float c, float d, float x) => ((a * x + b) * x + c) * x + d;
    private static float BoundAt(float a, float b, float c, float d, float candidate, float high)
    {
        if (candidate > 0 && candidate < high)
        {
            float value = Channel(a, b, c, d, candidate);
            if (value < 0 || value > 1) return candidate;
        }
        return high;
    }
    private static float BoundAtExtrema(float a, float b, float c, float d, float high)
    {
        float A = 3 * a, B = 2 * b;
        if (Hlsl.Abs(A) < .000000000001f)
            return Hlsl.Abs(B) < .000000000001f ? high : BoundAt(a, b, c, d, -c / B, high);
        float discriminant = B * B - 4 * A * c;
        if (discriminant < 0) return high;
        float q = -.5f * (B + (B >= 0 ? 1 : -1) * Hlsl.Sqrt(discriminant));
        high = BoundAt(a, b, c, d, q / A, high);
        return q == 0 ? high : BoundAt(a, b, c, d, c / q, high);
    }
}
