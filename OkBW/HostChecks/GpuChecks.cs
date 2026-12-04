using OkBW.Core;
using PerceptualColor;
using PerceptualColor.Testing;
namespace OkBW;
internal static class GpuChecks
{
    internal static void Run()
    {
        var cases = new List<BwSettings>();
        foreach (var filter in Enum.GetValues<FilterPreset>())
        foreach (int value in new[] { -100, 0, 100 }) cases.Add(new BwSettings { Lightness = value / 2, Contrast = value, Chroma = value }.WithFilter(filter));
        for (int i = 0; i < 8; i++) foreach (int value in new[] { -100, 100 }) cases.Add(new BwSettings().WithHue(i, value));
        cases.Add(new());
        BwSettings? previous = null; BwKernel kernel = new(new());
        HostGpuChecks.Run(OkBWGpu.Register, OkBWGpu.SetSettings, cases, (s, r, g, b) =>
        {
            if (s != previous) { kernel = new(s); previous = s; }
            var rgb = new Triple(ColorConversion.Decode(r), ColorConversion.Decode(g), ColorConversion.Decode(b));
            var lab = r == g && g == b ? new Triple(Math.Cbrt(rgb.X), 0, 0) : ColorConversion.ToLab(rgb.X, rgb.Y, rgb.Z);
            double L = kernel.TargetLightness(lab), gray = ColorConversion.Encode(L * L * L);
            return new(gray, gray, gray);
        });
    }
}
