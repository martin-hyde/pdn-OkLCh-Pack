using System.Collections.Immutable;
using System.Text.Json;
using OkCurves.Core;
using PerceptualColor;

int checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
void Reject(Action action, string message)
{
    try { action(); } catch (Exception e) when (e is ArgumentException or JsonException) { checks++; return; }
    throw new Exception(message);
}
Curve Make(params CurvePoint[] points) => new(points.ToImmutableArray());
var random = new Random(710);
foreach (var map in Enum.GetValues<TransferMap>())
{
    var settings = CurvesSettings.Identity(map); settings.Validate(); var kernel = new CurvesKernel(settings);
    Check(settings.IsIdentity, "Neutral map not recognized.");
    for (int i = 0; i < 1000; i++)
    {
        byte[] pixel = new byte[4]; random.NextBytes(pixel); byte[] output = new byte[4];
        kernel.TransformPixel(pixel, output); Check(pixel.SequenceEqual(output), $"Identity bytes changed: {map}");
    }
    foreach (var mode in Enum.GetValues<CurveInterpolation>())
    {
        var curve = settings.First.WithInterpolation(mode);
        var evaluator = new CurveEvaluator(curve, MapInfo.For(map).Periodic);
        for (int i = 0; i <= 100; i++) Check(Math.Abs(evaluator.Evaluate(i / 100d) - MapInfo.For(map).Neutral(i / 100d)) < 1e-12, "Identity interpolation changed.");
    }
    var preset = Presets.Deserialize(Presets.Serialize("Test preset", settings));
    Check(preset.Settings.IsIdentity && preset.Settings.Map == map, "Preset identity round trip failed.");
}

// Non-monotonic automatic BÃƒÂ©ziers may turn but cannot overshoot their knots.
for (int test = 0; test < 200; test++)
{
    var points = Enumerable.Range(0, 12).Select(i => new CurvePoint(i / 11d, random.NextDouble())).ToImmutableArray();
    var curve = new Curve(points); var evaluator = new CurveEvaluator(curve, false);
    for (int segment = 0; segment < points.Length - 1; segment++) for (int sample = 0; sample <= 20; sample++)
    {
        double x = points[segment].X + sample / 20d * (points[segment + 1].X - points[segment].X);
        double y = evaluator.Evaluate(x);
        Check(y >= Math.Min(points[segment].Y, points[segment + 1].Y) - 1e-12 && y <= Math.Max(points[segment].Y, points[segment + 1].Y) + 1e-12, "Automatic BÃƒÂ©zier overshot a segment.");
    }
}
var wave = Make(new(0, .4), new(.08, .7), new(.3, .1), new(.75, .2), new(1, .4));
var periodic = new CurveEvaluator(wave, true);
Check(periodic.Tangent(0) == periodic.Tangent(wave.Points.Length - 1), "Hue seam slopes differ.");
double epsilon = 1e-7;
Check(Math.Abs((periodic.Evaluate(epsilon) - periodic.Evaluate(0)) / epsilon -
    (periodic.Evaluate(1) - periodic.Evaluate(1 - epsilon)) / epsilon) < 1e-4, "Hue derivative is discontinuous.");
var periodicLut = new CurveLut(wave, true);
Check(Math.Abs(periodicLut.Evaluate(-.1) - periodicLut.Evaluate(.9)) < 1e-12, "Circular lookup did not wrap.");
double maxError = 0;
for (int i = 0; i < 10000; i++)
{
    double x = random.NextDouble(); maxError = Math.Max(maxError, Math.Abs(periodic.Evaluate(x) - periodicLut.Evaluate(x)));
}
Check(maxError < .00002, "LUT error too high.");
var tight = Make(new(0, 0), new(.50001, .1), new(.50001 + Curve.MinimumGap, .9), new(.7, .2), new(1, 1));
var tightEvaluator = new CurveEvaluator(tight, false); var tightLut = new CurveLut(tight, false);
for (int i = 0; i <= 10000; i++)
{
    double x = .49 + i / 10000d * .03;
    Check(Math.Abs(tightEvaluator.Evaluate(x) - tightLut.Evaluate(x)) < .00002, "LUT lost a closely spaced curve segment.");
}
var linear = new CurveLut(Make(new(0, 0), new(.5, 1), new(1, 0)).WithInterpolation(CurveInterpolation.Linear), false);
Check(Math.Abs(linear.Evaluate(.25) - .5) < 1e-12, "Linear interpolation incorrect.");

