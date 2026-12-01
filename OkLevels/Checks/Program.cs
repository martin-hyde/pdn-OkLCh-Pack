using PerceptualColor;
using OkLevels.Core;
using System.Diagnostics;

int checks = 0;
void Check(bool pass, string name) { checks++; if (!pass) throw new Exception(name); }
var random = new Random(57183);
foreach (var mode in Enum.GetValues<ColorMode>())
{
    var neutral = new LevelsSettings { Mode = mode };
    for (int i = 0; i < 10000; i++)
    {
        byte[] pixel = new byte[4]; random.NextBytes(pixel); byte[] output = new byte[4];
        ColorMath.TransformPixel(pixel, output, neutral);
        Check(pixel.SequenceEqual(output), "Neutral identity, including hidden RGB");
    }
}
foreach (double p in new[] { .01, .05, .25, .5, .9, .99 })
foreach (double gs in new[] { .1, .25, 1, 3, 10 })
foreach (double gh in new[] { .1, .25, 1, 3, 10 })
{
    double last = -1;
    for (int i = 0; i <= 10000; i++)
    {
        double x = i / 10000d, y = ToneCurve.Split(x, p, gs, gh);
        Check(double.IsFinite(y) && y >= last - 1e-12 && y >= 0 && y <= 1, "Split gamma is finite, monotonic and bounded");
        last = y;
    }
    Check(Math.Abs(ToneCurve.Split(p, p, gs, gh) - p) < 1e-12, "Split pivot preserved");
}
foreach (double toe in new[] { 0d, .1, .5, 1 })
foreach (double shoulder in new[] { 0d, .1, .5, 1 })
{
    var s = new LevelsSettings { InputBlack = .2, InputWhite = .8, ShadowSoftness = toe, HighlightSoftness = shoulder };
    double last = -1;
    for (int i = 0; i <= 10000; i++)
    {
        double y = ToneCurve.Map(i / 10000d, s);
        Check(y >= last - 1e-12 && y >= 0 && y <= 1, "Soft clipping monotonic"); last = y;
    }
}
foreach (var chroma in Enum.GetValues<ChromaMode>())
foreach (double gamma in new[] { .1, .5, 1d, 2, 10 })
{
    var s = new LevelsSettings { Gamma = gamma, Chroma = chroma };
    double last = -1;
    for (int i = 0; i < 256; i++)
    {
        var rgb = ColorMath.Transform(i / 255d, i / 255d, i / 255d, s);
        Check(Math.Abs(rgb.X - rgb.Y) < 1e-12 && Math.Abs(rgb.Y - rgb.Z) < 1e-12 && rgb.X >= last, "Gray stays neutral and ordered"); last = rgb.X;
    }
    for (int i = 0; i < 1000; i++)
    {
        double r = random.NextDouble(), g = random.NextDouble(), b = random.NextDouble();
        var rgb = ColorMath.Transform(r, g, b, s);
        Check(ColorConversion.InGamut(rgb), "Mapped colors in encoded gamut");
        var before = ColorConversion.ToLab(ColorConversion.Decode(r), ColorConversion.Decode(g), ColorConversion.Decode(b));
        var after = ColorConversion.ToLab(ColorConversion.Decode(rgb.X), ColorConversion.Decode(rgb.Y), ColorConversion.Decode(rgb.Z));
        double ca = Math.Sqrt(before.Y * before.Y + before.Z * before.Z), cb = Math.Sqrt(after.Y * after.Y + after.Z * after.Z);
        if (ca > .0001 && cb > .0001)
            Check(Math.Abs((before.Y * after.Z - before.Z * after.Y) / (ca * cb)) < .0001, "Oklab hue preserved before quantization");
    }
}
var rgbSettings = new LevelsSettings { Mode = ColorMode.Rgb, InputBlack = .1, InputWhite = .9, OutputBlack = .05, OutputWhite = .95, Gamma = 2.2, Green = false };
for (int i = 0; i < 256; i++)
{
    double x = i / 255d;
    var c = ColorMath.Transform(x, x, x, rgbSettings);
    double expected = .05 + .9 * Math.Pow(Math.Clamp((x - .1) / .8, 0, 1), 1 / 2.2);
    Check(Math.Abs(c.X - expected) < 1e-12 && c.Y == x, "Conventional formula and disabled channel pass-through");
}
byte[] transparentPixel = [1, 100, 250, 0], rendered = new byte[4];
ColorMath.TransformPixel(transparentPixel, rendered, rgbSettings);
Check(transparentPixel.SequenceEqual(rendered), "Transparent hidden RGB preserved");
for (int a = 0; a < 256; a++)
{
    ColorMath.TransformPixel([25, 100, 240, (byte)a], rendered, rgbSettings);
    Check(rendered[3] == a, "Alpha preserved");
}
var empty = new Histogram(ColorMode.Oklab);
Check(empty.Auto(new(), new()).IsIdentity, "Empty Auto neutral");
var flat = new Histogram(ColorMode.Oklab); flat.Add(.5, .5, .5, 1);
Check(flat.Auto(new(), new()).IsIdentity, "Flat Auto neutral");
var distribution = new Histogram(ColorMode.Rgb);
for (int i = 20; i <= 200; i++) distribution.Add(i / 255d, i / 255d, i / 255d, 1);
var auto = distribution.Auto(new() { Mode = ColorMode.Rgb, Gamma = 2, OutputBlack = .1 }, new());
Check(auto.InputBlack > .07 && auto.InputWhite < .8 && auto.Gamma == 2 && auto.OutputBlack == .1, "Auto endpoints only");
bool invalid = false; try { new LevelsSettings { InputBlack = 1 }.Validate(); } catch (ArgumentException) { invalid = true; }
Check(invalid, "Reject coincident endpoints");
Console.WriteLine($"PASS: {checks:N0} assertions (identity, tonal monotonicity, hue/gamut, channels, transparency, Auto).");
