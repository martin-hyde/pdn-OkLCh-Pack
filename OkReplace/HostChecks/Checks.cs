extern alias Transparency;

using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using PerceptualColor;
using TransparencyGpu = Transparency::OkTransparency.OkTransparencyGpu;
using TransparencySettings = Transparency::OkTransparency.TransparencySettings;
using Triple = PerceptualColor.Triple;

namespace OkReplace;

internal static class Checks
{
    internal static void Run()
    {
        CheckDialog();
        CheckGpu();
    }

    private static unsafe void CheckGpu()
    {
        using var plugin = new ReplaceEffect();
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var bitmap = imaging.CreateBitmap<ColorPrgba128Float>(1, 1);
        using var dc = factory.CreateBitmapDeviceContext(bitmap, DeviceContextProperties.Default);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        using var replace = dc.CreateEffect(OkReplaceGpu.Register(dc));
        using var transparency = dc.CreateEffect(TransparencyGpu.Register(dc));

        ColorPrgba128Float Render(IDeviceEffect effect, Triple rgb, float alpha)
        {
            var pixel = new ColorRgba128Float((float)rgb.X, (float)rgb.Y, (float)rgb.Z, alpha).ToPremultiplied();
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPrgba128Float>(&pixel, 1, 1, 16));
            using var source = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, source);
            using var output = new PremultiplyEffect(dc, effect);
            effect.SetInput(0, straight);
            dc.BeginDraw();
            dc.Clear(null);
            dc.DrawImage(output);
            dc.EndDraw();
            ColorPrgba128Float result = default;
            bitmap.CopyPixels(new RegionPtr<ColorPrgba128Float>(&result, 1, 1, 16));
            return result;
        }

        Triple CheckResult(ReplaceSettings settings, Triple input, float alpha = .5f, int displayP3 = 0)
        {
            OkReplaceGpu.SetSettings(replace, settings, displayP3);
            var result = Render(replace, input, alpha);
            Require(result.A == alpha, "Replacement changed source alpha.");
            var rgb = new Triple(result.R / alpha, result.G / alpha, result.B / alpha);
            var targetRgb = displayP3 != 0 ? ColorConversion.ToDisplayP3(rgb) : rgb;
            Require(targetRgb.X >= -1e-6 && targetRgb.X <= 1 + 1e-6 && targetRgb.Y >= -1e-6 && targetRgb.Y <= 1 + 1e-6 && targetRgb.Z >= -1e-6 && targetRgb.Z <= 1 + 1e-6, $"Replacement was out of gamut: {rgb}.");
            return rgb;
        }

        var settings = new ReplaceSettings { SourceRgb = 0xff0000, ReplacementRgb = 0x718699 };
        var source = ColorMatchShader.DecodeRgb(settings.Source);
        var replacement = ColorMatchShader.DecodeRgb(settings.Replacement);
        var shiftedSource = ColorMatchShader.TargetLab(source);
        var nearbyLab = shiftedSource with { X = shiftedSource.X - .04, Y = shiftedSource.Y - .03 };
        var nearby = ColorConversion.ToRgb(nearbyLab.X, nearbyLab.Y, nearbyLab.Z);
        var destLab = ColorMatchShader.TargetLab(replacement);

        Require(new ReplaceSettings().IsIdentity, "Default Relative shift was active.");
        Close(replacement, CheckResult(settings, source));
        var relativeLab = ColorMatchShader.TargetLab(CheckResult(settings, nearby));
        Close(new(destLab.X - .04, destLab.Y - .03, destLab.Z), relativeLab);
        var exact = settings with { ReplacementMode = ReplacementMode.ExactColor };
        Close(replacement, CheckResult(exact, nearby));
        var unmatched = ColorMatchShader.DecodeRgb(0x0000ff);
        Close(unmatched, CheckResult(exact, unmatched), 0);
        Close(source, CheckResult(exact with { Match = exact.Match with { Strength = 0 } }, source), 0);
        Close(source, CheckResult(settings with { ReplacementRgb = settings.SourceRgb }, source), 0);
        var preserve = settings with { ReplacementMode = ReplacementMode.PreserveLightness };
        var preservedLab = ColorMatchShader.TargetLab(CheckResult(preserve, nearby));
        Close(new(nearbyLab.X, destLab.Y, destLab.Z), preservedLab);
        var neutralLab = ColorMatchShader.TargetLab(CheckResult(preserve with { ReplacementRgb = 0x808080 }, nearby));
        Close(new(nearbyLab.X, 0, 0), neutralLab);
        var softLab = ColorMatchShader.TargetLab(CheckResult(exact with { Match = exact.Match with { Strength = .5f } }, source));
        Close(new((destLab.X + shiftedSource.X) / 2, (destLab.Y + shiftedSource.Y) / 2,
            (destLab.Z + shiftedSource.Z) / 2), softLab);

        var light = ColorMatchShader.DecodeRgb(0xeeeeee);
        var gamutCase = preserve with { ReplacementRgb = 0x0000ff, Match = new(Tolerance: 1) };
        var gamutLab = ColorMatchShader.TargetLab(CheckResult(gamutCase, light));
        var blue = ColorMatchShader.TargetLab(unmatched);
        Require(Math.Abs(gamutLab.X - ColorMatchShader.TargetLab(light).X) < .0002 &&
            Math.Abs(Math.Atan2(gamutLab.Z, gamutLab.Y) - Math.Atan2(blue.Z, blue.Y)) < .001,
            "Gamut mapping changed the adjusted hue or lightness.");

        var p3Red = new Triple(1.2249401763, -.0420569547, -.0196375546);
        var p3Partial = CheckResult(exact with { Match = new(Tolerance: 1, Strength: .01f) }, p3Red, displayP3: 1);
        Require(p3Partial.X > 1.15 && p3Partial.Y < 0, "A small replacement clipped a P3-only color to sRGB.");

        int comparisons = 0;
        var random = new Random(8752);
        foreach (var mode in Enum.GetValues<MatchMode>())
        foreach (bool invert in new[] { false, true })
        {
            var match = new MatchSettings(mode, .1f, .3f, .71f, invert, 1.1f, .4f, .8f);
            OkReplaceGpu.SetSettings(replace, settings with { Match = match, PreviewMask = true });
            TransparencyGpu.SetSettings(transparency, new TransparencySettings
            {
                TargetRgb = settings.SourceRgb,
                PreviewMask = true,
                Match = new((Transparency::PerceptualColor.MatchMode)mode, match.Tolerance, match.Softness,
                    match.Strength, invert, match.LightnessWeight, match.ChromaWeight, match.HueWeight)
            });
            for (int i = 0; i < 64; i++)
            {
                var pixel = i == 0 ? source : ColorMatchShader.DecodeRgb(random.Next(0x1000000));
                float alpha = i % 3 == 0 ? .5f : i % 3 == 1 ? 1 : 0;
                var first = Render(replace, pixel, alpha);
                var second = Render(transparency, pixel, alpha);
                Require(first.R == second.R && first.G == second.G && first.B == second.B && first.A == second.A,
                    $"Mask differs for {mode}, invert {invert}, input {pixel}.");
                comparisons++;
            }
        }

        Console.WriteLine($"PASS: all replacement modes, Oklab interpolation, relative identity, gamut mapping, exact alpha, and {comparisons} bit-identical mask comparisons.");
    }

    private static void CheckDialog()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using var dialog = new ReplaceDialog { Opacity = 0 };
        var controls = Descendants(dialog).ToArray();
        var hex = controls.OfType<TextBox>().Single(c => c.AccessibleName == "Target sRGB hex");
        var source = controls.OfType<RadioButton>().Single(c => c.Text == "Source");
        var replacement = controls.OfType<RadioButton>().Single(c => c.Text == "Replacement");
        var replacementMode = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Replacement mode");
        var match = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Match by");
        var preview = controls.OfType<CheckBox>().Single(c => c.Text == "Preview mask");
        var reset = controls.OfType<Button>().Single(c => c.Text == "Reset");
        var ok = controls.OfType<Button>().Single(c => c.Text == "OK");

        void SetColors()
        {
            hex.Text = "#FF0000";
            replacement.Checked = true;
            Require(hex.Text == "#FFFFFF", "Changing the source changed the destination.");
            hex.Text = "#0000FF";
            source.Checked = true;
            Require(source.Checked && !replacement.Checked && hex.Text == "#FF0000", "Changing the destination changed the source.");
        }

        Exception? failure = null;
        dialog.Shown += (_, _) => dialog.BeginInvoke(() =>
        {
            try
            {
                Require(dialog.Token.Settings.IsIdentity && source.Checked && hex.Text == "#FFFFFF", "Default source or mode was incorrect.");
                SetColors();
                reset.PerformClick();
                Require(source.Checked && hex.Text == "#FFFFFF", "Reset did not restore the source picker.");
                SetColors();
                replacementMode.SelectedIndex = (int)ReplacementMode.PreserveLightness;
                match.SelectedIndex = (int)MatchMode.Custom;
                dialog.PerformLayout();
                Application.DoEvents();
                foreach (var control in controls.Where(c => c.Visible && c is RadioButton or Label or TextBox or ComboBox or Button or NumericUpDown))
                {
                    Rectangle bounds = control.RectangleToScreen(control.ClientRectangle);
                    for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
                        Require(parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds), $"Control clipped: {control.AccessibleName ?? control.Text}");
                }
                if (Environment.GetEnvironmentVariable("OKREPLACE_DIALOG_IMAGE") is string path)
                {
                    using var image = new Bitmap(dialog.Width, dialog.Height);
                    dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                preview.Checked = true;
                ok.PerformClick();
            }
            catch (Exception ex)
            {
                failure = ex;
                dialog.DialogResult = DialogResult.Cancel;
            }
        });

        var result = dialog.ShowDialog();
        if (failure != null) throw new InvalidOperationException("Replacement dialog check failed.", failure);
        var settings = dialog.Token.Settings;
        Require(result == DialogResult.OK && settings.SourceRgb == 0xff0000 && settings.ReplacementRgb == 0x0000ff &&
            settings.ReplacementMode == ReplacementMode.PreserveLightness && settings.Match.Mode == MatchMode.Custom &&
            !settings.PreviewMask, "Dialog did not commit the two colors and discard mask preview.");
        Console.WriteLine("PASS: dialog layout, independent swatches, reset, mode selection and mask-free commit.");
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }

    private static void Close(Triple expected, Triple actual, double tolerance = .0002) =>
        Require(Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance &&
            Math.Abs(expected.Z - actual.Z) <= tolerance, $"Expected {expected}, got {actual}.");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
