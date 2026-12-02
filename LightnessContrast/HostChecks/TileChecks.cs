using PerceptualColor;
using LightnessContrast.Core;
using PaintDotNet;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
namespace LightnessContrast;
internal static partial class HostChecks
{
    private static unsafe void CheckTiles()
    {
        const int width = 19, height = 73;
        byte[] pixels = new byte[width * height * 4]; new Random(923).NextBytes(pixels);
        for (int i = 0; i < pixels.Length; i += 28) pixels[i + 3] = 0;
        byte[] original = (byte[])pixels.Clone();
        using IImagingFactory factory = ImagingFactory.CreateRef();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var p3 = factory.CreateColorContext(KnownColorSpace.DisplayP3);
        using var source = new ArrayBitmapSource(pixels, width, height);
        foreach (ToneMode mode in Enum.GetValues<ToneMode>())
        foreach (bool identity in new[] { false, true })
        foreach (var bounds in new[] { new RectInt32(0, 0, width, height), new RectInt32(3, 2, 7, 65), new RectInt32(18, 72, 1, 1) })
        {
            var kernel = new ToneKernel(identity ? new() : new() { Mode = mode, Lightness = 10, Exposure = .7, Contrast = 35 });
            int stride = bounds.Width * 4 + 12;
            byte[] output = Enumerable.Repeat((byte)0xCD, 16 + stride * bounds.Height + 16).ToArray();
            byte[] expected = (byte[])output.Clone();
            for (int y = 0; y < bounds.Height; y++) for (int x = 0; x < bounds.Width; x++)
                kernel.TransformPixel(pixels.AsSpan(((bounds.Top + y) * width + bounds.Left + x) * 4, 4), expected.AsSpan(16 + y * stride + x * 4, 4));
            fixed (byte* pointer = output)
            {
                var region = new RegionPtr<ColorBgra32>((ColorBgra32*)(pointer + 16), bounds.Width, bounds.Height, stride);
                TileRenderer.Render(source, srgb, srgb, bounds, region, kernel, CancellationToken.None);
                Check(expected.SequenceEqual(output), "Tile output differs from reference or overwrote row padding.");
                Array.Fill(output, (byte)0xCD);
                using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); bool canceled = false;
                try { TileRenderer.Render(source, srgb, srgb, bounds, region, kernel, cancellation.Token); }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled && output.All(b => b == 0xCD), "Cancellation wrote output.");
            }
        }
        foreach (bool identity in new[] { false, true })
        {
            byte[] output = new byte[pixels.Length];
            var kernel = new ToneKernel(identity ? new() : new() { Mode = ToneMode.RelativeLuminance, Exposure = 1, Contrast = -20 });
            fixed (byte* p = output)
                TileRenderer.Render(source, p3, srgb, new(0, 0, width, height), new((ColorBgra32*)p, width, height, width * 4), kernel, CancellationToken.None);
            if (identity) Check(output.SequenceEqual(pixels), "Profile conversion changed identity output.");
            else
            {
                Check(!output.SequenceEqual(pixels), "Profile conversion lost adjustment.");
                for (int i = 0; i < output.Length; i += 4)
                {
                    Check(output[i + 3] == pixels[i + 3], "Profile conversion changed alpha.");
                    if (pixels[i + 3] == 0) Check(output.AsSpan(i, 4).SequenceEqual(pixels.AsSpan(i, 4)), "Profile conversion changed hidden RGB.");
                }
            }
        }
        Check(pixels.SequenceEqual(original) && !source.IsDisposed, "Rendering changed or disposed source pixels.");
    }

}
