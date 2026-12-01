using System.Diagnostics;
using System.Text.Json;
using ChromaHue.Core;
using PaintDotNet;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace ChromaHue;

internal static class RenderBenchmark
{
    internal static unsafe void Run(string output)
    {
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        var results = new List<object>();
        foreach (var size in new[] { new SizeInt32(1920, 1080), new SizeInt32(3840, 2160) })
        {
            int width = size.Width, height = size.Height;
            var pixels = new ColorPbgra32[width * height];
            var random = new Random(9341);
            for (int i = 0; i < pixels.Length; i++)
            {
                // Mixed gradients, muted colors and saturated colors; every frame uses the same source.
                byte r = (byte)random.Next(256), g = (byte)random.Next(256), b = (byte)random.Next(256);
                if ((i & 3) != 0) { r = (byte)(r / 2 + 64); g = (byte)(g / 2 + 64); b = (byte)(b / 2 + 64); }
                pixels[i] = new ColorBgra32(b, g, r, 255).ToPremultiplied();
            }
            using var target = imaging.CreateBitmap<ColorPbgra32>(width, height);
            using var dc = factory.CreateBitmapDeviceContext(target, DeviceContextProperties.Default);
            dc.EffectBufferPrecision = BufferPrecision.Float32;
            using var effect = dc.CreateEffect(ChromaGpu.Register(dc));
            fixed (ColorPbgra32* p = pixels)
            {
                using var input = imaging.CreateBitmap(new RegionPtr<ColorPbgra32>(p, width, height, width * 4));
                using var bitmap = dc.CreateBitmap(input);
                using var straight = new UnPremultiplyEffect(dc, bitmap);
                using var premultiplied = new PremultiplyEffect(dc, effect);
                effect.SetInput(0, straight);
                foreach (var test in new (string Name, ChromaSettings Settings)[] {
                    ("hue", new() { HueDegrees = 30 }),
                    ("chroma", new() { Chroma = 1.2 }),
                    ("vibrance", new() { Vibrance = .5 }),
                    ("relative hue", new() { HueDegrees = 30, Preservation = ChromaPreservation.GamutRelative }) })
                {
                    var times = new List<double>();
                    for (int frame = 0; frame < 5; frame++)
                    {
                        // Invalidate the graph like slider movement; exclude startup/JIT and first two draws.
                        ChromaGpu.SetSettings(effect, test.Settings with { HueDegrees = test.Settings.HueDegrees + frame * .01 });
                        var watch = Stopwatch.StartNew();
                        dc.BeginDraw(); dc.Clear(null); dc.DrawImage(premultiplied); dc.EndDraw();
                        ColorPbgra32 readback;
                        target.CopyPixels(new RegionPtr<ColorPbgra32>(&readback, 1, 1, 4));
                        watch.Stop();
                        if (frame >= 2) times.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    times.Sort();
                    Console.WriteLine($"{width}x{height} {test.Name}: {times[1]:F2} ms median (offscreen WARP)");
                    results.Add(new { width, height, name = test.Name, medianMs = times[1], samplesMs = times });
                }
            }
        }
        File.WriteAllText(Path.Combine(output, "render-benchmark.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
    }
}
