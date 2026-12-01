using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace OkCurves.Core;

public enum CurveInterpolation { Bezier, Linear }
public readonly record struct CurvePoint(double X, double Y, double? Slope = null);

// Immutable knots. Bézier handles sit at one third of each interval in x.
// Automatic slopes are shape preserving; a manual slope couples both handles.
public sealed record Curve
{
    public const double MinimumGap = 1d / 4096;
    public ImmutableArray<CurvePoint> Points { get; }
    public CurveInterpolation Interpolation { get; }

    [JsonConstructor]
    public Curve(ImmutableArray<CurvePoint> points, CurveInterpolation interpolation = CurveInterpolation.Bezier)
    { Points = points; Interpolation = interpolation; }

    public static Curve Identity(TransferMap map, CurveInterpolation interpolation = CurveInterpolation.Bezier)
    {
        var info = MapInfo.For(map);
        return new([new(0, info.Neutral(0)), new(1, info.Neutral(1))], interpolation);
    }

    public void Validate(TransferMap map)
    {
        if (!Enum.IsDefined(Interpolation) || Points.IsDefault || Points.Length < 2 || Points.Length > 1025)
            throw new ArgumentException("Invalid curve points or interpolation.");
        if (Points[0].X != 0 || Points[^1].X != 1) throw new ArgumentException("Curve endpoints must span the graph.");
        for (int i = 0; i < Points.Length; i++)
        {
            var p = Points[i];
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || p.Y < 0 || p.Y > 1 ||
                (p.Slope is double slope && (!double.IsFinite(slope) || Math.Abs(slope) > 16384)) ||
                (i > 0 && p.X - Points[i - 1].X < MinimumGap - 1e-12))
                throw new ArgumentException("Curve coordinates must be finite, ordered and inside the graph.");
        }
        if (map == TransferMap.ChromaToChroma && (Points[0].Y != 0 || Points[0].Slope is not null and not 0))
            throw new ArgumentException("The chroma origin is locked.");
        if (MapInfo.For(map).Periodic && (Points[0].Y != Points[^1].Y || Points[0].Slope != Points[^1].Slope))
            throw new ArgumentException("Hue endpoints and tangents must be linked.");
    }

    public bool IsIdentity(TransferMap map)
    {
        var info = MapInfo.For(map);
        return Points.All(p => Math.Abs(p.Y - info.Neutral(p.X)) < 1e-12 &&
            (p.Slope is null || Math.Abs(p.Slope.Value - (info.Diagonal ? 1 : 0)) < 1e-12));
    }

    public Curve WithInterpolation(CurveInterpolation mode) => new(Points, mode);

    public Curve Move(int index, double x, double y, TransferMap map, double? slope = null)
    {
        if (index < 0 || index >= Points.Length) return this;
        x = index == 0 ? 0 : index == Points.Length - 1 ? 1 :
            Math.Clamp(x, Points[index - 1].X + MinimumGap, Points[index + 1].X - MinimumGap);
        y = Math.Clamp(y, 0, 1);
        if (index == 0 && map == TransferMap.ChromaToChroma) { y = 0; slope = null; }
        var points = Points.SetItem(index, new(x, y, slope));
        if (MapInfo.For(map).Periodic && (index == 0 || index == Points.Length - 1))
        {
            int other = index == 0 ? Points.Length - 1 : 0;
            points = points.SetItem(other, new(points[other].X, y, slope));
        }
        return new(points, Interpolation);
    }

    public Curve Insert(double x, double y, out int index)
    {
        index = -1;
        if (Points.Length >= 1025) return this;
        for (int i = 1; i < Points.Length; i++)
        {
            if (x < Points[i].X && x - Points[i - 1].X >= MinimumGap && Points[i].X - x >= MinimumGap)
            { index = i; return new(Points.Insert(i, new(x, Math.Clamp(y, 0, 1))), Interpolation); }
        }
        return this;
    }

    public Curve Delete(int index) => index > 0 && index < Points.Length - 1 ? new(Points.RemoveAt(index), Interpolation) : this;

    // A stroke replaces only the traversed x range, in either direction. Sampling
    // at fixed x positions makes backtracking deterministic and keeps x unique.
    public Curve Pencil(double fromX, double fromY, double toX, double toY, TransferMap map)
    {
        const int steps = 256;
        var evaluator = new CurveEvaluator(this, MapInfo.For(map).Periodic);
        var result = Enumerable.Range(0, steps + 1).Select(i => new CurvePoint(i / (double)steps, evaluator.Evaluate(i / (double)steps))).ToArray();
        int first = (int)Math.Round(Math.Clamp(fromX, 0, 1) * steps), last = (int)Math.Round(Math.Clamp(toX, 0, 1) * steps);
        for (int i = Math.Min(first, last); i <= Math.Max(first, last); i++)
        {
            double t = first == last ? 1 : (i - first) / (double)(last - first);
            result[i] = new(i / (double)steps, Math.Clamp(fromY + t * (toY - fromY), 0, 1));
        }
        if (map == TransferMap.ChromaToChroma) result[0] = new(0, 0);
        if (MapInfo.For(map).Periodic)
        {
            double y = last == 0 ? result[0].Y : last == steps ? result[^1].Y :
                first == 0 ? result[0].Y : result[^1].Y;
            result[0] = new(0, y); result[^1] = new(1, y);
        }
        return new(result.ToImmutableArray(), Interpolation);
    }
}

