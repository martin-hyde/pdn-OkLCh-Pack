using ChromaHue.Core;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

int assertions = 0;
void Check(bool success, string message) { assertions++; if (!success) throw new Exception(message); }
double Distance(Triple a, Triple b) => Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));
double Chroma(Triple lab) => Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
double Boundary(double L, double hue)
{
    if (L <= 0 || L >= 1) return 0;
    double a = Math.Cos(hue), b = Math.Sin(hue), low = 0, high = 0;
    // Independent fine outward scan, then float64 refinement. This deliberately
    // avoids assuming that an entire ray stays out after its first exit.
    for (int i = 1; i <= 8192; i++)
    {
        high = i / 16384d;
        if (!InGamut(ToRgb(L, high * a, high * b))) break;
        low = high;
    }
    for (int i = 0; i < 48; i++)
    {
        double mid = (low + high) / 2;
        if (InGamut(ToRgb(L, mid * a, mid * b))) low = mid; else high = mid;
    }
    return low;
}
Triple Oracle(Triple lab, ChromaSettings s)
{
    if (s.IsIdentity) return lab;
    double L = Math.Clamp(lab.X + s.Lightness, 0, 1), C = Chroma(lab);
    if (C <= 1e-6 || s.Chroma == 0) return new(L, 0, 0);
    double h = Math.Atan2(lab.Z, lab.Y), next = h + s.HueDegrees * Math.PI / 180;
    double limit = Boundary(L, next), baseline = C;
    if (s.Preservation == ChromaPreservation.GamutRelative && (s.HueDegrees != 0 || s.Lightness != 0))
    {
        double source = Boundary(lab.X, h);
        baseline = source <= 1e-9 ? 0 : Math.Clamp(C / source, 0, 1) * limit;
    }
    double scaled = baseline * s.Chroma;
    double q = limit <= 1e-9 ? 1 : Math.Clamp(scaled / limit, 0, 1);
    double result = Math.Min(scaled * (1 + s.Vibrance * (1 - q)), limit);
    return new(L, result * Math.Cos(next), result * Math.Sin(next));
}

var random = new Random(1337);
byte[] source = new byte[4], output = new byte[4];
foreach (var mode in Enum.GetValues<ChromaPreservation>())
{
    var kernel = new ChromaKernel(new() { Preservation = mode });
    for (int i = 0; i < 10000; i++)
    {
        random.NextBytes(source); kernel.TransformPixel(source, output);
        Check(source.SequenceEqual(output), "Neutral settings changed a byte.");
    }
}
var settingsCases = new List<ChromaSettings>();
foreach (var mode in Enum.GetValues<ChromaPreservation>())
{
    foreach (double hue in new[] { -180d, -65, 0, 42, 180 })
    foreach (double chroma in new[] { 0d, .5, 1, 2 })
    foreach (double vibrance in new[] { -1d, 0, 1 })
        settingsCases.Add(new() { Preservation = mode, HueDegrees = hue, Chroma = chroma, Vibrance = vibrance });
    foreach (double lightness in new[] { -1d, -.4, .3, 1 })
        settingsCases.Add(new() { Preservation = mode, HueDegrees = 73, Chroma = 1.7, Vibrance = .8, Lightness = lightness });
}
double maxOracleError = 0;
foreach (var settings in settingsCases)
{
    var kernel = new ChromaKernel(settings);
    for (int alpha = 0; alpha <= 255; alpha++)
    {
        random.NextBytes(source); source[3] = (byte)alpha; kernel.TransformPixel(source, output);
        Check(output[3] == source[3], "Alpha changed.");
        if (alpha == 0) Check(source.SequenceEqual(output), "Transparent RGB changed.");
        if (settings.Chroma == 0 && alpha != 0) Check(output[0] == output[1] && output[1] == output[2], "Zero chroma is tinted.");
        if (Math.Abs(settings.Lightness) == 1 && alpha != 0)
            Check(output.Take(3).All(c => c == (settings.Lightness == 1 ? 255 : 0)), "Lightness endpoint is not black/white.");
        double r = random.NextDouble(), g = random.NextDouble(), b = random.NextDouble();
        Triple lab = ToLab(Decode(r), Decode(g), Decode(b));
        Triple actual = kernel.MapLab(lab).Lab;
        double error = Distance(actual, Oracle(lab, settings));
        maxOracleError = Math.Max(maxOracleError, error);
        Check(error < 1.2e-5, $"Polar float64 oracle mismatch: {error}, {settings}; source {lab}, actual {actual}, oracle {Oracle(lab, settings)}; limits {MaxChroma(lab.X, lab.Y/Chroma(lab),lab.Z/Chroma(lab))} / {Boundary(lab.X,Math.Atan2(lab.Z,lab.Y))}");
        Triple rgb = ToRgb(actual.X, actual.Y, actual.Z);
        Check(rgb.X >= -1e-9 && rgb.X <= 1 + 1e-9 && rgb.Y >= -1e-9 && rgb.Y <= 1 + 1e-9 && rgb.Z >= -1e-9 && rgb.Z <= 1 + 1e-9, "Mapped output outside sRGB.");
        Check(Math.Abs(actual.X - Math.Clamp(lab.X + settings.Lightness, 0, 1)) < 1e-12, "Lightness shifted.");
        if (Chroma(actual) > 1e-5)
        {
            double target = Math.Atan2(lab.Z, lab.Y) + settings.HueDegrees * Math.PI / 180;
            Check(Math.Abs(Math.IEEERemainder(Math.Atan2(actual.Z, actual.Y) - target, 2 * Math.PI)) < 1e-10, "Hue shifted by gamut mapping.");
        }
    }
    for (int gray = 0; gray < 256; gray++)
    {
        source[0] = source[1] = source[2] = (byte)gray; source[3] = 127;
        kernel.TransformPixel(source, output);
        Check(output[0] == output[1] && output[1] == output[2], "Gray ramp acquired chroma.");
        if (settings.Lightness == 0) Check(source.SequenceEqual(output), "Hue/chroma/vibrance changed gray ramp.");
    }
}

