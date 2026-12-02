using OkBalance.Core;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

int count = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
void Near(double actual, double expected, double epsilon, string message) => Check(Math.Abs(actual - expected) <= epsilon, $"{message}: {actual} != {expected}");
void Invalid(Action action)
{
    bool rejected = false; try { action(); } catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "Invalid settings were accepted.");
}
BalanceSettings grading = new() { Shadow = new(0, -.045), Highlight = new(.01, .035) };
var random = new Random(7291);
foreach (var settings in new[] { new BalanceSettings(), grading with { Strength = 0 }, new BalanceSettings { Overlap = 0, ShadowBoundary = .1, HighlightBoundary = .2 } })
{
    var kernel = new BalanceKernel(settings);
    Check(kernel.IsIdentity, "Neutral state not detected.");
    for (int i = 0; i < 10000; i++)
    {
        byte[] source = new byte[4]; random.NextBytes(source); byte[] output = new byte[4];
        kernel.TransformPixel(source, output); Check(output.SequenceEqual(source), "Identity changed a pixel.");
        kernel.TransformPixel(source, source); Check(output.SequenceEqual(source), "In-place identity changed a pixel.");
    }
}
foreach (double p in new[] { .1, 1d / 3, .4, .8 })
foreach (double q in new[] { .2, 2d / 3, .5, .9 })
{
    if (q - p < .1 - 1e-12) continue;
    foreach (double overlap in new[] { 0d, .5, 1 })
    {
        var kernel = new BalanceKernel(grading with { ShadowBoundary = p, HighlightBoundary = q, Overlap = overlap });
        for (int i = 0; i <= 10000; i++)
        {
            var w = kernel.Weights(i / 10000d);
            Check(w.X >= -1e-12 && w.Y >= -1e-12 && w.Z >= -1e-12, "Negative tonal weight.");
            Near(w.X + w.Y + w.Z, 1, 1e-12, "Weight sum");
        }
        var atP = kernel.Weights(p); var atQ = kernel.Weights(q);
        Near(atP.X, .5, 1e-12, "Shadow boundary"); Near(atP.Y, .5, 1e-12, "Midtone at first boundary");
        Near(atQ.Y, .5, 1e-12, "Midtone at second boundary"); Near(atQ.Z, .5, 1e-12, "Highlight boundary");
        foreach (double boundary in new[] { p, q })
        {
            var left = kernel.TargetLab(new(boundary - 1e-9, 0, 0)); var right = kernel.TargetLab(new(boundary + 1e-9, 0, 0));
            Check(Math.Abs(left.Y - right.Y) < 1e-7 && Math.Abs(left.Z - right.Z) < 1e-7, "Discontinuous adjustment.");
        }
    }
}
var same = new BalanceOffset(.025, -.035, .05);
var uniform = new BalanceKernel(new() { Shadow = same, Midtone = same, Highlight = same });
for (int i = 0; i <= 1000; i++)
{
    double L = i / 1000d; var target = uniform.TargetLab(new(L, .01, .02));
    Near(target.X, Math.Clamp(L + .05, 0, 1), 1e-12, "Uniform lightness");
    Near(target.Y, .035, 1e-12, "Uniform a"); Near(target.Z, -.015, 1e-12, "Uniform b");
}
var cancel = new BalanceKernel(new() { Shadow = new(.04, -.02), Midtone = new(-.04, .02) });
var cancelled = cancel.TargetLab(new(1d / 3, 0, 0));
Near(cancelled.Y, 0, 1e-12, "Opposing a offsets"); Near(cancelled.Z, 0, 1e-12, "Opposing b offsets");
var half = new BalanceKernel(grading with { Strength = .5 }); var full = new BalanceKernel(grading);
Near(half.TargetLab(new(.2, 0, 0)).Z * 2, full.TargetLab(new(.2, 0, 0)).Z, 1e-12, "Strength must scale the offset");
var lightOnly = new BalanceKernel(new() { Shadow = new(0, 0, .1), Midtone = new(0, 0, -.03), Highlight = new(0, 0, -.1) });
for (int i = 0; i < 256; i++)
{
    var gray = lightOnly.Transform(i / 255d, i / 255d, i / 255d);
    Near(gray.X, gray.Y, 1e-12, "Lightness-only neutral R/G"); Near(gray.Y, gray.Z, 1e-12, "Lightness-only neutral G/B");
}
var blueGray = full.Transform(.2, .2, .2); Check(blueGray.Z > blueGray.X, "Neutral shadows did not acquire blue tint.");
foreach (double endpoint in new[] { 0d, 1 })
{
    var result = full.Transform(endpoint, endpoint, endpoint);
    Check(result == new Triple(endpoint, endpoint, endpoint), "Colour-only adjustment changed an endpoint.");
}
double maxLightnessError = 0, maxDirectionError = 0;
var cases = new[] { grading, new BalanceSettings { Shadow = new(.1, .1), Midtone = new(-.1, .1), Highlight = new(.1, -.1) },
    grading with { Shadow = new(.02, -.07, .25), Midtone = new(-.05, .03, -.25), Highlight = new(.07, .03, .15), Overlap = 0, ShadowBoundary = .4, HighlightBoundary = .5 } };
