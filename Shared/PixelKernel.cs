namespace PerceptualColor;

// Source and output may overlap. Pixels are straight-alpha BGRA32 in sRGB.
public interface IPixelKernel
{
    bool IsIdentity { get; }
    void TransformPixel(ReadOnlySpan<byte> source, Span<byte> output);
}
