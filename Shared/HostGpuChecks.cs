using PerceptualColor;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace PerceptualColor.Testing;

internal static class HostGpuChecks
{
    internal static unsafe void Run<T>(Func<PaintDotNet.Direct2D1.IDeviceContext, Guid> register,
        Action<IDeviceEffect, T> prepare, IEnumerable<T> cases, Func<T, double, double, double, Triple>? reference = null)
    {
        const int width = 4096;
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var target = imaging.CreateBitmap<ColorPbgra32>(width, 1);
        using var dc = factory.CreateBitmapDeviceContext(target, DeviceContextProperties.Default);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        using var effect = dc.CreateEffect(register(dc));
        var pixels = new ColorPbgra32[width]; var random = new Random(1875);
        for (int i = 0; i < width; i++)
        {
            byte r = (byte)random.Next(256), g = (byte)random.Next(256), b = (byte)random.Next(256);
            if (i < 256) r = g = b = (byte)i;
            if (i >= 256 && i < 512) { r = (byte)((i & 1) * 255); g = (byte)(((i >> 1) & 1) * 255); b = (byte)(((i >> 2) & 1) * 255); }
            pixels[i] = new ColorBgra32(b, g, r, (byte)(i < 512 ? 255 : i % 256)).ToPremultiplied();
        }
        int comparisons = 0, maxError = 0;
        fixed (ColorPbgra32* pointer = pixels)
        {
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPbgra32>(pointer, width, 1, width * 4));
            using var bitmap = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, bitmap);
            using var linear = new SrgbToLinearEffect(dc, straight);
            linear.Properties.AlphaMode.SetValue(SrgbToLinearAlphaMode.Straight);
            using var encoded = new LinearToSrgbEffect(dc, effect);
            encoded.Properties.AlphaMode.SetValue(LinearToSrgbAlphaMode.Straight);
            using var premultiplied = new PremultiplyEffect(dc, encoded);
            effect.SetInput(0, linear);
            foreach (var settings in cases)
            {
                prepare(effect, settings);
                dc.BeginDraw(); dc.Clear(null); dc.DrawImage(premultiplied); dc.EndDraw();
                var result = new ColorPbgra32[width];
                fixed (ColorPbgra32* output = result) target.CopyPixels(new RegionPtr<ColorPbgra32>(output, width, 1, width * 4));
                for (int i = 0; i < width; i++)
                {
                    var source = pixels[i];
                    if (result[i].A != source.A) throw new Exception("GPU changed alpha.");
                    if (reference is null) { comparisons++; continue; }
                    if (source.A == 0) continue;
                    var expected = reference(settings, source.R / (double)source.A, source.G / (double)source.A, source.B / (double)source.A);
                    if (expected.X == expected.Y && expected.Y == expected.Z && (result[i].R != result[i].G || result[i].G != result[i].B))
                        throw new Exception("GPU introduced a color cast into neutral output.");
                    double alpha = source.A / 255d;
                    int error = Math.Max(Math.Abs(result[i].R - ColorConversion.Byte(expected.X * alpha)),
                        Math.Max(Math.Abs(result[i].G - ColorConversion.Byte(expected.Y * alpha)), Math.Abs(result[i].B - ColorConversion.Byte(expected.Z * alpha))));
                    comparisons++; maxError = Math.Max(maxError, error);
                    if (error > 1) throw new Exception($"Linear GPU/reference mismatch: {error}/255 at pixel {i}, settings {settings}; source {source}, actual {result[i]}, expected {expected}.");
                }
            }
        }
        if (reference is null)
            Console.WriteLine($"PASS: {comparisons:N0} GPU pixels with exact alpha. WARP.");
        else
            Console.WriteLine($"PASS: {comparisons:N0} linear GPU/reference comparisons; maximum error {maxError}/255; exact alpha. WARP.");
        CheckExtended(register, prepare, cases);
    }

    internal static unsafe void CheckExtended<T>(Func<PaintDotNet.Direct2D1.IDeviceContext, Guid> register,
        Action<IDeviceEffect, T> prepare, IEnumerable<T> cases)
    {
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        var pixels = new ColorPrgba128Float[8];
        (float r, float g, float b)[] colors = [(-.1f,.3f,1.2f), (2,.5f,-.2f), (-.05f,-.05f,-.05f), (2,2,2), (0,0,0), (.125f,.125f,.125f), (.4f,.2f,.9f), (1,0,0)];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new ColorRgba128Float(colors[i].r, colors[i].g, colors[i].b, i % 2 == 0 ? 1 : .25f).ToPremultiplied();
        using var target = imaging.CreateBitmap<ColorPrgba128Float>(pixels.Length, 1);
        using var dc = factory.CreateBitmapDeviceContext(target, DeviceContextProperties.Default);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        using var effect = dc.CreateEffect(register(dc));
        fixed (ColorPrgba128Float* p = pixels)
        {
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPrgba128Float>(p, pixels.Length, 1, pixels.Length * 16));
            using var bitmap = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, bitmap);
            using var output = new PremultiplyEffect(dc, effect);
            effect.SetInput(0, straight);
            foreach (var settings in cases)
            {
                prepare(effect, settings);
                dc.BeginDraw(); dc.Clear(null); dc.DrawImage(output); dc.EndDraw();
                var result = new ColorPrgba128Float[pixels.Length];
                fixed (ColorPrgba128Float* q = result) target.CopyPixels(new RegionPtr<ColorPrgba128Float>(q, pixels.Length, 1, pixels.Length * 16));
                for (int i = 0; i < pixels.Length; i++)
                {
                    var value = result[i];
                    if (!float.IsFinite(value.R) || !float.IsFinite(value.G) || !float.IsFinite(value.B) || Math.Abs(value.A - pixels[i].A) > 1e-7)
                        throw new Exception("Extended scRGB produced nonfinite colors or changed alpha.");
                }
            }
        }
        Console.WriteLine("PASS: negative and above-one scRGB, float output, fractional alpha, and repeated parameter/resource updates.");
    }
}
