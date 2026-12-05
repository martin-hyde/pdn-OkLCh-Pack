using OkBalance.Core;
using PerceptualColor;
using PerceptualColor.Testing;
namespace OkBalance;
internal static class GpuChecks
{
    internal static void Run()
    {
        var cases = new List<BalanceSettings> { new() };
        foreach (double overlap in new[] { 0d, .5, 1 })
        foreach (double strength in new[] { 0d, .5, 1 })
        foreach (double L in new[] { -.25, 0, .25 }) cases.Add(new()
        { Overlap = overlap, Strength = strength, Shadow = new(0, -.1, L), Midtone = new(-.08, .03, -L), Highlight = new(.06, .06, L) });
        HostGpuChecks.Run(OkBalanceGpu.Register, (effect, settings) => OkBalanceGpu.SetSettings(effect, settings), cases);
    }
}
