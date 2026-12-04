using PerceptualColor;
using OkLevels.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace OkLevels;

internal sealed class ImageAnalysis
{
    public byte[] Pixels { get; }
    public byte[] Selection { get; }
    public int Width { get; }
    public int Height { get; }

    internal ImageAnalysis(byte[] pixels, byte[] selection, int width, int height)
    {
        Pixels = pixels; Selection = selection; Width = width; Height = height;
    }

    private float[]? floatPixels;
    public static ImageAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
    {
        var captured = FloatAnalysisCapture.Capture(environment, factory);
        return new([], captured.Selection, captured.Width, captured.Height) { floatPixels = captured.Pixels };
    }

    public Histogram Calculate(LevelsSettings settings, AutoOptions options, bool output, CancellationToken cancellation)
    {
        var result = new Histogram(settings.Mode);
        object sync = new();
        Parallel.For(0, Height, new ParallelOptions { CancellationToken = cancellation },
            () => new Histogram(settings.Mode), (y, _, local) =>
            {
                for (int x = 0; x < Width; x++)
                {
                    if ((x & 255) == 0) cancellation.ThrowIfCancellationRequested();
                    int pixel = y * Width + x, index = pixel * 4;
                    double weight = options.RespectSelection ? Selection[pixel] / 255d : 1;
                    double alpha = floatPixels is null ? Pixels[index + 3] / 255d : floatPixels[index + 3];
                    if (weight == 0 || (options.IgnoreTransparent && alpha == 0)) continue;
                    double r = floatPixels is null ? Pixels[index + 2] / 255d : ColorConversion.Encode(floatPixels[index]);
                    double g = floatPixels is null ? Pixels[index + 1] / 255d : ColorConversion.Encode(floatPixels[index + 1]);
                    double b = floatPixels is null ? Pixels[index] / 255d : ColorConversion.Encode(floatPixels[index + 2]);
                    if (output && alpha != 0)
                    {
                        var mapped = ColorMath.Transform(r, g, b, settings);
                        // Preserve legacy byte fixtures; live analysis follows the float GPU pipeline.
                        if (floatPixels is null)
                        { r = ColorConversion.Byte(mapped.X) / 255d; g = ColorConversion.Byte(mapped.Y) / 255d; b = ColorConversion.Byte(mapped.Z) / 255d; }
                        else { r = mapped.X; g = mapped.Y; b = mapped.Z; }
                    }
                    local.Add(r, g, b, weight);
                }
                return local;
            }, local => { lock (sync) result.Merge(local); });
        return result;
    }
}
