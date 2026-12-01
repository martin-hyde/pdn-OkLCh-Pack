using OkCurves.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;

namespace OkCurves;

internal sealed record ImageAnalysis(byte[] Pixels, byte[] Selection)
{
    internal static unsafe ImageAnalysis Capture(IEffectEnvironment environment, IImagingFactory factory)
    {
        using var original = environment.GetSourceBitmapBgra32();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var converted = original.CreateColorTransformer(original.ColorContext ?? environment.Document.ColorContext, srgb);
        int width = original.Size.Width, height = original.Size.Height;
        byte[] pixels = new byte[checked(width * height * 4)], selection = new byte[checked(width * height)];
        fixed (byte* p = pixels) fixed (byte* s = selection)
        {
            converted.CopyPixels(new RegionPtr<ColorBgra32>((ColorBgra32*)p, width, height, width * 4));
            using var mask = environment.Selection.MaskBitmap;
            mask.CopyPixels(new RegionPtr<ColorAlpha8>((ColorAlpha8*)s, width, height, width));
        }
        return new(pixels, selection);
    }
    internal InputHistogram Calculate(CancellationToken cancellation) => InputHistogram.Calculate(Pixels, Selection, cancellation);
    internal InputHistogram CalculateResult(CurvesSettings settings, CancellationToken cancellation) =>
        InputHistogram.Calculate(Pixels, Selection, cancellation, new CurvesKernel(settings));
}
