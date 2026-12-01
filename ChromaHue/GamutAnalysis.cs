using ChromaHue.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace ChromaHue;

internal readonly record struct GamutCount(long Eligible, long Reduced);

internal sealed class GamutAnalysis(byte[] pixels, byte[] selection, int width, int height)
{
    public static unsafe GamutAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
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
            using var selected = environment.Selection.MaskBitmap;
            selected.CopyPixels(new RegionPtr<ColorAlpha8>((ColorAlpha8*)m, width, height, width));
        }
        return new(pixels, mask, width, height);
    }

    public GamutCount Calculate(ChromaSettings settings, CancellationToken cancellation)
    {
        var kernel = new ChromaKernel(settings);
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
                    if (selection[pixel] == 0 || pixels[index + 3] == 0) continue;
                    e++;
                    kernel.Transform(pixels[index + 2] / 255d, pixels[index + 1] / 255d, pixels[index] / 255d, out bool clipped);
                    if (clipped) r++;
                }
                return new(e, r);
            }, local => { Interlocked.Add(ref eligible, local.Eligible); Interlocked.Add(ref reduced, local.Reduced); });
        return new(eligible, reduced);
    }
}
