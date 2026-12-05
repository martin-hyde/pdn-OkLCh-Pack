using PerceptualColor;
using OkCurves.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;

namespace OkCurves;

internal sealed record ImageAnalysis(byte[] Pixels, byte[] Selection)
{
    private bool displayP3;
    internal bool Sampled { get; private init; }
    private float[]? floatPixels;
    internal static ImageAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
    {
        var captured = FloatAnalysisCapture.Capture(environment, factory);
        return new([], captured.Selection) { floatPixels = captured.Pixels, Sampled = captured.Sampled, displayP3 = LinearGpuPipeline.UsesDisplayP3(environment, factory) };
    }
    internal InputHistogram Calculate(CancellationToken cancellation) => floatPixels is null ? InputHistogram.Calculate(Pixels, Selection, cancellation) :
        InputHistogram.CalculateLinear(floatPixels, Selection, cancellation);
    internal InputHistogram CalculateResult(CurvesSettings settings, CancellationToken cancellation) =>
        floatPixels is null ? InputHistogram.Calculate(Pixels, Selection, cancellation, new CurvesKernel(settings)) :
        InputHistogram.CalculateLinear(floatPixels, Selection, cancellation, new CurvesKernel(settings, displayP3));
}
