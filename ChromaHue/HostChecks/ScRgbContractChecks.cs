using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using PerceptualColor;

namespace ChromaHue;

internal static class ScRgbContractChecks
{
    internal static unsafe void Run()
    {
        const int width = 4096;
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var target = imaging.CreateBitmap<ColorPbgra32>(width, 1);
        using var dc = factory.CreateBitmapDeviceContext(target, DeviceContextProperties.Default);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        using var linear = imaging.CreateColorContext(KnownColorSpace.ScRgb);
        using var linearGpu = dc.CreateColorContext(linear);
        var random = new Random(542);
        var pixels = new ColorPbgra32[width];
        for (int i = 0; i < width; i++)
        {
            byte r = (byte)random.Next(256), g = (byte)random.Next(256), b = (byte)random.Next(256);
            if (i < 256) r = g = b = (byte)i;
            pixels[i] = new ColorBgra32(b, g, r, (byte)(i < 512 ? 255 : i % 256)).ToPremultiplied();
        }
        pixels[256] = new ColorBgra32(0, 0, 255, 255).ToPremultiplied();
        fixed (ColorPbgra32* pointer = pixels)
        {
            using var bitmap = imaging.CreateBitmap(new RegionPtr<ColorPbgra32>(pointer, width, 1, width * 4));
            using var input = dc.CreateBitmap(bitmap);
            using var straight = new UnPremultiplyEffect(dc, input);
            foreach (var space in new[] { KnownColorSpace.Srgb, KnownColorSpace.DisplayP3, KnownColorSpace.ScRgb })
            {
                using var context = imaging.CreateColorContext(space);
                if (!LinearGpuPipeline.UsesAutomaticScRgb(PixelFormats.Bgra32, context, imaging))
                    throw new Exception("A supported 8-bit profile did not select automatic scRGB.");
                if (LinearGpuPipeline.UsesAutomaticScRgb(PixelFormats.Rgba128Float, context, imaging))
                    throw new Exception("Floating-point documents must retain the raw identity bypass.");
                using var gpuContext = dc.CreateColorContext(context);
                using var toLinear = new ColorManagementEffect(dc, straight, gpuContext, linearGpu, ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
                using var fromLinear = new ColorManagementEffect(dc, toLinear, linearGpu, gpuContext, ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
                toLinear.Properties.Precision.SetValue(BufferPrecision.Float32);
                fromLinear.Properties.Precision.SetValue(BufferPrecision.Float32);
                using var premultiplied = new PremultiplyEffect(dc, fromLinear);
                dc.BeginDraw(); dc.Clear(null); dc.DrawImage(premultiplied); dc.EndDraw();
                var output = new ColorPbgra32[width];
                fixed (ColorPbgra32* result = output) target.CopyPixels(new RegionPtr<ColorPbgra32>(result, width, 1, width * 4));
                int changed = 0, error = 0;
                for (int i = 0; i < width; i++)
                {
                    if (pixels[i] != output[i]) changed++;
                    error = Math.Max(error, Math.Max(Math.Abs(pixels[i].R - output[i].R), Math.Max(Math.Abs(pixels[i].G - output[i].G), Math.Abs(pixels[i].B - output[i].B))));
                    if (pixels[i].A != output[i].A) throw new Exception("Color conversion changed alpha.");
                }
                Console.WriteLine($"scRGB neutral round trip, {space}: {changed}/{width} changed pixels; maximum error {error}/255.");
                // The Direct2D ICC transform introduces a small blue residual on
                // saturated P3 red. The other samples must still round-trip exactly.
                if (changed != 0 && (space != KnownColorSpace.DisplayP3 || changed != 1 || pixels[256] == output[256] || error > 4))
                    throw new Exception("Unexpected color conversion round-trip error.");
                if (space != KnownColorSpace.DisplayP3) continue;

                using var shader = dc.CreateEffect(ChromaGpu.Register(dc));
                shader.SetInput(0, toLinear);
                using var adjusted = new ColorManagementEffect(dc, shader, linearGpu, gpuContext,
                    ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
                adjusted.Properties.Precision.SetValue(BufferPrecision.Float32);
                using var adjustedPremultiplied = new PremultiplyEffect(dc, adjusted);
                foreach (var preservation in new[] { Core.ChromaPreservation.Absolute, Core.ChromaPreservation.GamutRelative })
                {
                    var settings = new Core.ChromaSettings { Chroma = 1.15, HueDegrees = 5, Preservation = preservation };
                    ChromaGpu.SetSettings(shader, settings, 1);
                    dc.BeginDraw(); dc.Clear(null); dc.DrawImage(adjustedPremultiplied); dc.EndDraw();
                    fixed (ColorPbgra32* result = output) target.CopyPixels(new RegionPtr<ColorPbgra32>(result, width, 1, width * 4));

                    // Linear Display P3 red represented in extended linear sRGB.
                    var lab = ColorConversion.ToLab(1.2249401763, -.0420569547, -.0196375546);
                    var mapped = new Core.ChromaKernel(settings, displayP3: true).MapLab(lab).Lab;
                    var expected = ColorConversion.ToDisplayP3(ColorConversion.ToRgb(mapped.X, mapped.Y, mapped.Z));
                    byte Encode(double value) => ColorConversion.Byte(ColorConversion.Encode(Math.Clamp(value, 0, 1)));
                    var actual = output[256];
                    var srgbMapped = new Core.ChromaKernel(settings).MapLab(lab).Lab;
                    var srgbLimited = ColorConversion.ToDisplayP3(ColorConversion.ToRgb(srgbMapped.X, srgbMapped.Y, srgbMapped.Z));
                    // The ideal matrix reference and the host ICC transforms differ
                    // slightly near saturated primaries. Require both a close match
                    // and visibly more red than the old sRGB-limited output.
                    const int tolerance = 5;
                    if (Math.Abs(actual.R - Encode(expected.X)) > tolerance ||
                        Math.Abs(actual.G - Encode(expected.Y)) > tolerance ||
                        Math.Abs(actual.B - Encode(expected.Z)) > tolerance ||
                        actual.R < Encode(srgbLimited.X) + 10 || actual.A != 255)
                        throw new Exception($"Display P3 active {preservation} result {actual.R},{actual.G},{actual.B} differs from the CPU reference {Encode(expected.X)},{Encode(expected.Y)},{Encode(expected.Z)}.");
                    Console.WriteLine($"PASS: active Display P3 {preservation} maps P3 red within {tolerance}/255 of the ideal matrix reference and retains more red than the sRGB gamut limit.");
                }
            }
        }
    }
}
