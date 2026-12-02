using OkBalance.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("windows")]
[assembly: InternalsVisibleTo("OkBalance.HostChecks")]

namespace OkBalance;

public sealed class BalanceToken : EffectConfigToken
{
    public BalanceSettings Settings { get; set; } = new();
    public override object Clone() => new BalanceToken { Settings = Settings };
}

[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class BalanceEffect : BitmapEffect<BalanceToken>
{
    private BalanceKernel kernel = new(new());
    public BalanceEffect() : base("okBalance", new System.Drawing.Bitmap(typeof(BalanceEffect), "okBalance.png"), null, BitmapEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new BalanceDialog();
    protected override void OnSetToken(BalanceToken? token)
    {
        var prepared = new BalanceKernel(token?.Settings ?? new());
        base.OnSetToken(token);
        Volatile.Write(ref kernel, prepared);
    }
    protected override void OnRender(IBitmapEffectOutput output)
    {
        var snapshot = Volatile.Read(ref kernel);
        var cancellation = CancellationToken;
        if (cancellation.IsCancellationRequested) return;
        using var source = Environment.GetSourceBitmapBgra32();
        using var destination = output.LockBgra32();
        try
        {
            using var factory = Services.GetService<IImagingFactory>()!.CreateRef();
            using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
            TileRenderer.Render(source, source.ColorContext ?? Environment.Document.ColorContext, srgb,
                output.Bounds, destination.AsRegionPtr(), snapshot, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }
}

internal static class TileRenderer
{
    internal static unsafe void Render(IBitmapSource<ColorBgra32> source, IColorContext working, IColorContext srgb,
        RectInt32 bounds, RegionPtr<ColorBgra32> destination, BalanceKernel kernel, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (destination.Width != bounds.Width || destination.Height != bounds.Height || bounds.Left < 0 || bounds.Top < 0 ||
            bounds.Right > source.Size.Width || bounds.Bottom > source.Size.Height) throw new ArgumentException("Invalid output region.");
        if (kernel.IsIdentity)
        {
            for (int row = 0; row < bounds.Height; row += 32)
            {
                cancellation.ThrowIfCancellationRequested();
                source.CopyPixels(destination.SliceRows(row, Math.Min(32, bounds.Height - row)), new Point2Int32(bounds.Left, bounds.Top + row));
            }
            return;
        }
        if (working.Equals(srgb))
        {
            RenderSrgb(source, bounds, destination, kernel, cancellation);
            return;
        }
        using var converted = source.CreateColorTransformer(working, srgb);
        for (int row = 0; row < bounds.Height; row += 32)
        {
            cancellation.ThrowIfCancellationRequested();
            int rows = Math.Min(32, bounds.Height - row), width = bounds.Width;
            byte[] pixels = new byte[checked(width * rows * 4)], original = new byte[pixels.Length];
            fixed (byte* p = pixels) fixed (byte* o = original)
            {
                var region = new RegionPtr<ColorBgra32>((ColorBgra32*)p, width, rows, width * 4);
                var saved = new RegionPtr<ColorBgra32>((ColorBgra32*)o, width, rows, width * 4);
                var offset = new Point2Int32(bounds.Left, bounds.Top + row);
                source.CopyPixels(saved, offset); converted.CopyPixels(region, offset);
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if ((i & 1023) == 0) cancellation.ThrowIfCancellationRequested();
                    kernel.TransformPixel(pixels.AsSpan(i, 4), pixels.AsSpan(i, 4));
                }
                var output = destination.SliceRows(row, rows);
                if (working.Equals(srgb)) region.CopyTo(output);
                else
                {
                    using var tile = new ArrayBitmapSource(pixels, width, rows);
                    using var back = ((IBitmapSource<ColorBgra32>)tile).CreateColorTransformer(srgb, working);
                    back.CopyPixels(output);
                }
                // Restore alpha and hidden RGB from the original working-space data.
                for (int y = 0; y < rows; y++) for (int x = 0; x < width; x++)
                {
                    ColorBgra32 value = output[x, y], input = saved[x, y];
                    if (input.A == 0) output[x, y] = input;
                    else { value.A = input.A; output[x, y] = value; }
                }
            }
        }
    }

    private static unsafe void RenderSrgb(IBitmapSource<ColorBgra32> source, RectInt32 bounds,
        RegionPtr<ColorBgra32> destination, BalanceKernel kernel, CancellationToken cancellation)
    {
        // The common sRGB path needs no color transformer or saved original:
        // TransformPixel already preserves alpha and transparent pixels exactly.
        int width = bounds.Width;
        byte[] pixels = System.Buffers.ArrayPool<byte>.Shared.Rent(checked(width * Math.Min(32, bounds.Height) * 4));
        try
        {
            fixed (byte* pointer = pixels)
            {
                for (int row = 0; row < bounds.Height; row += 32)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int rows = Math.Min(32, bounds.Height - row), length = checked(width * rows * 4);
                    var region = new RegionPtr<ColorBgra32>((ColorBgra32*)pointer, width, rows, width * 4);
                    source.CopyPixels(region, new(bounds.Left, bounds.Top + row));
                    for (int i = 0; i < length; i += 4)
                    {
                        if ((i & 1023) == 0) cancellation.ThrowIfCancellationRequested();
                        kernel.TransformPixel(pixels.AsSpan(i, 4), pixels.AsSpan(i, 4));
                    }
                    region.CopyTo(destination.SliceRows(row, rows));
                }
            }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(pixels); }
    }
}

internal sealed class ArrayBitmapSource(byte[] pixels, int width, int height)
    : BitmapSourceBase<ColorBgra32>(new SizeInt32(width, height))
{
    protected override unsafe void OnCopyPixels(RegionPtr<ColorBgra32> destination, Point2Int32 sourceOffset)
    {
        fixed (byte* pointer = pixels)
        {
            var source = new RegionPtr<ColorBgra32>((ColorBgra32*)pointer, width, height, width * 4);
            source.Slice(new RectInt32(sourceOffset.X, sourceOffset.Y, destination.Width, destination.Height)).CopyTo(destination);
        }
    }
}