var chroma = Curve.Identity(TransferMap.ChromaToChroma).Move(0, .5, .9, TransferMap.ChromaToChroma);
Check(chroma.Points[0] == new CurvePoint(0, 0), "Chroma origin unlocked.");
var moved = wave.Move(0, .3, .8, TransferMap.HueToChroma, .1); moved.Validate(TransferMap.HueToChroma);
Check(moved.Points[0].Y == moved.Points[^1].Y && moved.Points[0].Slope == moved.Points[^1].Slope, "Hue endpoints unlinked.");
var ordered = Make(new(0, 0), new(.5, .5), new(1, 1)).Move(1, 1, .1, TransferMap.LightnessToLightness);
ordered.Validate(TransferMap.LightnessToLightness);
Check(ordered.Points[1].X < 1 && ordered.Delete(0).Points.Length == 3, "Endpoint constraints failed.");
var drawn = Curve.Identity(TransferMap.LightnessToLightness).Pencil(.2, .8, .8, .2, TransferMap.LightnessToLightness);
drawn = drawn.Pencil(.8, .2, .4, .7, TransferMap.LightnessToLightness); drawn.Validate(TransferMap.LightnessToLightness);
Check(drawn.Points.Length == 257 && Math.Abs(new CurveEvaluator(drawn, false).Evaluate(.4) - .7) < .01, "Pencil backtracking failed.");
Check(new CurveEvaluator(drawn, false).Evaluate(.1) < .11, "Pencil changed untraversed curve.");
var hueDrawn = wave.Pencil(.9, .6, 1, .8, TransferMap.HueToChroma); hueDrawn.Validate(TransferMap.HueToChroma);

foreach (var map in Enum.GetValues<TransferMap>())
{
    var curve = MapInfo.For(map).Diagonal ? Make(new(0, 0), new(.45, .75), new(1, 1)) : Make(new(0, .7), new(.5, .3), new(1, .7));
    var settings = CurvesSettings.Identity(map) with { First = curve };
    var kernel = new CurvesKernel(settings);
    foreach (bool relative in new[] { false, true })
    {
        kernel = new(settings with { GamutRelative = relative });
        for (int i = 0; i < 1000; i++)
        {
            byte[] pixel = new byte[4]; random.NextBytes(pixel); byte[] output = new byte[4];
            kernel.TransformPixel(pixel, output);
            Check(output[3] == pixel[3] && (pixel[3] != 0 || output.SequenceEqual(pixel)), "Alpha or transparent RGB changed.");
            var rgb = kernel.Transform(pixel[2] / 255d, pixel[1] / 255d, pixel[0] / 255d);
            Check(double.IsFinite(rgb.X) && double.IsFinite(rgb.Y) && double.IsFinite(rgb.Z) && rgb.X >= 0 && rgb.X <= 1 && rgb.Y >= 0 && rgb.Y <= 1 && rgb.Z >= 0 && rgb.Z <= 1, "Out-of-gamut or nonfinite output.");
        }
    }
    if (map != TransferMap.OpponentChannels) for (int gray = 0; gray < 256; gray++)
    {
        byte[] input = [(byte)gray, (byte)gray, (byte)gray, 255], output = new byte[4];
        kernel.TransformPixel(input, output); Check(output[0] == output[1] && output[1] == output[2], "A curve colorized gray.");
    }
    var restored = Presets.Deserialize(Presets.Serialize("Nonneutral", settings));
    Check(restored.Settings.First.Points.SequenceEqual(settings.First.Points), "Nonneutral preset knots changed.");
}
var tint = new CurvesKernel(CurvesSettings.Identity(TransferMap.OpponentChannels) with { First = Make(new(0, .1), new(1, 1)) });
var tinted = tint.Transform(.5, .5, .5); Check(Math.Abs(tinted.X - tinted.Y) > .01, "Opponent channels did not tint neutral pixels.");
var desaturate = new CurvesKernel(CurvesSettings.Identity(TransferMap.HueToChroma) with { First = Make(new(0, 0), new(1, 0)) });
var desaturated = desaturate.Transform(1, 0, 0); Check(Math.Abs(desaturated.X - desaturated.Y) < 1e-12 && Math.Abs(desaturated.Y - desaturated.Z) < 1e-12, "Hue chroma 0Ãƒâ€” failed.");
Check(CurvesKernel.NeutralGate(0) == 0 && CurvesKernel.NeutralGate(.02) == 1, "Neutral gate incorrect.");

