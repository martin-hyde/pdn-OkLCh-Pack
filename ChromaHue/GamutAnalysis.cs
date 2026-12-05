using PerceptualColor;
using ChromaHue.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace ChromaHue;

internal readonly record struct GamutCount(long Eligible, long Reduced);

internal sealed class GamutAnalysis(byte[] pixels, byte[] selection, int width, int height)
{
    private bool displayP3;
    public bool Sampled { get; private init; }
    private float[]? floatPixels;
    public static GamutAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
    {
        var captured = FloatAnalysisCapture.Capture(environment, factory);
        return new([], captured.Selection, captured.Width, captured.Height) { floatPixels = captured.Pixels, Sampled = captured.Sampled, displayP3 = LinearGpuPipeline.UsesDisplayP3(environment, factory) };
    }

    public GamutCount Calculate(ChromaSettings settings, CancellationToken cancellation)
    {
        var kernel = new ChromaKernel(settings, displayP3);
        long eligible = 0, reduced = 0;
        Parallel.For(0, height, new ParallelOptions { CancellationToken = cancellation },
            () => new GamutCount(), (y, _, local) =>
            {
                long e = local.Eligible, r = local.Reduced;
                for (int x = 0; x < width; x++)
                {
                    if ((x & 255) == 0) cancellation.ThrowIfCancellationRequested();
                    int pixel = y * width + x, index = pixel * 4;
                    // Each pixel with nonzero selection coverage counts once, regardless of alpha magnitude.
                    if (selection[pixel] == 0 || (floatPixels is null ? pixels[index + 3] == 0 : floatPixels[index + 3] == 0)) continue;
                    e++;
                    if (floatPixels is not null)
                    {
                        var lab = ColorConversion.ToLab(floatPixels[index], floatPixels[index + 1], floatPixels[index + 2]);
                        if (kernel.MapLab(lab).GamutReduced) r++;
                        continue;
                    }
                    double red = pixels[index + 2] / 255d;
                    double green = pixels[index + 1] / 255d;
                    double blue = pixels[index] / 255d;
                    kernel.Transform(red, green, blue, out bool clipped);
                    if (clipped) r++;
                }
                return new(e, r);
            }, local => { Interlocked.Add(ref eligible, local.Eligible); Interlocked.Add(ref reduced, local.Reduced); });
        return new(eligible, reduced);
    }
}
