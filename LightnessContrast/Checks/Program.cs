using LightnessContrast.Core;

foreach (var settings in new[]
{
    new ToneSettings { Mode = (ToneMode)99 },
    new ToneSettings { Lightness = 101 },
    new ToneSettings { Contrast = -101 },
    new ToneSettings { Exposure = double.NaN },
    new ToneSettings { Exposure = 4.1 }
})
{
    try { settings.Validated(); }
    catch (ArgumentOutOfRangeException) { continue; }
    throw new Exception($"Invalid settings accepted: {settings}");
}

if (!new ToneSettings { Exposure = 4 }.IsIdentity ||
    !new ToneSettings { Mode = ToneMode.RelativeLuminance, Lightness = 100 }.IsIdentity ||
    new ToneSettings { Contrast = 1 }.IsIdentity)
    throw new Exception("Tone mode identity settings are incorrect.");

Console.WriteLine("PASS: Lightness / Contrast settings validation and mode identity.");
