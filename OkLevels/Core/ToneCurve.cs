namespace OkLevels.Core;

public static class ToneCurve
{
    public static double Map(double x, LevelsSettings s)
    {
        double n = (x - s.InputBlack) / (s.InputWhite - s.InputBlack);
        // Each transition is at most half the normalized range, so they never overlap.
        n = Math.Clamp(Positive(n, s.ShadowSoftness * .5) - Positive(n - 1, s.HighlightSoftness * .5), 0, 1);
        double m = s.SplitGamma ? Split(n, s.Midpoint, s.ShadowGamma, s.HighlightGamma) : Math.Pow(n, 1 / s.Gamma);
        return s.OutputBlack + m * (s.OutputWhite - s.OutputBlack);
    }

    public static double Positive(double x, double width) => width == 0 ? Math.Max(x, 0) :
        x <= -width ? 0 : x >= width ? x : (x + width) * (x + width) / (4 * width);

    public static double Split(double x, double p, double shadow, double highlight)
    {
        if (shadow == 1 && highlight == 1) return x;
        double w = Math.Min(.04, .2 * Math.Min(p, 1 - p));
        double a = p - w, b = p + w;
        if (x <= a) return p * Math.Pow(x / p, 1 / shadow);
        if (x >= b) return 1 - (1 - p) * Math.Pow((1 - x) / (1 - p), 1 / highlight);
        double ya = p * Math.Pow(a / p, 1 / shadow);
        double yb = 1 - (1 - p) * Math.Pow((1 - b) / (1 - p), 1 / highlight);
        double left = (p - ya) / w, right = (yb - p) / w;
        double dl = Math.Min(Math.Pow(a / p, 1 / shadow - 1) / shadow, 1.5 * left);
        double dr = Math.Min(Math.Pow((1 - b) / (1 - p), 1 / highlight - 1) / highlight, 1.5 * right);
        double center = Math.Min(2 / (shadow + highlight), 1.5 * Math.Min(left, right));
        // Nonnegative slopes with alpha + beta <= 3 ensure monotone Hermite segments.
        return x <= p ? Hermite((x - a) / w, ya, p, dl * w, center * w) :
            Hermite((x - p) / w, p, yb, center * w, dr * w);
    }

    private static double Hermite(double t, double a, double b, double da, double db) =>
        (2 * t * t * t - 3 * t * t + 1) * a + (t * t * t - 2 * t * t + t) * da +
        (-2 * t * t * t + 3 * t * t) * b + (t * t * t - t * t) * db;
}
