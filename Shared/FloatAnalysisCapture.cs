using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace PerceptualColor;

internal sealed record FloatAnalysisCapture(float[] Pixels, byte[] Selection, int Width, int Height, bool Sampled)
{
    private const int PreviewAxisLimit = 512;

    internal delegate void VisitRow(ReadOnlySpan<ColorRgba128Float> pixels, ReadOnlySpan<byte> selection,
        int row, int width, int height);

    internal static FloatAnalysisCapture Capture(IEffectEnvironment environment, IImagingFactory imaging,
        bool respectSelection = true)
    {
        float[] rgba = [];
        byte[] mask = [];
        int columns = 0, rows = 0;
        bool sampled = ReadRows(environment, imaging, respectSelection, PreviewAxisLimit, (pixels, selection, row, width, height) =>
        {
            if (row == 0)
            {
                columns = width;
                rows = height;
                rgba = new float[checked(width * height * 4)];
                mask = new byte[checked(width * height)];
            }
            for (int x = 0; x < width; x++)
            {
                int index = (row * width + x) * 4;
                var pixel = pixels[x];
                rgba[index] = pixel.R;
                rgba[index + 1] = pixel.G;
                rgba[index + 2] = pixel.B;
                rgba[index + 3] = pixel.A;
            }
            if (selection.IsEmpty) mask.AsSpan(row * width, width).Fill(255);
            else selection.CopyTo(mask.AsSpan(row * width, width));
        });
        return new(rgba, mask, columns, rows, sampled);
    }

    // Both live estimates and Auto read straight scRGB with matching selection
    // coverage. Auto passes no sampling limit and accumulates a histogram per row.
    internal static unsafe bool ReadRows(IEffectEnvironment environment, IImagingFactory imaging,
        bool respectSelection, int? axisLimit, VisitRow visit)
    {
        using var source = environment.GetSourceBitmap<ColorRgba128Float>();
        using var linear = imaging.CreateColorContext(KnownColorSpace.ScRgb);
        using var fallback = imaging.CreateDefaultColorContext(PixelFormats.Rgba128Float);
        using var converted = source.CreateColorTransformer(source.ColorContext ?? fallback, linear);
        var bounds = respectSelection ? environment.Selection.RenderBounds :
            new RectInt32(0, 0, source.Size.Width, source.Size.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0) return false;

        int width = Math.Min(bounds.Width, axisLimit ?? bounds.Width);
        int height = Math.Min(bounds.Height, axisLimit ?? bounds.Height);
        bool sampled = width != bounds.Width || height != bounds.Height;
        using var selection = respectSelection ? environment.Selection.MaskBitmap : null;
        var sourceRow = new ColorRgba128Float[bounds.Width];
        var maskRow = selection is null ? [] : new byte[bounds.Width];
        var sampledRow = width == bounds.Width ? sourceRow : new ColorRgba128Float[width];
        var sampledMask = width == bounds.Width || selection is null ? maskRow : new byte[width];

        fixed (ColorRgba128Float* p = sourceRow)
        fixed (byte* m = maskRow)
        {
            for (int row = 0; row < height; row++)
            {
                int y = bounds.Top + SampleIndex(row, height, bounds.Height);
                var origin = new Point2Int32(bounds.Left, y);
                converted.CopyPixels(new RegionPtr<ColorRgba128Float>(p, bounds.Width, 1, checked(bounds.Width * 16)), origin);
                if (selection is not null)
                    selection.CopyPixels(new RegionPtr<ColorAlpha8>((ColorAlpha8*)m, bounds.Width, 1, bounds.Width), origin);
                if (width != bounds.Width)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int index = SampleIndex(x, width, bounds.Width);
                        sampledRow[x] = sourceRow[index];
                        if (selection is not null) sampledMask[x] = maskRow[index];
                    }
                }
                visit(sampledRow, sampledMask, row, width, height);
            }
        }
        return sampled;
    }

    private static int SampleIndex(int index, int samples, int extent) =>
        (int)((2L * index + 1) * extent / (2L * samples));
}
