using PerceptualColor;
using ComputeSharp;
using ComputeSharp.D2D1;
using static PerceptualColor.ShaderColor;
using OkCurves.Core;
namespace OkCurves;
[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct CurvesShader : ID2D1PixelShader
{
    [D2DResourceTextureIndex(1)] private readonly D2D1ResourceTexture1D<float4> curves;
    private readonly int firstCount, secondCount, secondOffset, map, relative, identity;
    private readonly int displayP3;
    public CurvesShader(CurvesSettings settings, int displayP3 = 0)
    {
        this.displayP3 = displayP3;
        curves = default; firstCount = settings.First.Points.Length - 1; secondCount = settings.Second.Points.Length - 1;
        secondOffset = firstCount * 2; map = (int)settings.Map; relative = settings.GamutRelative ? 1 : 0; identity = settings.IsIdentity ? 1 : 0;
    }
    private float Evaluate(float value, int offset, int count, bool periodic)
    {
        float x = periodic ? value - Hlsl.Floor(value) : Hlsl.Saturate(value);
        int low = 0, high = count;
        for (int i = 0; i < 11; i++)
        {
            if (high - low > 1)
            {
                int mid = (low + high) >> 1;
                if (curves[offset + mid * 2].X <= x) low = mid; else high = mid;
            }
        }
        float4 a = curves[offset + low * 2], b = curves[offset + low * 2 + 1];
        float t = Hlsl.Saturate((x - a.X) * a.Y);
        return Hlsl.Saturate(((a.Z * t + a.W) * t + b.X) * t + b.Y);
    }
    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (identity != 0 || pixel.W == 0) return pixel;
        float3 lab = NeutralLab(pixel.XYZ);
        float L = lab.X, C = Hlsl.Length(lab.YZ);
        float h = C < .000000000001f ? 0 : Hlsl.Atan2(lab.Z, lab.Y) * (180 / MathF.PI);
        h -= 360 * Hlsl.Floor(h / 360);
        float targetL = L, targetC = C, targetH = h;
        float gate = Hlsl.Saturate((C - .001f) / .019f); gate = gate * gate * (3 - 2 * gate);
        if (map == 0) targetL = Evaluate(L, 0, firstCount, false);
        else if (map == 1) targetC = .4f * Evaluate(C / .4f, 0, firstCount, false);
        else if (map == 2)
        {
            float a = .8f * Evaluate((lab.Y + .4f) / .8f, 0, firstCount, false) - .4f;
            float b = .8f * Evaluate((lab.Z + .4f) / .8f, secondOffset, secondCount, false) - .4f;
            targetC = Hlsl.Length(new float2(a, b)); targetH = targetC < .000000000001f ? 0 : Hlsl.Atan2(b, a) * (180 / MathF.PI);
        }
        else if (map == 3) targetH += (Evaluate(h / 360, 0, firstCount, true) * 360 - 180) * gate;
        else if (map == 4) targetC *= 1 + (Evaluate(h / 360, 0, firstCount, true) * 2 - 1) * gate;
        else if (map == 5) targetL += (Evaluate(h / 360, 0, firstCount, true) - .5f) * gate;
        else if (map == 6) targetC *= Evaluate(L, 0, firstCount, false) * 2;
        else if (map == 7) targetH += Evaluate(L, 0, firstCount, false) * 360 - 180;
        else if (map == 8) targetL += Evaluate(C / .4f, 0, firstCount, false) - .5f;
        else targetH += Evaluate(C / .4f, 0, firstCount, false) * 360 - 180;
        targetL = Hlsl.Saturate(targetL); targetC = Hlsl.Max(0, targetC);
        if (targetC < .000000000001f)
        {
            float gray = targetL * targetL * targetL;
            return new(gray, gray, gray, pixel.W);
        }
        targetH -= 360 * Hlsl.Floor(targetH / 360);
        float2 direction = new(Hlsl.Cos(targetH * (MathF.PI / 180)), Hlsl.Sin(targetH * (MathF.PI / 180)));
        // Preserve the source direction when hue is unchanged. An atan2/trig
        // round trip can cross the narrow radial reentry region near blue.
        if (map != 2 && map != 3 && map != 7 && map != 9 && C > .000000000001f) direction = lab.YZ / C;
        if (relative != 0 && map != 1 && map != 2 && map != 4 && map != 6 && C > .000000000001f)
        {
            float oldMax = RadialGamut.Boundary(L, lab.YZ / C, .5f, displayP3);
            targetC = oldMax > .000001f ? C * RadialGamut.Boundary(targetL, direction, .5f, displayP3) / oldMax : 0;
        }
        float3 result = ToRgb(new(targetL, targetC * direction.X, targetC * direction.Y));
        float3 targetRgb = ToTarget(result, displayP3);
        bool residueOnly = targetRgb.X >= -.000002f && targetRgb.Y >= -.000002f && targetRgb.Z >= -.000002f &&
            targetRgb.X <= 1.000002f && targetRgb.Y <= 1.000002f && targetRgb.Z <= 1.000002f;
        if (!residueOnly)
        {
            targetC = RadialGamut.Boundary(targetL, direction, targetC, displayP3);
            result = ToRgb(new(targetL, targetC * direction.X, targetC * direction.Y));
        }
        return new(ClampToTarget(result, displayP3), pixel.W);
    }
}
