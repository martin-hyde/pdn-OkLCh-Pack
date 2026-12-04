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
                if (changed != 0) throw new Exception("The automatic scRGB path failed the exact 8-bit identity requirement.");
            }
        }
    }
}
