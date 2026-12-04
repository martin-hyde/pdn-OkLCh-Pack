using System.Collections.Immutable;
using OkCurves.Core;
using PerceptualColor;
using PerceptualColor.Testing;
namespace OkCurves;
internal static class GpuChecks
{
    internal static void Run()
    {
        var cases = new List<CurvesSettings>();
        foreach (var map in Enum.GetValues<TransferMap>())
        foreach (var interpolation in Enum.GetValues<CurveInterpolation>())
        foreach (bool relative in new[] { false, true })
        {
            var curve = MapInfo.For(map).Periodic
                ? new Curve([new(0,.5),new(.25,.7),new(.6,.3),new(1,.5)],interpolation)
                : new Curve([new(0,0),new(.2,.1),new(.5,.8),new(1,1)],interpolation);
            cases.Add(new() { Map = map, First = curve, GamutRelative = relative });
            cases.Add(CurvesSettings.Identity(map));
        }
        cases.Add(new() { First = new([new(0,0),new(.5,.1),new(.5 + Curve.MinimumGap,.9),new(1,1)]) });
        cases.Add(new() { First = new(Enumerable.Range(0, 1025).Select(i =>
            new CurvePoint(i / 1024d, .5 + .45 * Math.Sin(i * Math.PI / 64))).ToImmutableArray()) });
        CurvesSettings? previous = null; CurvesKernel kernel = new(new());
        CurveTexture? texture = null;
        try
        {
            HostGpuChecks.Run(OkCurvesGpu.Register, (effect,s) =>
            {
                var next = new CurveTexture(s); next.Attach(effect); texture?.Dispose(); texture = next;
                OkCurvesGpu.SetSettings(effect,s);
            }, cases, (s,r,g,b) => { if (s != previous) { kernel = new(s); previous = s; } return kernel.Transform(r,g,b); });
        }
        finally { texture?.Dispose(); }
    }
}