foreach (var settings in cases)
{
    var kernel = new BalanceKernel(settings);
    for (int r = 0; r <= 16; r++) for (int g = 0; g <= 16; g++) for (int b = 0; b <= 16; b++)
    {
        var lab = ToLab(Decode(r / 16d), Decode(g / 16d), Decode(b / 16d));
        var target = kernel.TargetLab(lab); var mapped = kernel.MapLab(lab);
        Near(mapped.X, target.X, 1e-12, "Gamut mapping changed target lightness");
        maxDirectionError = Math.Max(maxDirectionError, Math.Abs(mapped.Y * target.Z - mapped.Z * target.Y));
        Near(mapped.Y * target.Z - mapped.Z * target.Y, 0, 1e-12, "Gamut mapping changed target hue");
        var rgb = ToRgb(mapped.X, mapped.Y, mapped.Z);
        Check(rgb.X >= -1e-7 && rgb.X <= 1 + 1e-7 && rgb.Y >= -1e-7 && rgb.Y <= 1 + 1e-7 && rgb.Z >= -1e-7 && rgb.Z <= 1 + 1e-7, "Mapped colour outside gamut.");
        var encoded = kernel.Transform(r / 16d, g / 16d, b / 16d);
        Check(double.IsFinite(encoded.X + encoded.Y + encoded.Z), "Nonfinite RGB output.");
        var measured = ToLab(Decode(encoded.X), Decode(encoded.Y), Decode(encoded.Z));
        maxLightnessError = Math.Max(maxLightnessError, Math.Abs(measured.X - target.X));
        Near(measured.X, target.X, 1e-6, "Round-trip target lightness");
        Check(encoded == kernel.Transform(r / 16d, g / 16d, b / 16d), "Nondeterministic output.");
    }
    for (int i = 0; i < 10000; i++)
    {
        byte[] source = new byte[4]; random.NextBytes(source); byte[] output = new byte[4];
        if (i % 3 == 0) source[3] = 0;
        kernel.TransformPixel(source, output); Check(source[3] == output[3], "Alpha changed.");
        if (source[3] == 0) Check(source.SequenceEqual(output), "Hidden RGB changed.");
        else
        {
            var reference = kernel.Transform(source[2] / 255d, source[1] / 255d, source[0] / 255d);
            Check(output[0] == Byte(reference.Z) && output[1] == Byte(reference.Y) && output[2] == Byte(reference.X),
                "Prepared pixel path differs from the analytic reference.");
        }
        byte[] inplace = (byte[])source.Clone(); kernel.TransformPixel(inplace, inplace);
        Check(inplace.SequenceEqual(output), "In-place rendering differs.");
    }
}
var projected = new BalanceOffset(.1, .1).Validated(); Near(Math.Sqrt(projected.A * projected.A + projected.B * projected.B), .1, 1e-12, "Radial clamp");
var extreme = new BalanceOffset(double.MaxValue, double.MaxValue).Validated();
Check(double.IsFinite(extreme.A + extreme.B) && extreme.A > 0, "Large finite wheel coordinates overflowed.");
Invalid(() => new BalanceKernel(new() { ShadowBoundary = .85, HighlightBoundary = .9 }));
Invalid(() => new BalanceKernel(new() { Overlap = double.NaN }));
Invalid(() => new BalanceKernel(new() { Strength = 1.01 }));
Invalid(() => new BalanceKernel(new() { Shadow = new(0, 0, .26) }));
Invalid(() => new BalanceKernel(new() { Midtone = new(double.PositiveInfinity, 0) }));
Check(!full.HasLightnessReversal(), "Colour-only settings report a lightness reversal.");
Check(new BalanceKernel(new() { Shadow = new(0, 0, .25), Midtone = new(0, 0, -.25), Overlap = 0 }).HasLightnessReversal(), "Missing reversal warning.");
Console.WriteLine($"PASS: {count:N0} numeric checks. Max pre-quantization lightness error {maxLightnessError:E3}; hue cross-product error {maxDirectionError:E3}.");
