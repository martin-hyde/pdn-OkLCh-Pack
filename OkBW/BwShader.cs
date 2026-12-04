using ComputeSharp;
using ComputeSharp.D2D1;
using static PerceptualColor.ShaderColor;
using OkBW.Core;
namespace OkBW;
[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DOutputBuffer(D2D1BufferPrecision.Float32)]
[D2DGeneratedPixelShaderDescriptor]
internal readonly partial struct BwShader : ID2D1PixelShader
{
    private readonly float4 first, second;
    private readonly float offset, gain, chroma;
    private readonly int neutralTone;
    public BwShader(BwSettings settings)
    {
        var s = settings.Validated();
        first = new(s.Hues.Red / 100f, s.Hues.Orange / 100f, s.Hues.Yellow / 100f, s.Hues.Green / 100f);
        second = new(s.Hues.Cyan / 100f, s.Hues.Blue / 100f, s.Hues.Purple / 100f, s.Hues.Magenta / 100f);
        offset = s.Lightness / 100f; gain = (float)Math.Pow(2, 2 * s.Contrast / 100d); chroma = s.Chroma / 100f;
        neutralTone = s.Lightness == 0 && s.Contrast == 0 ? 1 : 0;
    }
    public float4 Execute()
    {
        float4 pixel = D2D.GetInput(0);
        if (pixel.W == 0) return pixel;
        bool neutral = pixel.X == pixel.Y && pixel.Y == pixel.Z;
        if (neutral && neutralTone != 0) return pixel;
        float3 lab = NeutralLab(pixel.XYZ);
        float C = Hlsl.Length(lab.YZ), delta = .25f * chroma * Hlsl.Saturate(C / .25f);
        if (C > .005f)
        {
            float hue = Hlsl.Atan2(lab.Z, lab.Y) * (180 / MathF.PI);
            hue -= 360 * Hlsl.Floor(hue / 360);
            if (hue < 25) hue += 360;
            int index = 0;
            for (int i = 1; i < 8; i++) if (hue >= Angle(i)) index = i;
            float t = Hlsl.Saturate((hue - Angle(index)) / (Angle(index + 1) - Angle(index)));
            t = t * t * (3 - 2 * t);
            float w = Hlsl.Lerp(Weight(index), Weight((index + 1) & 7), t);
            float gate = Hlsl.Saturate((C - .005f) / .075f);
            delta += .25f * w * gate * gate * (3 - 2 * gate);
        }
        float L = Hlsl.Saturate(.5f + gain * (lab.X + delta - .5f) + offset);
        float gray = L * L * L;
        return new(gray, gray, gray, pixel.W);
    }
    private float Weight(int index) => index < 4 ? first[index] : second[index - 4];
    private static float Angle(int i) => i == 0 ? 25 : i == 1 ? 55 : i == 2 ? 100 : i == 3 ? 145 : i == 4 ? 195 : i == 5 ? 255 : i == 6 ? 290 : i == 7 ? 335 : 385;
}
