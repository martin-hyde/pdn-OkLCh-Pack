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

    public static Triple ToDisplayP3(Triple rgb) => new(
        (0.8224619687 * rgb.X) + (0.1775380313 * rgb.Y),
        (0.0331941989 * rgb.X) + (0.9668058011 * rgb.Y),
        (0.0170826307 * rgb.X) + (0.0723974407 * rgb.Y) + (0.9105199286 * rgb.Z));

    public static Triple ClampLinearRgb(Triple rgb, bool displayP3)
    {
        static double Clamp(double value) => Math.Clamp(value, 0, 1);
        if (!displayP3) return new(Clamp(rgb.X), Clamp(rgb.Y), Clamp(rgb.Z));
        var p3 = ToDisplayP3(rgb);
        double r = Clamp(p3.X), g = Clamp(p3.Y), b = Clamp(p3.Z);
        return new(1.2249401763 * r - .2249401763 * g,
            -.0420569547 * r + 1.0420569547 * g,
            -.0196375546 * r - .0786360456 * g + 1.0982736002 * b);
    }

    public static bool InGamut(Triple rgb) => rgb.X >= 0 && rgb.X <= 1 && rgb.Y >= 0 && rgb.Y <= 1 && rgb.Z >= 0 && rgb.Z <= 1;

    public static double MaxChroma(double L, double ca, double cb, bool displayP3 = false)
    {
        if (L <= 0 || L >= 1) return 0;
        double x = .3963377774 * ca + .2158037573 * cb;
        double y = -.1055613458 * ca - .0638541728 * cb;
        double z = -.0894841775 * ca - 1.2914855480 * cb;
        double high = .5;
        // Constant-L sRGB slices are not always star-convex (notably near blue).
        // An out-of-gamut pocket contains an RGB channel extremum. Bracket at
        // the earliest such extremum, so bisection cannot skip the first exit.
        if (displayP3)
        {
            high = BoundAtExtrema(L, ca, cb, x, y, z, 3.1277689871, -2.2571357961, 0.1293668090, high, true);
            high = BoundAtExtrema(L, ca, cb, x, y, z, -1.0910090476, 2.4133317584, -0.3223227108, high, true);
            high = BoundAtExtrema(L, ca, cb, x, y, z, -0.0260108131, -0.5080413257, 1.5340521389, high, true);
        }
        else
        {
            high = BoundAtExtrema(L, ca, cb, x, y, z, 4.0767416621, -3.3077115913, 0.2309699292, high, false);
            high = BoundAtExtrema(L, ca, cb, x, y, z, -1.2684380046, 2.6097574011, -0.3413193965, high, false);
            high = BoundAtExtrema(L, ca, cb, x, y, z, -0.0041960863, -0.7034186147, 1.707614701, high, false);
        }
        double low = 0;
        for (int i = 0; i < 20; i++)
        {
            double c = (low + high) * .5;
            if (InTarget(L, ca, cb, c, displayP3)) low = c; else high = c;
        }
        return low;
    }

    private static double BoundAtExtrema(double L, double ca, double cb, double x, double y, double z,
        double r, double g, double b, double high, bool displayP3)
    {
        double A = 3 * (r * x * x * x + g * y * y * y + b * z * z * z);
        double B = 6 * L * (r * x * x + g * y * y + b * z * z);
        double C = 3 * L * L * (r * x + g * y + b * z);
        if (Math.Abs(A) < 1e-12)
            return Math.Abs(B) < 1e-12 ? high : BoundAt(L, ca, cb, -C / B, high, displayP3);
        double discriminant = B * B - 4 * A * C;
        if (discriminant < 0) return high;
        double q = -.5 * (B + (B >= 0 ? 1 : -1) * Math.Sqrt(discriminant));
        high = BoundAt(L, ca, cb, q / A, high, displayP3);
        return q == 0 ? high : BoundAt(L, ca, cb, C / q, high, displayP3);
    }

    private static double BoundAt(double L, double ca, double cb, double candidate, double high, bool displayP3) =>
        candidate > 0 && candidate < high && !InTarget(L, ca, cb, candidate, displayP3) ? candidate : high;

    private static bool InTarget(double L, double ca, double cb, double chroma, bool displayP3)
    {
        Triple rgb = ToRgb(L, ca * chroma, cb * chroma);
        return InGamut(displayP3 ? ToDisplayP3(rgb) : rgb);
    }
}
