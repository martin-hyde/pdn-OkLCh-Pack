using LightnessContrast.Core;
using PerceptualColor;
using PerceptualColor.Testing;
namespace LightnessContrast;
internal static class GpuChecks
{
    internal static void Run()
    {
        var cases = new List<ToneSettings>();
        foreach (var mode in Enum.GetValues<ToneMode>())
        foreach (int contrast in new[] { -100, 0, 30, 100 })
        foreach (int lightness in new[] { -100, 0, 25, 100 })
        foreach (double exposure in new[] { -4d, 0, 1.3, 4 })
            cases.Add(new() { Mode = mode, Contrast = contrast, Lightness = lightness, Exposure = exposure });
        ToneSettings? previous = null; ToneKernel kernel = new(new());
        HostGpuChecks.Run(LightnessContrastGpu.Register, LightnessContrastGpu.SetSettings, cases, (s, r, g, b) =>
        {
            if (s != previous) { kernel = new(s); previous = s; }
            var rgb = kernel.TransformLinear(new(ColorConversion.Decode(r), ColorConversion.Decode(g), ColorConversion.Decode(b)));
            return new(ColorConversion.Encode(rgb.X), ColorConversion.Encode(rgb.Y), ColorConversion.Encode(rgb.Z));
        });
    }
}
