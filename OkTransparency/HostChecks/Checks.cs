using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using PerceptualColor;
using PerceptualColor.Controls;
using Triple = PerceptualColor.Triple;

namespace OkTransparency;

internal static class Checks
{
    internal static unsafe void Run()
    {
        CheckDialog();
        using var plugin = new TransparencyEffect();
        using var icon = new Bitmap(typeof(TransparencyEffect), "okTransparency.png");
        Require(icon.Size == new Size(32, 32) && icon.GetPixel(0, 0).A == 0, "Invalid pack-style embedded icon.");
        using var imaging = ImagingFactory.CreateRef();
        using var factory = Direct2DFactory.Create();
        using var bitmap = imaging.CreateBitmap<ColorPrgba128Float>(1, 1);
        using var dc = factory.CreateBitmapDeviceContext(bitmap, DeviceContextProperties.Default);
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        using var effect = dc.CreateEffect(OkTransparencyGpu.Register(dc));
        using var output = new PremultiplyEffect(dc, effect);

        ColorPrgba128Float Render(TransparencySettings settings, float r, float g, float b, float a, int displayP3 = 0)
        {
            var pixel = new ColorRgba128Float(r, g, b, a).ToPremultiplied();
            using var input = imaging.CreateBitmap(new RegionPtr<ColorPrgba128Float>(&pixel, 1, 1, 16));
            using var source = dc.CreateBitmap(input);
            using var straight = new UnPremultiplyEffect(dc, source);
            effect.SetInput(0, straight);
            OkTransparencyGpu.SetSettings(effect, settings, displayP3);
            dc.BeginDraw();
            dc.Clear(null);
            dc.DrawImage(output);
            dc.EndDraw();
            ColorPrgba128Float result = default;
            bitmap.CopyPixels(new RegionPtr<ColorPrgba128Float>(&result, 1, 1, 16));
            return result;
        }

        float Coverage(TransparencySettings settings, Triple lab)
        {
            var rgb = ColorConversion.ToRgb(lab.X, lab.Y, lab.Z);
            return 1 - Render(settings, (float)rgb.X, (float)rgb.Y, (float)rgb.Z, 1).A;
        }

        var red = new TransparencySettings { TargetRgb = 0xff0000 };
        Equal(0, Render(red, 1, 0, 0, .5f).A);
        Equal(.25f, Render(red with { Match = red.Match with { Strength = .5f } }, 1, 0, 0, .5f).A);
        Equal(.5f, Render(red with { Match = red.Match with { Strength = 0 } }, 1, 0, 0, .5f).A);
        var bluePixel = Render(red, 0, 0, 1, .5f);
        Equal(.5f, bluePixel.A);
        Equal(.5f, bluePixel.B);
        Equal(0, Render(red, 1, 1, 1, 0).A);
        var hard = red with { Match = red.Match with { Tolerance = 0, Softness = 0 } };
        Equal(0, Render(hard, 1, 0, 0, 1).A);

        var target = ColorMatchShader.TargetLab(red.LinearTarget);
        var partial = target with { X = target.X - .065 };
        float q = Coverage(red, partial);
        Equal(.5f, q);
        Equal(1, Coverage(red, target with { X = target.X - .05 }));
        Equal(0, Coverage(red, target with { X = target.X - .08 }));
        Equal(1, q + Coverage(red with { Match = red.Match with { Invert = true } }, partial));
        var lightness = red with { Match = red.Match with { Mode = MatchMode.Lightness } };
        Equal(1, Coverage(lightness, new Triple(target.X, 0, 0)));
        var chroma = red with { Match = red.Match with { Mode = MatchMode.Chroma } };
        Equal(1, Coverage(chroma, target with { X = target.X - .08 }));
        var custom = red with { Match = red.Match with { Mode = MatchMode.Custom } };
        var mixed = new Triple(target.X - .04, target.Y - .045, target.Z - .025);
        Equal(Coverage(red, mixed), Coverage(custom, mixed));
        var zeroWeights = custom with { Match = custom.Match with { LightnessWeight = 0, ChromaWeight = 0, HueWeight = 0 } };
        Require(zeroWeights.Error != null, "Zero custom weights were accepted.");

        var hue = new TransparencySettings
        {
            TargetRgb = 0xbb517d,
            Match = new(MatchMode.Hue, .01f, .05f)
        };
        Equal(0, Coverage(hue, new Triple(.6, 0, 0)));
        Equal(1, Coverage(hue with { Match = hue.Match with { Invert = true } }, new Triple(.6, 0, 0)));
        Require((hue with { TargetRgb = 0x808080 }).Error != null, "Neutral hue target was accepted.");
        var hueLab = ColorMatchShader.TargetLab(hue.LinearTarget);
        double angle = Math.Atan2(hueLab.Z, hueLab.Y);
        Triple AtHue(double offset, double chroma) =>
            new(.6, chroma * Math.Cos(angle + offset), chroma * Math.Sin(angle + offset));
        Equal(Coverage(hue, AtHue(-.1, .12)), Coverage(hue, AtHue(.1, .12)));
        Equal(.5f, Coverage(hue, AtHue(0, .015)));
        // Both angles cross the 0-degree seam near this target.
        Require(Math.Abs(angle) < .1, "The seam fixture needs a target within 0.1 radians of zero.");

        var matte = new TransparencySettings { TargetRgb = 0, Decontaminate = true, Match = new(Strength: .5f, Tolerance: 1) };
        var corrected = Render(matte, .25f, .15f, .05f, .5f);
        Equal(.25f, corrected.A);
        Equal(.125f, corrected.R);
        Equal(.075f, corrected.G);
        Equal(.025f, corrected.B);
        // Half the linear intensity of P3 red over black recovers P3 red
        // after removing half the coverage, including its negative scRGB channels.
        var correctedP3 = Render(matte, .6124701f, -.02102848f, -.00981878f, 1, displayP3: 1);
        Equal(.5f, correctedP3.A);
        Equal(.6124701f, correctedP3.R);
        Equal(-.02102848f, correctedP3.G);
        Equal(-.00981878f, correctedP3.B);
        var nearZero = Render(matte with { Match = matte.Match with { Strength = .999f } }, .25f, .15f, .05f, 1);
        Equal(.001f, nearZero.A);
        Equal(.00025f, nearZero.R);
        var mask = Render(red with { PreviewMask = true, Match = red.Match with { Strength = .5f } }, 1, 0, 0, .5f);
        Equal(1, mask.A);
        Equal((float)ColorConversion.Decode(.5), mask.R);
        Equal(mask.R, mask.G);
        Equal(mask.R, mask.B);
        Console.WriteLine("PASS: GPU alpha, exact target, falloff, inversion, custom weights, hue seam and confidence, decontamination, diagnostic mask.");
    }

