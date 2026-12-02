using OkBW.Core;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

int count = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
void Near(double a, double b, double tolerance, string message) => Check(Math.Abs(a - b) <= tolerance, $"{message}: {a:R} vs {b:R}");
Triple Lab(double L, double C, double h) => new(L, C * Math.Cos(h * Math.PI / 180), C * Math.Sin(h * Math.PI / 180));
void Invalid(BwSettings s)
{
    bool rejected = false; try { _ = new BwKernel(s); } catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "Invalid settings accepted");
}
Invalid(new() { Lightness = 101 }); Invalid(new() { Contrast = -101 }); Invalid(new() { Chroma = 101 }); Invalid(new() { Filter = (FilterPreset)7 });
for (int i = 0; i < 8; i++) Invalid(new() { Hues = default(HueWeights).With(i, -101) });
var neutral = new BwKernel(new()); Check(!neutral.IsIdentity, "Default was incorrectly treated as passthrough");
byte[] red = [0, 0, 255, 255], gray = new byte[4]; neutral.TransformPixel(red, gray);
Check(gray[0] == gray[1] && gray[1] == gray[2] && !red.SequenceEqual(gray), "Default failed to convert color");
var random = new Random(7482);
foreach (var settings in new[] { new BwSettings(), new BwSettings { Hues = new(100, -100, 100, -100, 100, -100, 100, -100), Chroma = 100 }, new BwSettings { Hues = new(-100, 100, -100, 100, -100, 100, -100, 100), Chroma = -100 } })
for (int i = 0; i <= 255; i++)
for (int alpha = 0; alpha <= 255; alpha++)
{
    var k = new BwKernel(settings); byte[] source = [(byte)i, (byte)i, (byte)i, (byte)alpha], output = new byte[4];
    k.TransformPixel(source, output); Check(output.SequenceEqual(source), "Neutral ramp/alpha changed under color weights");
}
// At each anchor, its slider alone contributes its value; exactly adjacent intervals blend.
for (int index = 0; index < 8; index++)
{
    var k = new BwKernel(new BwSettings().WithHue(index, 80));
    for (int j = 0; j < 8; j++)
    {
        Near(k.HueWeight(HueAnchors.Angle(j)), index == j ? .8 : 0, 1e-14, "Anchor value");
        Near(k.TargetLightness(Lab(.4, .1, HueAnchors.Angle(j))), index == j ? .6 : .4, 1e-14, "Anchor contribution");
        double mid = (HueAnchors.Angle(j) + HueAnchors.Angle(j + 1)) / 2;
        Near(k.HueWeight(mid), index == j || index == (j + 1) % 8 ? .4 : 0, 1e-14, "Adjacent midpoint contribution");
    }
    double step = .001;
    double leftSlope = (k.HueWeight(0) - k.HueWeight(-step)) / step;
    double rightSlope = (k.HueWeight(step) - k.HueWeight(0)) / step;
    Near(leftSlope, rightSlope, 3e-6, "Hue seam slope");
    Near(k.HueWeight(0), k.HueWeight(360), 1e-15, "Hue seam value");
    for (int j = 0; j < 8; j++)
    {
        double h = HueAnchors.Angle(j);
        Near((k.HueWeight(h) - k.HueWeight(h - step)) / step, 0, 4e-6, "Anchor left slope");
        Near((k.HueWeight(h + step) - k.HueWeight(h)) / step, 0, 4e-6, "Anchor right slope");
    }
    for (int angle = -720; angle <= 720; angle++)
    {
        double weight = k.HueWeight(angle);
        Check(weight >= 0 && weight <= .8, "Hue interpolation overshot");
        Near(weight, k.HueWeight(angle + 360), 1e-14, "Hue weighting not periodic");
    }
}
var equal = new BwKernel(new() { Hues = new(50, 50, 50, 50, 50, 50, 50, 50) });
for (int h = 0; h <= 360; h++)
{
    Near(equal.HueWeight(h), .5, 1e-15, "Equal weights not constant");
    for (int c = 0; c <= 100; c++)
    {
        double C = c / 1000d;
        double t = Math.Clamp((C - .005) / .075, 0, 1);
        Near(equal.TargetLightness(Lab(.5, C, h)), .5 + .125 * t * t * (3 - 2 * t), 1e-14, "Chroma gate");
    }
}
Near(BwKernel.HueGate(.005), 0, 0, "Low gate threshold"); Near(BwKernel.HueGate(.08), 1, 1e-15, "High gate threshold");
Near(equal.TargetLightness(Lab(.5, .005, 25)), .5, 1e-15, "Near neutral affected by hue");
foreach (int sign in new[] { -100, 100 })
{
    var k = new BwKernel(new() { Chroma = sign }); double previous = .5;
    for (int i = 0; i <= 500; i++)
    {
        double C = i / 1000d, value = k.TargetLightness(Lab(.5, C, 170));
        Near(value, .5 + sign / 100d * Math.Min(C, .25), 1e-14, "Absolute chroma weighting/plateau");
        Check(sign > 0 ? value >= previous - 1e-15 : value <= previous + 1e-15, "Chroma response not monotonic"); previous = value;
    }
}
// Values beyond 1 must survive until contrast and global lightness are applied.
var combined = new BwKernel(new() { Hues = new(100), Chroma = 100, Lightness = -20, Contrast = -100 });
Near(combined.TargetLightness(Lab(.9, .25, 25)), .525, 1e-14, "Weighted L clamped too early / wrong operation order");
foreach (int c in new[] { -100, -50, 0, 50, 100 }) Near(new BwKernel(new() { Contrast = c }).TargetLightness(new(.5, 0, 0)), .5, 0, "Contrast pivot");
var baseSettings = new BwSettings { Lightness = 17, Contrast = -34, Chroma = 53 };
var expectedPresets = new HueWeights[] { default, new(10,15,20,5,-15,-30,-20,-5), new(25,35,20,-10,-35,-50,-30,0), new(45,25,5,-30,-60,-65,-35,15), new(-35,-20,10,40,15,-10,-25,-35), new(-35,-45,-40,-15,20,40,25,-5) };
for (int i = 0; i < 6; i++)
{
    var s = baseSettings.WithFilter((FilterPreset)i);
    Check(s.Hues == expectedPresets[i] && s.Lightness == 17 && s.Contrast == -34 && s.Chroma == 53, "Preset values/global settings");
    var custom = s.WithHue(3, 41); Check(custom.Filter == FilterPreset.Custom && custom.Hues.Green == 41, "Manual hue did not select Custom");
    Check(custom.WithFilter(FilterPreset.Custom).Hues == custom.Hues, "Custom erased weights");
    Check(custom.WithFilter(FilterPreset.None).Hues.IsZero && custom.WithFilter(FilterPreset.None).Chroma == 53, "None changed global settings");
}
// Independent scalar reference, including unequal hue intervals and a single final clamp.
double Reference(Triple lab, BwSettings s)
{
    double C = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z), hue = Math.Atan2(lab.Z, lab.Y) * 180 / Math.PI;
    hue = (hue + 360) % 360; if (hue < 25) hue += 360;
    double[] anchors = [25,55,100,145,195,255,290,335,385];
    int index = Enumerable.Range(0,8).First(i => hue <= anchors[i+1]);
    double t = (hue - anchors[index]) / (anchors[index+1] - anchors[index]);
    double blend = t*t*(3-2*t), w = ((1-blend)*s.Hues.At(index) + blend*s.Hues.At((index+1)%8))/100;
    double gate = Math.Clamp((C-.005)/.075,0,1); gate = gate*gate*(3-2*gate);
    double weighted = lab.X + .25*w*gate + .25*s.Chroma/100d*Math.Clamp(C/.25,0,1);
    return Math.Clamp(.5 + Math.Pow(2, 2*s.Contrast/100d)*(weighted-.5) + s.Lightness/100d,0,1);
}
var allSettings = new List<BwSettings> { new() };
for (int i = 0; i < 6; i++) allSettings.Add(new BwSettings().WithFilter((FilterPreset)i));
for (int i = 0; i < 30; i++)
{
    HueWeights hues = default; for (int j = 0; j < 8; j++) hues = hues.With(j, random.Next(-100,101));
    allSettings.Add(new() { Hues = hues, Chroma = random.Next(-100,101), Contrast = random.Next(-100,101), Lightness = random.Next(-100,101) });
}
allSettings.Add(new() { Hues = new(100,100,100,100,100,100,100,100), Chroma = 100, Contrast = 100, Lightness = 100 });
allSettings.Add(new() { Hues = new(-100,-100,-100,-100,-100,-100,-100,-100), Chroma = -100, Contrast = -100, Lightness = -100 });
foreach (var s in allSettings)
{
    var k = new BwKernel(s);
    for (int i = 0; i < 2500; i++)
    {
        byte[] input = new byte[4], output = new byte[4]; random.NextBytes(input); k.TransformPixel(input,output);
        Check(output[3] == input[3], "Alpha changed");
        if (input[3] == 0) Check(input.SequenceEqual(output), "Hidden RGB changed");
        else
        {
            var lab = ToLab(Linear[input[2]],Linear[input[1]],Linear[input[0]]);
            Near(k.TargetLightness(lab), Reference(lab,s), 1e-12, "Reference lightness mismatch");
            double L = Reference(lab,s); byte expected = Byte(Encode(L*L*L));
            Check(output[0] == output[1] && output[1] == output[2] && Math.Abs(output[0]-expected) <= 1, "Non-neutral/incorrect quantization");
        }
        var inplace = (byte[])input.Clone(); k.TransformPixel(inplace,inplace); Check(inplace.SequenceEqual(output), "In-place render mismatch");
    }
    // All source gray codes remain neutral and monotonic for every global setting.
    int previous = -1;
    for (int i = 0; i < 256; i++)
    {
        byte[] input = [(byte)i,(byte)i,(byte)i,127], output = new byte[4]; k.TransformPixel(input,output);
        Check(output[0] == output[1] && output[1] == output[2] && output[0] >= previous && output[3] == 127, "Gray ramp cast/reversal"); previous = output[0];
    }
}
// A quantized, in-gamut constant-L wheel remains within its own source L's quantization bin.
int minGray=255,maxGray=0;
for (int h = 0; h < 360; h++)
{
    var lab = Lab(.65,.07,h); var rgb = ToRgb(lab.X,lab.Y,lab.Z); Check(InGamut(rgb), "Wheel input gamut");
    byte[] input = [Byte(Encode(rgb.Z)),Byte(Encode(rgb.Y)),Byte(Encode(rgb.X)),255], output = new byte[4]; neutral.TransformPixel(input,output);
    var original = ToLab(Linear[input[2]],Linear[input[1]],Linear[input[0]]);
    Near(Math.Cbrt(Linear[output[0]]), original.X, .002, "Default source L preservation");
    minGray=Math.Min(minGray,output[0]); maxGray=Math.Max(maxGray,output[0]);
}
Check(maxGray-minGray <= 1, "Uniform-L wheel shows systematic hue variation");
Console.WriteLine($"PASS: {count:N0} numeric checks: grayscale/default distinction, exact neutral ramps at all alpha values, anchors and hue locality, periodic values/slopes, near-neutral gate, chroma monotonicity, presets, single-clamp operation order, independent reference, extremes and quantization.");
