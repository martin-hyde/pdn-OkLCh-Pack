using LightnessContrast.Core;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

int count = 0;
void Check(bool test, string name) { if (!test) throw new Exception(name); count++; }
void Near(double a, double b, double epsilon, string name) => Check(Math.Abs(a - b) <= epsilon, $"{name}: {a:R} vs {b:R}");
void Invalid(ToneSettings settings)
{
    bool rejected = false; try { _ = new ToneKernel(settings); } catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "Invalid settings accepted");
}
Invalid(new() { Mode = (ToneMode)2 }); Invalid(new() { Lightness = 101 }); Invalid(new() { Contrast = -101 });
foreach (double e in new[] { double.NaN, double.PositiveInfinity, -4.1, 4.1 }) Invalid(new() { Exposure = e });
var random = new Random(1248);
foreach (ToneMode mode in Enum.GetValues<ToneMode>())
{
    var neutral = new ToneKernel(new() { Mode = mode, Lightness = mode == ToneMode.RelativeLuminance ? 70 : 0, Exposure = mode == ToneMode.OklabLightness ? 3.2 : 0 });
    Check(neutral.IsIdentity, "Inactive brightness affected identity");
    for (int i = 0; i < 10000; i++)
    {
        byte[] source = new byte[4], output = new byte[4]; random.NextBytes(source);
        neutral.TransformPixel(source, output); Check(source.SequenceEqual(output), "Identity changed BGRA");
        neutral.TransformPixel(output, output); Check(source.SequenceEqual(output), "In-place identity changed BGRA");
    }
}
foreach (int c in new[] { -100, -50, 0, 50, 100 })
{
    var k = new ToneKernel(new() { Contrast = c }); double g = Math.Pow(2, 2 * c / 100d);
    Near(k.ToneLightness(.5), .5, 1e-15, "L pivot"); Near(k.ToneLuminance(.125), .125, 1e-15, "Y pivot");
    Near(k.ToneLightness(.55), .5 + .05 * g, 1e-15, "Contrast gain");
    for (int b = -100; b <= 100; b += 25)
    {
        var kernel = new ToneKernel(new() { Contrast = c, Lightness = b, Exposure = b / 25d });
        double lastL = -1, lastY = -1;
        for (int i = 0; i <= 1000; i++)
        {
            double x = i / 1000d, L = kernel.ToneLightness(x), Y = kernel.ToneLuminance(x);
            Near(L, Math.Clamp(.5 + g * (x - .5) + b / 100d, 0, 1), 1e-14, "L formula/order");
            Near(Y, Math.Clamp((.125 + g * (x - .125)) * Math.Pow(2, b / 25d), 0, 1), 1e-14, "Y formula/order");
            Check(L >= lastL && Y >= lastY, "Nonmonotonic tones"); lastL = L; lastY = Y;
        }
    }
}
// Contrast would exceed 1 before exposure. Clipping it early would give .25 instead of .40625.
Near(new ToneKernel(new() { Contrast = 50, Exposure = -2 }).ToneLuminance(.875), .40625, 1e-15, "Early Y clipping");
Near(new ToneKernel(new() { Contrast = 50, Lightness = -50 }).ToneLightness(.875), .75, 1e-15, "Early L clipping");
foreach (double e in new[] { -4d, -2, -1, 0, 1, 2, 4 })
{
    var k = new ToneKernel(new() { Mode = ToneMode.RelativeLuminance, Exposure = e });
    var black = k.TransformLinear(new(0, 0, 0)); Check(black == new Triple(0, 0, 0), "Exposure lifted black");
    var color = new Triple(.012, .025, .006); var result = k.TransformLinear(color); double g = Math.Pow(2, e);
    Near(result.X, color.X * g, 1e-14, "Exposure R gain"); Near(result.Y, color.Y * g, 1e-14, "Exposure G gain"); Near(result.Z, color.Z * g, 1e-14, "Exposure B gain");
    Near(k.ToneLuminance(.005) / k.ToneLuminance(.01), .5, 1e-14, "Exposure luminance ratio");
}
// Analytic gamut intersection must reach an RGB boundary, preserving luminance and displacement direction.
var scaled = new Triple(2, .15, .04); double target = ToneKernel.Luminance(scaled);
var mapped = ToneKernel.MapLuminance(scaled, target);
Near(ToneKernel.Luminance(mapped), target, 1e-14, "Constant-Y gamut map"); Near(mapped.X, 1, 1e-14, "Gamut map was not minimal");
Near((mapped.Y - target) / (scaled.Y - target), (mapped.Z - target) / (scaled.Z - target), 1e-14, "RGB displacement changed direction");
foreach (ToneMode mode in Enum.GetValues<ToneMode>())
foreach (int c in new[] { -100, -35, 0, 45, 100 })
foreach (int b in new[] { -100, -10, 0, 10, 100 })
{
    var k = new ToneKernel(new() { Mode = mode, Contrast = c, Lightness = b, Exposure = b / 25d });
    for (int i = 0; i < 500; i++)
    {
        var rgb = new Triple(random.NextDouble(), random.NextDouble(), random.NextDouble());
        var result = k.TransformLinear(rgb);
        Check(double.IsFinite(result.X + result.Y + result.Z) && result.X >= -1e-12 && result.X <= 1 + 1e-12 && result.Y >= -1e-12 && result.Y <= 1 + 1e-12 && result.Z >= -1e-12 && result.Z <= 1 + 1e-12, "Nonfinite/out-of-gamut RGB");
        if (mode == ToneMode.RelativeLuminance)
            Near(ToneKernel.Luminance(result), k.ToneLuminance(ToneKernel.Luminance(rgb)), 1e-12, "Target Y lost");
        else
        {
            var lab = ToLab(rgb.X, rgb.Y, rgb.Z); double L = k.ToneLightness(lab.X);
            var finalLab = ToLab(result.X, result.Y, result.Z);
            Near(finalLab.X, L, 4e-8, "Target L lost");
            if (L > 0 && L < 1)
            {
                double C = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
                Near((lab.Y * finalLab.Z - lab.Z * finalLab.Y) / C, 0, 1e-7, "Oklab hue drift");
                if (InGamut(ToRgb(L, lab.Y, lab.Z))) { Near(finalLab.Y, lab.Y, 1e-7, "In-gamut a changed"); Near(finalLab.Z, lab.Z, 1e-7, "In-gamut b changed"); }
            }
        }
        byte[] pixel = new byte[4], output = new byte[4]; random.NextBytes(pixel);
        if (i % 7 == 0) pixel[3] = 0;
        k.TransformPixel(pixel, output); Check(output[3] == pixel[3], "Alpha changed");
        if (pixel[3] == 0) Check(pixel.SequenceEqual(output), "Hidden RGB changed");
        var inPlace = (byte[])pixel.Clone(); k.TransformPixel(inPlace, inPlace); Check(inPlace.SequenceEqual(output), "In-place render differs");
    }
    int previous = -1;
    for (int i = 0; i < 256; i++)
    {
        byte[] pixel = [(byte)i, (byte)i, (byte)i, 127], output = new byte[4]; k.TransformPixel(pixel, output);
        Check(output[0] == output[1] && output[1] == output[2] && output[0] >= previous && output[3] == 127, "Gray ramp cast/reversal/alpha"); previous = output[0];
    }
}
// Uniform-L color wheel must remain uniform in L, even when chroma reduction is needed.
var wheelKernel = new ToneKernel(new() { Lightness = 10, Contrast = 35 });
for (int i = 0; i < 360; i++)
{
    double h = i * Math.PI / 180; var rgb = ToneKernel.MapOklab(.6, .15 * Math.Cos(h), .15 * Math.Sin(h));
    var result = wheelKernel.TransformLinear(rgb);
    Near(ToLab(result.X, result.Y, result.Z).X, wheelKernel.ToneLightness(.6), 1e-7, "Color wheel L varied");
}
Console.WriteLine($"PASS: {count:N0} numeric checks: formulas/order, pivots, monotonicity, exposure, gamut and color preservation, gray ramps, identity, in-place BGRA, alpha, hidden RGB, validation.");
