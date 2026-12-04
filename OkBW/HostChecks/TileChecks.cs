using OkBW.Core;
using PaintDotNet;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using PerceptualColor;

namespace OkBW;
internal static partial class HostChecks
{
    private static unsafe void CheckTiles()
    {
        const int width = 19, height = 73;
        byte[] pixels = new byte[width*height*4]; new Random(623).NextBytes(pixels);
        for (int i = 0; i < pixels.Length; i += 28) pixels[i+3] = 0;
        byte[] original = (byte[])pixels.Clone();
        using IImagingFactory factory = ImagingFactory.CreateRef();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var p3 = factory.CreateColorContext(KnownColorSpace.DisplayP3);
        using var source = new ArrayBitmapSource(pixels,width,height);
        foreach (var settings in new[] { new BwSettings(), new BwSettings().WithFilter(FilterPreset.Red) with { Lightness = 8, Contrast = 37, Chroma = -20 } })
        {
            var kernel = new BwKernel(settings);
            foreach (var bounds in new[] { new RectInt32(0,0,width,height), new RectInt32(3,2,7,65), new RectInt32(18,72,1,1) })
            {
                int stride = bounds.Width*4+12;
                byte[] output = Enumerable.Repeat((byte)0xCD,16+stride*bounds.Height+16).ToArray(), expected = (byte[])output.Clone();
                for (int y = 0; y < bounds.Height; y++) for (int x = 0; x < bounds.Width; x++)
                    kernel.TransformPixel(pixels.AsSpan(((bounds.Top+y)*width+bounds.Left+x)*4,4),expected.AsSpan(16+y*stride+x*4,4));
                fixed (byte* ptr = output)
                {
                    var region = new RegionPtr<ColorBgra32>((ColorBgra32*)(ptr+16),bounds.Width,bounds.Height,stride);
                    TileRenderer.Render(source,srgb,srgb,bounds,region,kernel,CancellationToken.None);
                    Check(output.SequenceEqual(expected), "Tile bounds/padding differ from per-pixel result");
                    Array.Fill(output,(byte)0xCD);
                    using var cancel = new CancellationTokenSource(); cancel.Cancel(); bool canceled = false;
                    try { TileRenderer.Render(source,srgb,srgb,bounds,region,kernel,cancel.Token); } catch (OperationCanceledException) { canceled = true; }
                    Check(canceled && output.All(b => b == 0xCD), "Canceled render wrote pixels");
                }
            }
            byte[] full = new byte[pixels.Length], tiled = new byte[pixels.Length], parallel = new byte[pixels.Length];
            fixed (byte* ptr = full) TileRenderer.Render(source,srgb,srgb,new(0,0,width,height),new((ColorBgra32*)ptr,width,height,width*4),kernel,CancellationToken.None);
            // Disjoint regions, deliberately in reverse order and then scheduled in parallel.
            var boundsList = Enumerable.Range(0,(height+6)/7).Select(i => new RectInt32(0,i*7,width,Math.Min(7,height-i*7))).Reverse().ToArray();
            foreach (var bounds in boundsList) RenderTile(tiled,bounds);
            Parallel.ForEach(boundsList,bounds => RenderTile(parallel,bounds));
            Check(full.SequenceEqual(tiled) && full.SequenceEqual(parallel), "Tile order/thread count changed output");
            byte[] repeat = new byte[pixels.Length];
            fixed (byte* ptr = repeat) TileRenderer.Render(source,srgb,srgb,new(0,0,width,height),new((ColorBgra32*)ptr,width,height,width*4),kernel,CancellationToken.None);
            Check(full.SequenceEqual(repeat), "Repeated preview accumulated changes");
            void RenderTile(byte[] output, RectInt32 bounds)
            {
                fixed (byte* ptr = output)
                    TileRenderer.Render(source,srgb,srgb,bounds,new((ColorBgra32*)(ptr+bounds.Top*width*4),bounds.Width,bounds.Height,width*4),kernel,CancellationToken.None);
            }
            byte[] wide = new byte[pixels.Length];
            fixed (byte* ptr = wide) TileRenderer.Render(source,p3,srgb,new(0,0,width,height),new((ColorBgra32*)ptr,width,height,width*4),kernel,CancellationToken.None);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                Check(wide[i+3] == pixels[i+3], "Profile conversion changed alpha");
                if (pixels[i+3] == 0) Check(wide.AsSpan(i,4).SequenceEqual(pixels.AsSpan(i,4)), "Profile conversion changed hidden RGB");
                else Check(Math.Abs(wide[i]-wide[i+1]) <= 1 && Math.Abs(wide[i+1]-wide[i+2]) <= 1, "Profile output has color cast");
            }
        }
        Check(pixels.SequenceEqual(original) && !source.IsDisposed, "Rendering mutated/disposed source");
    }
    private static unsafe void CheckPerformance()
    {
        const int width = 1024, height = 1024;
        byte[] pixels = new byte[width*height*4]; new Random(54).NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        byte[] output = new byte[pixels.Length];
        using IImagingFactory factory = ImagingFactory.CreateRef(); using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var source = new ArrayBitmapSource(pixels,width,height);
        foreach (var settings in new[] { new BwSettings(), new BwSettings().WithFilter(FilterPreset.Red) with { Chroma = 25 } })
        {
            var kernel = new BwKernel(settings);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            fixed (byte* ptr = output) TileRenderer.Render(source,srgb,srgb,new(0,0,width,height),new((ColorBgra32*)ptr,width,height,width*4),kernel,CancellationToken.None);
            watch.Stop();
            Console.WriteLine($"CPU reference tile smoke benchmark, {width}x{height}, {settings.Filter}: {watch.Elapsed.TotalMilliseconds:F1} ms (single region, sRGB BGRA32).");
            Check(output.Where((_,i) => i%4 == 3).All(a => a == 255), "Benchmark alpha");
        }
    }
}
