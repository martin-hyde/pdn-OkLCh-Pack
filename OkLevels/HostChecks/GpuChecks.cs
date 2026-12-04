using PerceptualColor;
using OkLevels.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace OkLevels;

internal static class GpuChecks
{
    internal static unsafe void Run()
    {
        const int width = 4096;
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var target = imaging.CreateBitmap<ColorPbgra32>(width, 1);
        var properties = DeviceContextProperties.Default;
        using var dc = factory.CreateBitmapDeviceContext(target, properties);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        Guid id = LevelsGpu.Register(dc);
        using var effect = dc.CreateEffect(id);
        var random = new Random(12345);
        var pixels = new ColorPbgra32[width];
        for (int i = 0; i < width; i++)
        {
            byte r = (byte)random.Next(256), g = (byte)random.Next(256), b = (byte)random.Next(256);
            byte alpha = i < 512 ? (byte)255 : (byte)(i % 256);
            if (i < 256) r = g = b = (byte)i;
            if (i >= 256 && i < 512) { r = (byte)((i & 1) * 255); g = (byte)(((i >> 1) & 1) * 255); b = (byte)(((i >> 2) & 1) * 255); }
            pixels[i] = new ColorBgra32(b, g, r, alpha).ToPremultiplied();
        }
        int comparisons = 0, maxError = 0;
        fixed (ColorPbgra32* p = pixels)
        {
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPbgra32>(p, width, 1, width * 4));
            using var gpuInput = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, gpuInput);
            using var linear = new SrgbToLinearEffect(dc, straight);
            linear.Properties.AlphaMode.SetValue(SrgbToLinearAlphaMode.Straight);
            using var encoded = new LinearToSrgbEffect(dc, effect);
            encoded.Properties.AlphaMode.SetValue(LinearToSrgbAlphaMode.Straight);
            using var premultiplied = new PremultiplyEffect(dc, encoded);
            effect.SetInput(0, linear);
            var cases = new List<LevelsSettings>();
            foreach (var mode in Enum.GetValues<ColorMode>())
            foreach (double gamma in new[] { .1, .6, 1d, 2, 10 })
            {
                cases.Add(new() { Mode = mode, Gamma = gamma });
                cases.Add(new() { Mode = mode, Gamma = gamma, InputBlack = .12, InputWhite = .88,
                    ShadowSoftness = .8, HighlightSoftness = .6, OutputBlack = .02, OutputWhite = .97 });
                cases.Add(new() { Mode = mode, SplitGamma = true, ShadowGamma = gamma, HighlightGamma = 1 / gamma, Midpoint = .35 });
            }
            foreach (var chroma in Enum.GetValues<ChromaMode>()) cases.Add(new() { Chroma = chroma, Gamma = 1.7 });
            cases.Add(new() { Mode = ColorMode.Rgb, Gamma = 2, Red = false, Blue = false });
            cases.Add(new() { Mode = ColorMode.Oklab, OutputBlack = .4, OutputWhite = .4 });
            foreach (var settings in cases)
            {
                LevelsGpu.SetSettings(effect, settings);
                dc.BeginDraw(); dc.Clear(null); dc.DrawImage(premultiplied); dc.EndDraw();
                var output = new ColorPbgra32[width];
                fixed (ColorPbgra32* q = output) target.CopyPixels(new RegionPtr<ColorPbgra32>(q, width, 1, width * 4));
                for (int i = 0; i < width; i++)
                {
                    var source = pixels[i];
                    double alpha = source.A / 255d;
                    if (output[i].A != source.A) throw new Exception($"GPU alpha changed at pixel {i}");
                    if (alpha == 0) continue;
                    var reference = ColorMath.Transform(source.R / (double)source.A, source.G / (double)source.A, source.B / (double)source.A, settings);
                    int error = Math.Max(Math.Abs(output[i].R - ColorConversion.Byte(reference.X * alpha)),
                        Math.Max(Math.Abs(output[i].G - ColorConversion.Byte(reference.Y * alpha)), Math.Abs(output[i].B - ColorConversion.Byte(reference.Z * alpha))));
                    maxError = Math.Max(maxError, error); comparisons++;
                    if (error > 1) throw new Exception($"GPU/reference error {error} in {settings.Mode}/{settings.Chroma}, pixel {i}, gamma {settings.Gamma}, split {settings.SplitGamma} ({settings.ShadowGamma}/{settings.HighlightGamma}); source {source}, result {output[i]}, reference {reference}");
                }
            }
        }
        Console.WriteLine($"PASS: {comparisons:N0} Direct2D shader/reference pixel comparisons; max error {maxError}/255; all alpha values preserved. Offscreen target uses WARP.");
    }
}
