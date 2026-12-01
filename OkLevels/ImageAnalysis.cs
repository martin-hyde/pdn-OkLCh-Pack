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

    public static unsafe ImageAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
    {
        using var original = environment.GetSourceBitmapBgra32();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var converted = original.CreateColorTransformer(original.ColorContext ?? environment.Document.ColorContext, srgb);
        int width = original.Size.Width, height = original.Size.Height;
        byte[] pixels = new byte[checked(width * height * 4)];
        byte[] mask = new byte[checked(width * height)];
        fixed (byte* p = pixels) fixed (byte* m = mask)
        {
            converted.CopyPixels(new RegionPtr<ColorBgra32>((ColorBgra32*)p, width, height, width * 4));
            using var selection = environment.Selection.MaskBitmap;
            selection.CopyPixels(new RegionPtr<ColorAlpha8>((ColorAlpha8*)m, width, height, width));
        }
        return new(pixels, mask, width, height);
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
                    if (weight == 0 || (options.IgnoreTransparent && Pixels[index + 3] == 0)) continue;
                    double r = Pixels[index + 2] / 255d, g = Pixels[index + 1] / 255d, b = Pixels[index] / 255d;
                    if (output && Pixels[index + 3] != 0)
                    {
                        var mapped = ColorMath.Transform(r, g, b, settings);
                        // Histogram of final 8-bit colors, using the CPU reference for the shader.
                        r = ColorConversion.Byte(mapped.X) / 255d; g = ColorConversion.Byte(mapped.Y) / 255d; b = ColorConversion.Byte(mapped.Z) / 255d;
                    }
                    local.Add(r, g, b, weight);
                }
                return local;
            }, local => { lock (sync) result.Merge(local); });
        return result;
    }
}
