using static PerceptualColor.ColorConversion;

namespace PerceptualColor.Controls;

// HSV is defined over encoded sRGB components.
internal readonly record struct TargetHsv(double Hue, double Saturation, double Value)
{
    internal static TargetHsv FromRgb(int rgb)
    {
        double r = ((rgb >> 16) & 255) / 255d;
        double g = ((rgb >> 8) & 255) / 255d;
        double b = (rgb & 255) / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double delta = max - Math.Min(r, Math.Min(g, b));
        if (delta == 0) return new(0, 0, max);

        double sector = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        return new((60 * sector + 360) % 360, delta / max, max);
    }

    internal int ToRgb()
    {
        double sector = Hue % 360 / 60;
        double c = Value * Saturation;
        double x = c * (1 - Math.Abs(sector % 2 - 1));
        double m = Value - c;
        (double r, double g, double b) = (int)sector switch
        {
            0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x),
            3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x)
        };
        return (Byte(r + m) << 16) | (Byte(g + m) << 8) | Byte(b + m);
    }
}
