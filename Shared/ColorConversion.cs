namespace PerceptualColor;

public readonly record struct Triple(double X, double Y, double Z);

// Shared sRGB / Oklab conversion and fixed-lightness gamut boundary.
public static class ColorConversion
{
    public static readonly double[] Linear = Enumerable.Range(0, 256).Select(i => Decode(i / 255d)).ToArray();
    public static double Decode(double x) => x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
    public static double Encode(double x) => x <= .0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - .055;
    public static byte Byte(double x) => (byte)Math.Clamp((int)Math.Floor(x * 255 + .5), 0, 255);

    // Björn Ottosson's 2021 linear-sRGB matrices; https://bottosson.github.io/posts/oklab/
    public static Triple ToLab(double r, double g, double b)
    {
        double l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b);
        double m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b);
        double s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
        return new(.2104542553 * l + .7936177850 * m - .0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + .4505937099 * s,
            .0259040371 * l + .7827717662 * m - .8086757660 * s);
    }

    public static Triple ToRgb(double L, double a, double b)
    {
        double l = L + .3963377774 * a + .2158037573 * b;
        double m = L - .1055613458 * a - .0638541728 * b;
        double s = L - .0894841775 * a - 1.2914855480 * b;
        l *= l * l; m *= m * m; s *= s * s;
        return new(4.0767416621 * l - 3.3077115913 * m + .2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s,
            -.0041960863 * l - .7034186147 * m + 1.7076147010 * s);
    }

    public static bool InGamut(Triple rgb) => rgb.X >= 0 && rgb.X <= 1 && rgb.Y >= 0 && rgb.Y <= 1 && rgb.Z >= 0 && rgb.Z <= 1;

    public static double MaxChroma(double L, double ca, double cb)
    {
        if (L <= 0 || L >= 1) return 0;
        double x = .3963377774 * ca + .2158037573 * cb;
        double y = -.1055613458 * ca - .0638541728 * cb;
        double z = -.0894841775 * ca - 1.2914855480 * cb;
        double high = .5;
        // Constant-L sRGB slices are not always star-convex (notably near blue).
        // An out-of-gamut pocket contains an RGB channel extremum. Bracket at
        // the earliest such extremum, so bisection cannot skip the first exit.
        high = BoundAtExtrema(L, ca, cb, x, y, z, 4.0767416621, -3.3077115913, .2309699292, high);
        high = BoundAtExtrema(L, ca, cb, x, y, z, -1.2684380046, 2.6097574011, -.3413193965, high);
        high = BoundAtExtrema(L, ca, cb, x, y, z, -.0041960863, -.7034186147, 1.7076147010, high);
        double low = 0;
        for (int i = 0; i < 20; i++)
        {
            double c = (low + high) * .5;
            if (InGamut(ToRgb(L, c * ca, c * cb))) low = c; else high = c;
        }
        return low;
    }

    private static double BoundAtExtrema(double L, double ca, double cb, double x, double y, double z,
        double r, double g, double b, double high)
    {
        double A = 3 * (r * x * x * x + g * y * y * y + b * z * z * z);
        double B = 6 * L * (r * x * x + g * y * y + b * z * z);
        double C = 3 * L * L * (r * x + g * y + b * z);
        if (Math.Abs(A) < 1e-12)
            return Math.Abs(B) < 1e-12 ? high : BoundAt(L, ca, cb, -C / B, high);
        double discriminant = B * B - 4 * A * C;
        if (discriminant < 0) return high;
        double q = -.5 * (B + (B >= 0 ? 1 : -1) * Math.Sqrt(discriminant));
        high = BoundAt(L, ca, cb, q / A, high);
        return q == 0 ? high : BoundAt(L, ca, cb, C / q, high);
    }

    private static double BoundAt(double L, double ca, double cb, double candidate, double high) =>
        candidate > 0 && candidate < high && !InGamut(ToRgb(L, candidate * ca, candidate * cb)) ? candidate : high;

}
