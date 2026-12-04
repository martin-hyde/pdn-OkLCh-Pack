using PerceptualColor;
using ChromaHue.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace ChromaHue;

internal static class GpuChecks
{
    internal static unsafe void Run()
    {
        const int width = 8192;
        int height = Environment.GetEnvironmentVariable("CHROMAHUE_DENSE_CHECK") == "1" ? 8 : 1;
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var target = imaging.CreateBitmap<ColorPbgra32>(width, height);
        var properties = DeviceContextProperties.Default;
        using var dc = factory.CreateBitmapDeviceContext(target, properties);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        Guid id = ChromaGpu.Register(dc);
        using var effect = dc.CreateEffect(id);
        var random = new Random(12345);
        var pixels = new ColorPbgra32[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            byte r = (byte)random.Next(256), g = (byte)random.Next(256), b = (byte)random.Next(256);
            byte alpha = i < 512 ? (byte)255 : (byte)(i % 256);
            if (i < 256) r = g = b = (byte)i;
            if (i >= 256 && i < 512) { r = (byte)((i & 1) * 255); g = (byte)(((i >> 1) & 1) * 255); b = (byte)(((i >> 2) & 1) * 255); }
            if (i >= 512 && i < 4608) { int n = i - 512; r = (byte)(n % 64); g = (byte)(n / 64); b = 255; alpha = 255; }
            if (i >= 8192 && i < 8192 + 32768)
            {
                int n = i - 8192;
                r = (byte)((n & 31) * 255 / 31); g = (byte)(((n >> 5) & 31) * 255 / 31);
                b = (byte)(((n >> 10) & 31) * 255 / 31); alpha = 255;
            }
            pixels[i] = new ColorBgra32(b, g, r, alpha).ToPremultiplied();
        }
        int comparisons = 0, maxError = 0;
        fixed (ColorPbgra32* p = pixels)
        {
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPbgra32>(p, width, height, width * 4));
            using var gpuInput = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, gpuInput);
            using var linear = new SrgbToLinearEffect(dc, straight);
            linear.Properties.AlphaMode.SetValue(SrgbToLinearAlphaMode.Straight);
            using var encoded = new LinearToSrgbEffect(dc, effect);
            encoded.Properties.AlphaMode.SetValue(LinearToSrgbAlphaMode.Straight);
            using var premultiplied = new PremultiplyEffect(dc, encoded);
            effect.SetInput(0, linear);
            var cases = new List<ChromaSettings>();
            foreach (var mode in Enum.GetValues<ChromaPreservation>())
            foreach (double hue in new[] { -180d, -65, 0, 42, 180 })
            foreach (double chroma in new[] { 0d, .5, 1, 2 })
            foreach (double vibrance in new[] { -1d, 0, 1 })
                cases.Add(new() { Preservation = mode, HueDegrees = hue, Chroma = chroma, Vibrance = vibrance });
            foreach (var mode in Enum.GetValues<ChromaPreservation>())
            foreach (double lightness in new[] { -1d, -.4, .3, .99, 1 })
                cases.Add(new() { Preservation = mode, HueDegrees = 73, Chroma = 1.7, Vibrance = .8, Lightness = lightness });
            if (height > 1)
            {
                foreach (double chroma in new[] { .1, .999, 1.001, 1.01 })
                    cases.Add(new() { Chroma = chroma });
                foreach (double hue in new[] { -.1, .1, 1, 90 }) cases.Add(new() { HueDegrees = hue });
                foreach (double lightness in new[] { -.8, -.1, .1, .8 }) cases.Add(new() { Lightness = lightness });
            }
            foreach (var settings in cases)
            {
                ChromaGpu.SetSettings(effect, settings);
                var kernel = new ChromaKernel(settings);
                dc.BeginDraw(); dc.Clear(null); dc.DrawImage(premultiplied); dc.EndDraw();
                var output = new ColorPbgra32[pixels.Length];
                fixed (ColorPbgra32* q = output) target.CopyPixels(new RegionPtr<ColorPbgra32>(q, width, height, width * 4));
                for (int i = 0; i < pixels.Length; i++)
                {
                    var source = pixels[i];
                    double alpha = source.A / 255d;
                    if (output[i].A != source.A) throw new Exception($"GPU alpha changed at pixel {i}");
                    if (alpha == 0) continue;
                    var reference = kernel.Transform(source.R / (double)source.A, source.G / (double)source.A, source.B / (double)source.A, out _);
                    int error = Math.Max(Math.Abs(output[i].R - ColorConversion.Byte(reference.X * alpha)),
                        Math.Max(Math.Abs(output[i].G - ColorConversion.Byte(reference.Y * alpha)), Math.Abs(output[i].B - ColorConversion.Byte(reference.Z * alpha))));
                    maxError = Math.Max(maxError, error); comparisons++;
                    if (error > 1) throw new Exception($"GPU/reference error {error} in {settings}, pixel {i}; source {source}, result {output[i]}, reference {reference}");
                }
            }
        }
        Console.WriteLine($"PASS: {comparisons:N0} Direct2D shader/reference pixel comparisons; max error {maxError}/255; all alpha values preserved. Offscreen target uses WARP.");
    }
}