    private static void CheckDialog()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        if (Environment.GetEnvironmentVariable("OKTRANSPARENCY_DARK_CHECK") == "1")
            Application.SetColorMode(SystemColorMode.Dark);
        using var dialog = new TransparencyDialog { Opacity = 0 };
        var controls = Descendants(dialog).ToArray();
        var mode = controls.OfType<ComboBox>().Single();
        var hex = controls.OfType<TextBox>().Single(c => c.AccessibleName == "Target sRGB hex");
        var wheel = controls.OfType<TargetColorWheel>().Single();
        NumericUpDown Number(string name) => controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == name);
        var lightness = Number("Oklch lightness (%)");
        var chroma = Number("Oklch chroma");
        var hsvHue = Number("HSV hue (°)");
        var hsvSaturation = Number("HSV saturation (%)");
        var hsvValue = Number("HSV value (%)");
        var preview = controls.OfType<CheckBox>().Single(c => c.Text == "Preview mask");
        var tolerance = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Tolerance");
        var custom = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Hue weight (%)");
        var ok = controls.OfType<Button>().Single(c => c.Text == "OK");
        Exception? error = null;
        dialog.Shown += (_, _) => dialog.BeginInvoke(() =>
        {
            try
            {
                CheckLayout(dialog, controls, "default");
                Require(!custom.Visible && hex.Text == "#FFFFFF", "Incorrect starting controls.");
                CheckWheelFill(wheel, Color.White);
                lightness.Value = 0;
                Require(hex.Text == "#000000", "Zero Oklch lightness did not select black.");
                CheckWheelFill(wheel, Color.Black);
                var down = typeof(TargetColorWheel).GetMethod("OnMouseDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var up = typeof(TargetColorWheel).GetMethod("OnMouseUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var pick = new MouseEventArgs(MouseButtons.Left, 1, wheel.Width * 4 / 5, wheel.Height / 2, 0);
                down.Invoke(wheel, [pick]);
                up.Invoke(wheel, [pick]);
                Require(hex.Text == "#000000" && lightness.Value == 0, "Wheel input changed the endpoint lightness.");
                lightness.Value = 65m;
                string neutral = hex.Text;
                down.Invoke(wheel, [pick]);
                up.Invoke(wheel, [pick]);
                Require(hex.Text != neutral && lightness.Value == 65m && chroma.Value > 0, "The inline wheel did not select a chromatic color at constant lightness.");
                chroma.Value = 0;
                Require(hsvSaturation.Value == 0, "Zero Oklch chroma did not select a neutral color.");
                hex.Text = "#FFFFFF";
                hsvHue.Value = 120;
                hsvSaturation.Value = 100;
                hsvValue.Value = 50;
                Require(hex.Text == "#008000" && chroma.Value > 0, "HSV fields did not update hex and Oklch.");
                hex.Text = "#FF0000";
                Require(lightness.Value == 62.8m && hsvHue.Value == 0 && hsvSaturation.Value == 100 && hsvValue.Value == 100,
                    "Hex entry did not update HSV and Oklch.");
                hex.Text = "#FFFFFF";
                tolerance.Value = .123m;
                mode.SelectedIndex = (int)MatchMode.Hue;
                Require(!ok.Enabled && tolerance.Value == .05m, "Hue target validation or mode defaults failed.");
                CheckLayout(dialog, controls, "validation");
                hex.Text = "#FF0000";
                Require(ok.Enabled, "Valid hue target was rejected.");
                mode.SelectedIndex = (int)MatchMode.Custom;
                Require(custom.Visible, "Custom controls are hidden.");
                CheckLayout(dialog, controls, "custom");
                mode.SelectedIndex = (int)MatchMode.Perceptual;
                Require(tolerance.Value == .123m && !custom.Visible, "Mode settings were lost.");
                controls.OfType<Button>().Single(c => c.Text == "Reset").PerformClick();
                Require(hex.Text == "#FFFFFF" && tolerance.Value == .05m, "Reset failed.");
                preview.Checked = true;
                using var tick = new System.Windows.Forms.Timer { Interval = 100 };
                tick.Tick += (_, _) => tick.Stop();
                tick.Start();
                while (tick.Enabled) { Application.DoEvents(); Thread.Sleep(5); }
                Require(dialog.Token.Settings.PreviewMask, "Diagnostic preview did not reach the render token.");
                tolerance.Value = .124m;
                ok.PerformClick();
            }
            catch (Exception ex)
            {
                error = ex;
                dialog.DialogResult = DialogResult.Cancel;
            }
        });
        var result = dialog.ShowDialog();
        if (error != null) throw new InvalidOperationException("Dialog check failed.", error);
        Require(result == DialogResult.OK && !dialog.Token.Settings.PreviewMask &&
            dialog.Token.Settings.Match.Tolerance == .124f, "OK did not flush settings and discard the mask.");
        Console.WriteLine("PASS: dialog layout, black and white wheel endpoints, inline wheel selection, HSV, Oklch and hex synchronization, mode state, reset and preview-to-commit transition.");
    }

    private static void CheckWheelFill(TargetColorWheel wheel, Color expected)
    {
        using var image = new Bitmap(wheel.Width, wheel.Height);
        wheel.DrawToBitmap(image, wheel.ClientRectangle);
        foreach (int x in new[] { wheel.Width / 4, wheel.Width / 2, wheel.Width * 3 / 4 })
        foreach (int y in new[] { wheel.Height / 4, wheel.Height / 2, wheel.Height * 3 / 4 })
            Require(image.GetPixel(x, y).ToArgb() == expected.ToArgb(), $"Wheel did not render a solid {expected.Name} disk.");
    }

    private static void CheckLayout(Form dialog, Control[] controls, string state)
    {
        dialog.PerformLayout();
        Rectangle client = dialog.RectangleToScreen(dialog.ClientRectangle);
        foreach (Control control in controls.Where(c => c.Visible && c is Button or TextBox or ComboBox or CheckBox or NumericUpDown or Label or TargetColorWheel or OkBalance.BalanceSlider))
        {
            Rectangle bounds = control.RectangleToScreen(control.ClientRectangle);
            Require(bounds.Width > 0 && bounds.Height > 0 && client.Contains(bounds),
                $"Clipped {state} control {control.GetType().Name} '{control.AccessibleName ?? control.Text}': {bounds} outside {client}.");
            for (Control? parent = control.Parent; parent != null && parent != dialog; parent = parent.Parent)
                Require(parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds),
                    $"Clipped {state} control '{control.AccessibleName ?? control.Text}' inside {parent.GetType().Name}: {bounds} outside {parent.RectangleToScreen(parent.ClientRectangle)}.");
            if (control is OkBalance.BalanceSlider)
                Require(bounds.Width >= 85, $"The {state} slider '{control.AccessibleName}' is too narrow to use.");
        }

        if (Environment.GetEnvironmentVariable("OKTRANSPARENCY_DIALOG_IMAGES") is string folder)
        {
            Directory.CreateDirectory(folder);
            using var image = new Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(folder, state + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }

    private static void Equal(float expected, float actual) =>
        Require(float.IsFinite(actual) && Math.Abs(expected - actual) < .0001f, $"Expected {expected}, got {actual}.");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
