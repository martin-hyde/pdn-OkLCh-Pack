using System.Diagnostics;
using OkBalance.Core;
using PaintDotNet;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace OkBalance;

internal static partial class HostChecks
{
    private static unsafe void CheckRenderPerformance()
    {
        const int width = 1024, height = 1024;
        byte[] input = new byte[width * height * 4], output = new byte[input.Length];
        new Random(2893).NextBytes(input);
        for (int i = 3; i < input.Length; i += 4) input[i] = 255;
        using var source = new ArrayBitmapSource(input, width, height);
        using IImagingFactory factory = ImagingFactory.CreateRef();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        (string Name, BalanceSettings Settings)[] cases =
        [
            ("neutral", new()),
            ("lightness", new() { Shadow = new(0, 0, .05), Midtone = new(0, 0, .03), Highlight = new(0, 0, -.03) }),
            ("colour", new() { Shadow = new(0, -.045), Highlight = new(.01, .035) }),
            ("strong colour", new() { Shadow = new(.1, .1), Midtone = new(-.1, -.1), Highlight = new(.1, -.1) })
        ];
        fixed (byte* pointer = output)
        {
            var destination = new RegionPtr<ColorBgra32>((ColorBgra32*)pointer, width, height, width * 4);
            foreach (var item in cases)
            {
                var kernel = new BalanceKernel(item.Settings);
                TileRenderer.Render(source, srgb, srgb, new(0, 0, width, height), destination, kernel, CancellationToken.None);
                var times = new double[3];
                for (int repeat = 0; repeat < times.Length; repeat++)
                {
                    var watch = Stopwatch.StartNew();
                    TileRenderer.Render(source, srgb, srgb, new(0, 0, width, height), destination, kernel, CancellationToken.None);
                    times[repeat] = watch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(times); Console.WriteLine($"1024x1024 sRGB {item.Name}, single tile/thread: {times[1]:F1} ms median of 3.");
            }
        }
    }
}