// Check actual component operations on an in-gamut color, where no boundary
// fitting can hide a wrong map scale or a source/target coordinate mix-up.
Triple Encoded(double l, double c, double hue)
{
    var linearRgb = ColorConversion.ToRgb(l, c * Math.Cos(hue * Math.PI / 180), c * Math.Sin(hue * Math.PI / 180));
    return new(ColorConversion.Encode(linearRgb.X), ColorConversion.Encode(linearRgb.Y), ColorConversion.Encode(linearRgb.Z));
}
Triple Lab(Triple rgb) => ColorConversion.ToLab(ColorConversion.Decode(rgb.X), ColorConversion.Decode(rgb.Y), ColorConversion.Decode(rgb.Z));
double Chroma(Triple lab) => Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
var sourceRgb = Encoded(.6, .04, 80);
foreach (var entry in new[]
{
    (TransferMap.HueToHue, .75, .6, .04, 170d),
    (TransferMap.HueToChroma, .75, .6, .06, 80d),
    (TransferMap.HueToLightness, .6, .7, .04, 80d),
    (TransferMap.LightnessToChroma, .75, .6, .06, 80d),
    (TransferMap.LightnessToHue, .75, .6, .04, 170d),
    (TransferMap.ChromaToLightness, .6, .7, .04, 80d),
    (TransferMap.ChromaToHue, .75, .6, .04, 170d),
    (TransferMap.LightnessToLightness, .7, .7, .04, 80d)
})
{
    var kernel = new CurvesKernel(CurvesSettings.Identity(entry.Item1) with { First = Make(new(0, entry.Item2), new(1, entry.Item2)) });
    var lab = Lab(kernel.Transform(sourceRgb.X, sourceRgb.Y, sourceRgb.Z));
    double angle = CurvesKernel.Wrap(Math.Atan2(lab.Z, lab.Y) * 180 / Math.PI);
    Check(Math.Abs(lab.X - entry.Item3) < 1e-7 && Math.Abs(Chroma(lab) - entry.Item4) < 1e-7 && Math.Abs(angle - entry.Item5) < .001, $"Incorrect component mapping: {entry.Item1}");
}
var boostChroma = new CurvesKernel(CurvesSettings.Identity(TransferMap.ChromaToChroma) with { First = Make(new(0, 0), new(.5, 1), new(1, 1)).WithInterpolation(CurveInterpolation.Linear) });
Check(Math.Abs(Chroma(Lab(boostChroma.Transform(sourceRgb.X, sourceRgb.Y, sourceRgb.Z))) - .08) < 1e-7, "Direct chroma range or evaluation incorrect.");
foreach (var map in new[] { TransferMap.HueToHue, TransferMap.HueToChroma, TransferMap.HueToLightness, TransferMap.LightnessToHue, TransferMap.ChromaToHue })
{
    var kernel = new CurvesKernel(CurvesSettings.Identity(map) with { First = Make(new(0, .8), new(1, .8)) });
    for (int gray = 0; gray < 256; gray++)
    {
        byte[] input = [(byte)gray, (byte)gray, (byte)gray, 255], output = new byte[4];
        kernel.TransformPixel(input, output); Check(input.SequenceEqual(output), $"Hue/multiplier map changed gray: {map}");
    }
}

