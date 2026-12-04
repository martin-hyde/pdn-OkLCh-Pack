namespace ChromaHue;
internal static class ChromaGamut
{
    public static float Boundary(float lightness, ComputeSharp.Float2 direction, float requested) =>
        PerceptualColor.RadialGamut.Boundary(lightness, direction, requested);
}
