using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace PerceptualColor;

internal sealed record FloatAnalysisCapture(float[] Pixels, byte[] Selection, int Width, int Height)
{
    // Snapshot linear floats in bounded rows. Expensive reference calculations
    // stay on the analysis workers, rather than the dialog's capture thread.
    internal static unsafe FloatAnalysisCapture Capture(IEffectEnvironment environment, IImagingFactory imaging)
    {
        using var source = environment.GetSourceBitmap<ColorRgba128Float>();
        using var linear = imaging.CreateColorContext(KnownColorSpace.ScRgb);
        using var fallback = imaging.CreateDefaultColorContext(PixelFormats.Rgba128Float);
        using var converted = source.CreateColorTransformer(source.ColorContext ?? fallback, linear);
        int width = source.Size.Width, height = source.Size.Height;
        int count = checked(width * height);
        var rgba = new float[checked(count * 4)];
        var mask = new byte[count];
        var rows = new ColorRgba128Float[checked(width * Math.Min(32, height))];
        fixed (ColorRgba128Float* p = rows)
        {
            for (int y = 0; y < height; y += 32)
            {
                int rowCount = Math.Min(32, height - y);
                converted.CopyPixels(new RegionPtr<ColorRgba128Float>(p, width, rowCount, width * 16), new Point2Int32(0, y));
                for (int i = 0; i < width * rowCount; i++)
                {
                    int index = 4 * (y * width + i);
                    rgba[index] = rows[i].R;
                    rgba[index + 1] = rows[i].G;
                    rgba[index + 2] = rows[i].B;
                    rgba[index + 3] = rows[i].A;
                }
            }
        }
        fixed (byte* p = mask)
        {
            using var selection = environment.Selection.MaskBitmap;
            selection.CopyPixels(new RegionPtr<ColorAlpha8>((ColorAlpha8*)p, width, height, width));
        }
        return new(rgba, mask, width, height);
    }
}