var manual = Make(new(0, 0), new(.5, .6, .4), new(1, 1));
var serialized = Presets.Serialize("Manual tangent", new() { First = manual.WithInterpolation(CurveInterpolation.Linear) });
var roundtrip = Presets.Deserialize(serialized);
Check(roundtrip.Settings.First.Points[1].Slope == .4 && roundtrip.Settings.First.Interpolation == CurveInterpolation.Linear, "Preset lost tangent or interpolation.");
Reject(() => Presets.Deserialize(serialized.Replace("\"Version\": 1", "\"Version\": 200")), "Accepted unknown preset version.");
Reject(() => Presets.Deserialize(serialized.Replace("\"Linear\"", "\"Bogus\"")), "Accepted unknown interpolation.");
Reject(() => Presets.Deserialize("{\"Version\":1,\"Name\":\"x\",\"Settings\":null}"), "Accepted missing settings.");
Reject(() => Presets.Serialize(" ", new()), "Accepted blank preset name.");
Reject(() => Make(new(0, 0), new(0, 1), new(1, 1)).Validate(TransferMap.LightnessToLightness), "Accepted duplicate x.");
Reject(() => Make(new(0, 0), new(.5, double.NaN), new(1, 1)).Validate(TransferMap.LightnessToLightness), "Accepted NaN.");
Reject(() => Make(new(0, .3), new(1, .4)).Validate(TransferMap.HueToHue), "Accepted broken hue seam.");
var histogram = InputHistogram.Calculate([0, 0, 0, 255, 128, 128, 128, 128, 0, 0, 255, 0, 0, 255, 0, 255], [255, 128, 255, 0], CancellationToken.None);
Check(Math.Abs(histogram.Weight - (1 + Math.Pow(128d / 255, 2))) < 1e-12, "Histogram ignored selection or alpha weights.");
Check(histogram.Channels[4].Sum() == 0, "Neutral or transparent pixels polluted hue histogram.");
byte[] histogramPixels = new byte[1024 * 4], histogramMask = new byte[1024];
random.NextBytes(histogramPixels); random.NextBytes(histogramMask);
byte[] savedHistogramPixels = (byte[])histogramPixels.Clone();
foreach (var map in Enum.GetValues<TransferMap>())
{
    var curve = MapInfo.For(map).Diagonal ? Make(new(0, 0), new(.5, .8), new(1, 1)) : Make(new(0, .7), new(1, .7));
    var kernel = new CurvesKernel(CurvesSettings.Identity(map) with { First = curve });
    byte[] rendered = new byte[histogramPixels.Length];
    for (int i = 0; i < rendered.Length; i += 4) kernel.TransformPixel(histogramPixels.AsSpan(i, 4), rendered.AsSpan(i, 4));
    var expected = InputHistogram.Calculate(rendered, histogramMask, CancellationToken.None);
    var actual = InputHistogram.Calculate(histogramPixels, histogramMask, CancellationToken.None, kernel);
    Check(expected.Weight == actual.Weight, "Result histogram changed alpha/selection weighting.");
    for (int channel = 0; channel < 5; channel++) Check(expected.Channels[channel].SequenceEqual(actual.Channels[channel]), $"Result histogram differs from rendered pixels: {map}, {channel}.");
}
Check(histogramPixels.SequenceEqual(savedHistogramPixels), "Result histogram modified the original source.");
var identityResult = InputHistogram.Calculate(histogramPixels, histogramMask, CancellationToken.None, new CurvesKernel(new()));
var sourceResult = InputHistogram.Calculate(histogramPixels, histogramMask, CancellationToken.None);
for (int channel = 0; channel < 5; channel++) Check(identityResult.Channels[channel].SequenceEqual(sourceResult.Channels[channel]), "Identity changed result histogram.");
using var cancel = new CancellationTokenSource(); cancel.Cancel();
try { InputHistogram.Calculate([0, 0, 0, 255], [255], cancel.Token); throw new Exception("Histogram ignored cancellation."); }
catch (OperationCanceledException) { checks++; }
try { InputHistogram.Calculate(histogramPixels, histogramMask, cancel.Token, new CurvesKernel(new())); throw new Exception("Result histogram ignored cancellation."); }
catch (OperationCanceledException) { checks++; }

// Float capture keeps sub-byte values, extended range, and selection/alpha weights.
float[] floatPixels = [-.1f, .3f, 1.2f, 1, .12345f, .12345f, .12345f, .5f, 1, 0, 0, 0];
byte[] floatMask = [255, 128, 255];
float[] linearPixels = (float[])floatPixels.Clone();
for (int i = 0; i < linearPixels.Length; i += 4)
    for (int channel = 0; channel < 3; channel++) linearPixels[i + channel] = (float)ColorConversion.Decode(linearPixels[i + channel]);
var linearInput = InputHistogram.CalculateLinear(linearPixels, floatMask, CancellationToken.None);
Check(Math.Abs(linearInput.Weight - (1 + .5 * 128 / 255)) < 1e-12, "Float histogram selection/alpha weighting");
var linearIdentity = InputHistogram.CalculateLinear(linearPixels, floatMask, CancellationToken.None, new CurvesKernel(new()));
for (int channel = 0; channel < 5; channel++)
    Check(linearInput.Channels[channel].SequenceEqual(linearIdentity.Channels[channel]), "Linear float identity changed a histogram.");
try { InputHistogram.CalculateLinear(linearPixels, floatMask, cancel.Token); throw new Exception("Float histogram ignored cancellation."); }
catch (OperationCanceledException) { checks++; }

var p3Red = new Triple(ColorConversion.Encode(1.2249401763), ColorConversion.Encode(-.0420569547), ColorConversion.Encode(-.0196375546));
var p3Curve = new CurvesSettings { First = Make(new(0, 0), new(.5, .501), new(1, 1)) };
var p3Mapped = new CurvesKernel(p3Curve, displayP3: true).Transform(p3Red.X, p3Red.Y, p3Red.Z);
Check(p3Mapped.X > 1 && p3Mapped.Y < 0, "The P3 output estimate clipped a P3-only color to sRGB.");
Console.WriteLine($"PASS: {checks:N0} numeric, interpolation, seam, pencil, preset, gamut, identity, alpha and histogram checks. Maximum sampled LUT error: {maxError:G5}.");