public sealed class CurveEvaluator
{
    private readonly Curve curve;
    private readonly double[] slopes;
    public CurveEvaluator(Curve curve, bool periodic)
    {
        this.curve = curve;
        var p = curve.Points; int n = p.Length;
        slopes = new double[n];
        double[] h = new double[n - 1], d = new double[n - 1];
        for (int i = 0; i < n - 1; i++) { h[i] = p[i + 1].X - p[i].X; d[i] = (p[i + 1].Y - p[i].Y) / h[i]; }
        for (int i = 1; i < n - 1; i++) slopes[i] = Slope(h[i - 1], h[i], d[i - 1], d[i]);
        if (periodic) slopes[0] = slopes[^1] = Slope(h[^1], h[0], d[^1], d[0]);
        else if (n == 2) slopes[0] = slopes[1] = d[0];
        else
        {
            slopes[0] = Endpoint(h[0], h[1], d[0], d[1]);
            slopes[^1] = Endpoint(h[^1], h[^2], d[^1], d[^2]);
        }
        for (int i = 0; i < n; i++)
        {
            if (p[i].Slope is double manual) slopes[i] = manual;
            // Bound both handles to the graph, retaining a common seam slope.
            double left = i == 0 ? (periodic ? h[^1] : 0) : h[i - 1];
            double right = i == n - 1 ? (periodic ? h[0] : 0) : h[i];
            double low = double.NegativeInfinity, high = double.PositiveInfinity;
            if (left > 0) { low = Math.Max(low, 3 * (p[i].Y - 1) / left); high = Math.Min(high, 3 * p[i].Y / left); }
            if (right > 0) { low = Math.Max(low, -3 * p[i].Y / right); high = Math.Min(high, 3 * (1 - p[i].Y) / right); }
            slopes[i] = Math.Clamp(slopes[i], low, high);
        }
    }

    private static double Slope(double left, double right, double a, double b)
    {
        if (a == 0 || b == 0 || Math.Sign(a) != Math.Sign(b)) return 0;
        double w1 = 2 * right + left, w2 = right + 2 * left;
        return (w1 + w2) / (w1 / a + w2 / b);
    }
    private static double Endpoint(double h0, double h1, double d0, double d1)
    {
        double value = ((2 * h0 + h1) * d0 - h0 * d1) / (h0 + h1);
        if (Math.Sign(value) != Math.Sign(d0)) return 0;
        return Math.Sign(d0) != Math.Sign(d1) && Math.Abs(value) > Math.Abs(3 * d0) ? 3 * d0 : value;
    }

    public double Tangent(int index) => slopes[index];
    public double Evaluate(double x)
    {
        var p = curve.Points;
        x = Math.Clamp(x, 0, 1);
        int low = 0, high = p.Length - 1;
        while (high - low > 1) { int mid = (low + high) / 2; if (p[mid].X <= x) low = mid; else high = mid; }
        double h = p[high].X - p[low].X, t = (x - p[low].X) / h;
        if (curve.Interpolation == CurveInterpolation.Linear) return p[low].Y + t * (p[high].Y - p[low].Y);
        double u = 1 - t;
        double c1 = p[low].Y + slopes[low] * h / 3, c2 = p[high].Y - slopes[high] * h / 3;
        return u * u * u * p[low].Y + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * p[high].Y;
    }
}

public sealed class CurveLut
{
    public const int Resolution = 4096;
    private readonly double[] values;
    private readonly bool periodic;
    private readonly CurveEvaluator evaluator;
    private readonly bool[] exact = new bool[Resolution];
    public CurveLut(Curve curve, bool periodic)
    {
        this.periodic = periodic;
        evaluator = new CurveEvaluator(curve, periodic);
        values = Enumerable.Range(0, Resolution + 1).Select(i => evaluator.Evaluate(i / (double)Resolution)).ToArray();
        // A narrow segment can be smaller than one LUT interval. Evaluate those
        // intervals directly, and likewise intervals with appreciable curvature.
        foreach (var point in curve.Points) exact[Math.Min(Resolution - 1, (int)(point.X * Resolution))] = true;
        for (int i = 0; i < Resolution; i++)
            foreach (double t in new[] { .25, .5, .75 })
                if (Math.Abs(evaluator.Evaluate((i + t) / Resolution) - (values[i] + t * (values[i + 1] - values[i]))) > .00001)
                { exact[i] = true; break; }
    }
    public double Evaluate(double x)
    {
        x = periodic ? x - Math.Floor(x) : Math.Clamp(x, 0, 1);
        double position = x * Resolution;
        int i = Math.Min(Resolution - 1, (int)position);
        if (exact[i]) return evaluator.Evaluate(x);
        return values[i] + (position - i) * (values[i + 1] - values[i]);
    }
}
