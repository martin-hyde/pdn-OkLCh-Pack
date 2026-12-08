using PaintDotNet.Effects.Gpu;
using PerceptualColor.Controls;
using System.Drawing.Imaging;
using LightnessContrast.Core;
using PaintDotNet.Effects;

namespace LightnessContrast;
internal static partial class HostChecks
{
    private static int count;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLCH_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        FluentUiChecks.Run();
        using (var effect = new LightnessContrastEffect())
        using (var icon = new Bitmap(typeof(LightnessContrastEffect), "LightnessContrast.png"))
        {
            Check(effect is GpuImageEffect<LightnessContrastToken>, "Renderer registration");
            Check(icon.Size == new Size(32, 32) && icon.GetPixel(16, 16).A != 0, "Embedded icon");
        }
        var category = Attribute.GetCustomAttribute(typeof(LightnessContrastEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        Check(category?.Category == EffectCategory.Adjustment, "Adjustments registration");
        Check(new PluginSupportInfo().Version == typeof(LightnessContrastEffect).Assembly.GetName().Version, "Metadata version");
        FluentUiChecks.CheckScaledLayout(() => new LightnessContrastDialog(), scrollable: false,
            extraMode: dialog => Descendants(dialog).OfType<ComboBox>().Single().SelectedIndex = 1);
        CheckDialog(output);
        Console.WriteLine($"PASS: {count:N0} host checks: registration, icon, immutable tokens, mode recall, numeric limits, slider synchronization, reset, preview, OK/Cancel, repeat. Saved dialog previews.");
        return 0;
    }
    private static IEnumerable<Control> Descendants(Control parent)
    { foreach (Control child in parent.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Wait()
    { var watch = System.Diagnostics.Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < 110) { Application.DoEvents(); Thread.Sleep(2); } }
    private static void Save(Form form, string path)
    { using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new(0, 0, bitmap.Width, bitmap.Height)); bitmap.Save(path, ImageFormat.Png); }
    private static void CheckDialog(string output)
    {
        using var dialog = new LightnessContrastDialog { Opacity = 0 }; dialog.Show(); FluentUiChecks.CheckDialog(dialog); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        var mode = all.OfType<ComboBox>().Single();
        NumericUpDown Number(string name) => all.OfType<NumericUpDown>().Single(c => c.AccessibleName == name);
        ToneSlider Slider(string name) => all.OfType<ToneSlider>().Single(c => c.AccessibleName == name);
        Button Button(string name) => all.OfType<Button>().Single(c => c.Text == name);
        Check(dialog.Text == "Lightness / Contrast" && dialog.Token.Settings == new ToneSettings(), "Initial state");
        Check(all.OfType<ToneSlider>().Count(s => s.Visible) == 2, "Two visible sliders required");
        Save(dialog, Path.Combine(output, "LightnessContrast-default.png"));
        Number("Lightness").Value = 17; Number("Contrast").Value = 35; Wait();
        Check(dialog.Token.Settings.Lightness == 17 && dialog.Token.Settings.Contrast == 35 && Slider("Lightness slider").Value == 17, "Numeric synchronization/preview");
        mode.SelectedIndex = 1; Wait();
        Check(Number("Exposure (EV)").Value == 0 && Number("Contrast").Value == 35 && dialog.Token.Settings.Lightness == 17, "First mode switch");
        Check(Number("Exposure (EV)").Minimum == -4 && Number("Exposure (EV)").Maximum == 4 && Number("Exposure (EV)").DecimalPlaces == 1 && Number("Exposure (EV)").Increment == .1m, "Exposure limits/steps");
        Number("Exposure (EV)").Value = 4; Wait();
        Check(Slider("Exposure slider").Value == 40 && dialog.Token.Settings.Exposure == 4, "Positive exposure endpoint");
        Number("Exposure (EV)").Value = -4; Wait(); Check(Slider("Exposure slider").Value == -40, "Negative exposure endpoint");
        var exposureEdit = Number("Exposure (EV)").Controls.OfType<TextBox>().Single();
        FluentUiChecks.Key(exposureEdit, Keys.Down); Wait();
        Check(Number("Exposure (EV)").Value == 4 && Slider("Exposure slider").Value == 40 && dialog.Token.Settings.Exposure == 4, "Exposure minimum wrap/synchronization");
        FluentUiChecks.Key(Slider("Exposure slider"), Keys.Up); Wait();
        Check(Number("Exposure (EV)").Value == -4 && dialog.Token.Settings.Exposure == -4, "Exposure slider maximum wrap");
        Slider("Exposure slider").Value = 13; Wait(); Check(Number("Exposure (EV)").Value == 1.3m && dialog.Token.Settings.Exposure == 1.3, $"Exposure slider units: numeric={Number("Exposure (EV)").Value}, token={dialog.Token.Settings.Exposure:R}, mode={dialog.Token.Settings.Mode}, slider={Slider("Exposure slider").Value}");
        Save(dialog, Path.Combine(output, "LightnessContrast-exposure.png"));
        mode.SelectedIndex = 0; Wait(); Check(Number("Lightness").Value == 17 && dialog.Token.Settings.Exposure == 1.3, "Lightness not recalled");
        Number("Lightness").Value = -100; mode.SelectedIndex = 1; Wait();
        Check(Number("Exposure (EV)").Value == 1.3m && dialog.Token.Settings.Lightness == -100, "Exposure not recalled after endpoint");
        mode.SelectedIndex = 0; Number("Lightness").Value = 100; Number("Contrast").Value = -100; Wait();
        Check(Slider("Lightness slider").Value == 100 && Slider("Contrast slider").Value == -100, "Lightness/contrast endpoints");
        Button("Reset").PerformClick(); Wait(); Check(dialog.Token.Settings == new ToneSettings() && mode.SelectedIndex == 0 && Number("Lightness").Value == 0, "Reset did not clear both brightness values");
        mode.SelectedIndex = 1; Number("Exposure (EV)").Value = -.7m;
        Button("OK").PerformClick(); Check(dialog.DialogResult == DialogResult.OK && dialog.Token.Settings.Exposure == -.7, "OK lost pending change");
        var saved = (LightnessContrastToken)dialog.Token.Clone();
        using var reopened = new LightnessContrastDialog { Opacity = 0 }; reopened.Token = saved; reopened.Show(); Application.DoEvents();
        var number = Descendants(reopened).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Exposure (EV)");
        Check(number.Value == -.7m, "Repeat lost mode/value");
        reopened.Scale(new SizeF(1.5f, 1.5f)); Application.DoEvents(); Save(reopened, Path.Combine(output, "LightnessContrast-scaled.png"));
        Check(Descendants(reopened).OfType<Button>().All(b => b.Visible && b.Bounds.Right <= b.Parent!.ClientSize.Width && b.Bounds.Bottom <= b.Parent.ClientSize.Height), "Footer clipped after scaling");
        number.Value = 2; Wait(); Descendants(reopened).OfType<Button>().Single(b => b.Text == "Cancel").PerformClick();
        Check(reopened.DialogResult == DialogResult.Cancel && dialog.Token.Settings.Exposure == -.7, "Cancel or immutable clone failed");
    }
}
