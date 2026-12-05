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
        HostGpuChecks.Run(LightnessContrastGpu.Register, (effect, settings) => LightnessContrastGpu.SetSettings(effect, settings), cases);
    }
}