for (int l = 1; l < 257; l++)
for (int h = 0; h < 720; h++)
{
    double L = l / 257d, hue = h * Math.PI / 360, a = Math.Cos(hue), b = Math.Sin(hue);
    double limit = MaxChroma(L, a, b);
    Check(InGamut(ToRgb(L, limit * a, limit * b)), "Boundary is outside gamut.");
    Check(!InGamut(ToRgb(L, (limit + 1e-6) * a, (limit + 1e-6) * b)), "Boundary is too conservative.");
    for (int i = 1; i < 8; i++)
        Check(InGamut(ToRgb(L, limit * i / 8 * a, limit * i / 8 * b)), "Boundary skipped an earlier exit.");
    // Periodic directions avoid seams at 0/360 without an interpolated table.
    if (h == 0) Check(Math.Abs(limit - MaxChroma(L, Math.Cos(2 * Math.PI), Math.Sin(2 * Math.PI))) < 1e-6, "Hue wrap discontinuity.");
}
// A valid saturated blue beyond a small out-of-gamut pocket must still use
// the first exit when computing gamut-relative chroma.
var blue = new Triple(.4019159499619631, -.027858450612916807, -.2736316818315236);
double blueC = Chroma(blue), blueLimit = MaxChroma(blue.X, blue.Y / blueC, blue.Z / blueC);
Check(InGamut(ToRgb(blue.X, blue.Y, blue.Z)) && blueLimit < .25, "Blue first-exit regression fixture is invalid.");
var blueMapped = new ChromaKernel(new() { Chroma = 1.001 }).MapLab(blue);
Check(blueMapped.GamutReduced && Math.Abs(Chroma(blueMapped.Lab) - blueLimit) < 1e-12, "In-gamut reentry bypassed the first boundary.");
foreach (double v in new[] { -1d, 0, 1 })
{
    var kernel = new ChromaKernel(new() { Vibrance = v });
    double limit = MaxChroma(.6, 1, 0), previous = -1;
    for (int i = 0; i <= 1000; i++)
    {
        double q = i / 1000d;
        double c = Chroma(kernel.MapLab(new(.6, q * limit, 0)).Lab) / limit;
        Check(c >= previous && c >= 0 && c <= 1 + 1e-10, "Vibrance is not bounded/monotone.");
        Check(Math.Abs(c - (q + v * q * (1 - q))) < 1e-10, "Vibrance response differs from design.");
        previous = c;
    }
}
for (int i = 0; i < 1000; i++)
{
    random.NextBytes(source); source[3] = 255;
    var plus = new ChromaKernel(new() { HueDegrees = 180 });
    var minus = new ChromaKernel(new() { HueDegrees = -180 });
    byte[] other = new byte[4]; plus.TransformPixel(source, output); minus.TransformPixel(source, other);
    Check(output.Zip(other).All(p => Math.Abs(p.First - p.Second) <= 1), "+180 and −180 differ.");
    var absolute = new ChromaKernel(new() { Chroma = .5 });
    var relative = new ChromaKernel(new() { Chroma = .5, Preservation = ChromaPreservation.GamutRelative });
    absolute.TransformPixel(source, output); relative.TransformPixel(source, other);
    Check(output.SequenceEqual(other), "Relative mode changed baseline without hue/lightness movement.");
}
foreach (double c in new[] { .5, 1d, 2 })
{
    var lab = new ChromaKernel(new() { Chroma = c, HueDegrees = 30 }).MapLab(new(.6, .02, 0)).Lab;
    Check(Math.Abs(Chroma(lab) - .02 * c) < 1e-12, "In-gamut chroma multiplier is inaccurate.");
}
foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
{
    foreach (var s in new[] { new ChromaSettings { HueDegrees = invalid }, new() { Chroma = invalid }, new() { Lightness = invalid }, new() { Vibrance = invalid } })
    {
        bool rejected = false; try { _ = new ChromaKernel(s); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Nonfinite parameter accepted.");
    }
}
var bounded = new ChromaSettings { HueDegrees = 999, Chroma = -5, Vibrance = 8, Lightness = -8 }.Validated();
Check(bounded.HueDegrees == 180 && bounded.Chroma == 0 && bounded.Vibrance == 1 && bounded.Lightness == -1, "Ranges not constrained.");
Console.WriteLine($"PASS: {assertions:N0} checks; identity, alpha, grayscale, polar oracle, hue/lightness, chroma, vibrance, dense gamut boundary and validation. Maximum oracle error: {maxOracleError:G4} Oklab.");
