using ComputeSharp;

namespace PerceptualColor;

public enum ReplacementMode { RelativeShift, ExactColor, PreserveLightness }

public enum MatchMode { Perceptual, Hue, Chroma, Lightness, Custom }

public readonly record struct MatchSettings(
    MatchMode Mode = MatchMode.Perceptual, float Tolerance = .05f, float Softness = .03f,
    float Strength = 1, bool Invert = false, float LightnessWeight = 1, float ChromaWeight = 1, float HueWeight = 1)
{
    public MatchSettings() : this(MatchMode.Perceptual) { }
}

// The shared GPU mask consumes straight linear sRGB and returns effect coverage.
internal static class ColorMatchShader
{
    internal const float NeutralChroma = .005f;
    internal const float ReliableChroma = .025f;
    private const int PerceptualMode = (int)MatchMode.Perceptual;
    private const int HueMode = (int)MatchMode.Hue;
    private const int ChromaMode = (int)MatchMode.Chroma;
    private const int LightnessMode = (int)MatchMode.Lightness;
    // Allow for small CPU/GPU conversion differences at the exact-target boundary.
    private const float DistanceEpsilon = .000001f;

    internal static Triple DecodeRgb(int rgb)
    {
        var linear = ColorConversion.Linear;
        return new(linear[(rgb >> 16) & 255], linear[(rgb >> 8) & 255], linear[rgb & 255]);
    }

    internal static Triple TargetLab(Triple linear) => linear.X == linear.Y && linear.Y == linear.Z
        ? new(Math.Cbrt(linear.X), 0, 0)
        : ColorConversion.ToLab(linear.X, linear.Y, linear.Z);

    internal static string? Error(MatchSettings settings, Triple target)
    {
        if (settings.Mode == MatchMode.Hue && Math.Sqrt(target.Y * target.Y + target.Z * target.Z) < ReliableChroma)
            return "Choose a more colorful target or use Chroma or Perceptual mode.";
        if (settings.Mode == MatchMode.Custom && settings.LightnessWeight + settings.ChromaWeight + settings.HueWeight == 0)
            return "Set at least one custom weight above zero.";
        return null;
    }

    internal static float Amount(float3 lab, float3 target, float targetChroma, int mode,
        float3 weights, float tolerance, float softness, float strength, int invert)
    {
        float3 delta = lab - target;
        float distanceSquared = Hlsl.Dot(delta, delta);
        float confidence = 1;
        if (mode == LightnessMode)
        {
            distanceSquared = delta.X * delta.X;
        }
        else if (mode != PerceptualMode)
        {
            float chroma = Hlsl.Length(lab.YZ);
            float radial = chroma - targetChroma;
            if (mode == HueMode)
            {
                confidence = Smooth(Hlsl.Saturate((chroma - NeutralChroma) / (ReliableChroma - NeutralChroma)));
                if (confidence > 0)
                {
                    // The angle between the chromatic vectors is the shortest hue arc.
                    float dot = Hlsl.Dot(lab.YZ, target.YZ);
                    float cross = lab.Y * target.Z - lab.Z * target.Y;
                    float angle = Hlsl.Atan2(Hlsl.Abs(cross), dot) / 3.141592653589793f;
                    distanceSquared = angle * angle;
                }
            }
            else if (mode == ChromaMode)
            {
                distanceSquared = radial * radial;
            }
            else
            {
                float radialSquared = radial * radial;
                float angularSquared = Hlsl.Max(0, Hlsl.Dot(delta.YZ, delta.YZ) - radialSquared);
                distanceSquared = weights.X * delta.X * delta.X +
                    weights.Y * radialSquared + weights.Z * angularSquared;
            }
        }

        float outer = tolerance + softness;
        float inner = softness == 0 ? tolerance + DistanceEpsilon : Hlsl.Max(tolerance, DistanceEpsilon);
        float match = 1;
        if (distanceSquared > inner * inner)
        {
            match = 0;
            if (softness > 0 && distanceSquared < outer * outer)
                match = 1 - Smooth(Hlsl.Saturate((Hlsl.Sqrt(distanceSquared) - tolerance) / softness));
        }
        match *= confidence;
        return strength * (invert != 0 ? 1 - match : match);
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);
}
