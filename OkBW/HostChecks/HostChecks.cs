using PaintDotNet.Effects.Gpu;
using System.Diagnostics;
using System.Drawing.Imaging;
using OkBW.Core;
using PaintDotNet.Effects;
using PerceptualColor.Controls;

namespace OkBW;
internal static partial class HostChecks
{
    private static int count;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLCH_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        FluentUiChecks.Run();
        using (var effect = new OkBWEffect())
        using (var icon = new Bitmap(typeof(OkBWEffect), "OkBW.png"))
        {
            Check(effect is GpuImageEffect<OkBWToken>, "GPU renderer registration");
            Check(icon.Size == new Size(32, 32) && icon.GetPixel(16, 16).A != 0, "Embedded icon");
            CheckMenuLabel(OkBWEffect.MenuText, output);
        }
        var category = Attribute.GetCustomAttribute(typeof(OkBWEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        Check(category?.Category == EffectCategory.Adjustment, "Adjustments registration");
        Check(new PluginSupportInfo().DisplayName == "okB&W" && new PluginSupportInfo().Version == typeof(OkBWEffect).Assembly.GetName().Version, "Metadata");
        CheckTiles(); CheckDialog(output); CheckSlider(); CreateCharts(output); CheckPerformance();
        Console.WriteLine($"PASS: {count:N0} host checks: registration/icon, immutable tokens, presets and Custom/None, all slider endpoints, preview/OK/Cancel/reset, repeat/scaling, keyboard, full/tiled/parallel rendering, profiles/alpha, cancellation, source immutability. Saved dialogs and hue/chroma chart.");
        return 0;
    }
    private static void CheckMenuLabel(string name, string output)
    {
        using var actual = new Bitmap(160, 32);
        using var expected = new Bitmap(160, 32);
        using var font = new Font("Segoe UI", 10);
        void Draw(Bitmap bitmap, string text, TextFormatFlags flags)
        {
            using var graphics = Graphics.FromImage(bitmap); graphics.Clear(Color.White);
            TextRenderer.DrawText(graphics, text, font, new Point(4, 4), Color.Black, flags);
        }
        Draw(actual, name, TextFormatFlags.HidePrefix);
        Draw(expected, "okB&W", TextFormatFlags.NoPrefix);
        for (int y = 0; y < actual.Height; y++)
        for (int x = 0; x < actual.Width; x++)
            if (actual.GetPixel(x, y) != expected.GetPixel(x, y))
                throw new Exception("The Adjustments menu caption does not render the literal okB&W name.");
        Check(true, "Menu ampersand rendering");
        actual.Save(Path.Combine(output, "okBW-menu-label.png"), ImageFormat.Png);
    }
    private static IEnumerable<Control> Descendants(Control parent)
    { foreach (Control child in parent.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Wait()
    { var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < 110) { Application.DoEvents(); Thread.Sleep(2); } }
    private static void Save(Form form, string path)
    { using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new(0, 0, bitmap.Width, bitmap.Height)); bitmap.Save(path, ImageFormat.Png); }
    private static void CheckDialog(string output)
    {
        using var dialog = new OkBWDialog { Opacity = 0 }; dialog.Show(); FluentUiChecks.CheckDialog(dialog); Application.DoEvents();
        var all = Descendants(dialog).ToArray(); var filter = all.OfType<ComboBox>().Single();
        NumericUpDown Number(string name) => all.OfType<NumericUpDown>().Single(c => c.AccessibleName == name);
        ToneSlider Slider(string name) => all.OfType<ToneSlider>().Single(c => c.AccessibleName == name + " slider");
        Button Button(string name) => all.OfType<Button>().Single(c => c.Text == name || c.AccessibleName == name);
        Check(dialog.Text == "okB&W" && dialog.Token.Settings == new BwSettings() && filter.SelectedIndex == 0, "Initial state");
        var numbers = all.OfType<NumericUpDown>().ToArray();
        Check(numbers.Length == 11 && all.OfType<ToneSlider>().Count(s => s.Visible) == 11, "All eleven sliders must be visible together");
        Check(all.OfType<HueDot>().Count(s => s.Visible) == 8, "Source hue swatches missing");
        var viewport = all.OfType<Panel>().Single(p => p.AutoScroll);
        Rectangle visible = viewport.RectangleToScreen(viewport.ClientRectangle);
        Check(numbers.All(n => visible.Contains(n.RectangleToScreen(n.ClientRectangle))), "Default dialog clips hue/chroma controls");
        Check(!all.OfType<Label>().Any(c => c.Text.Equals("okb&w", StringComparison.OrdinalIgnoreCase)), "Redundant dialog title");
        var originalStrip = all.OfType<BwColorStrip>().Single(c => c.AccessibleName == "Original colors");
        var resultStrip = all.OfType<BwColorStrip>().Single(c => c.AccessibleName == "Monochrome result");
        void CheckStrips()
        {
            var kernel = new BwKernel(dialog.Token.Settings);
            for (int i = 0; i < 8; i++)
            {
                Color source = BwSamples.ColorAt(i), result = resultStrip.ColorAt(i);
                byte[] pixel = [source.B, source.G, source.R, 255]; kernel.TransformPixel(pixel, pixel);
                Check(originalStrip.ColorAt(i) == source && result == Color.FromArgb(pixel[2], pixel[1], pixel[0]), "Sample preview does not match source/settings");
            }
        }
        CheckStrips();
        Save(dialog, Path.Combine(output, "OkBW-default.png"));
        Number("Lightness").Value = -100;
        FluentUiChecks.Key(Number("Lightness").Controls.OfType<TextBox>().Single(), Keys.Down); Wait();
        Check(Number("Lightness").Value == 100 && Slider("Lightness").Value == 100 && dialog.Token.Settings.Lightness == 100, "Lightness numeric minimum wrap");
        FluentUiChecks.Key(Slider("Lightness"), Keys.Right); Wait();
        Check(Number("Lightness").Value == -100 && dialog.Token.Settings.Lightness == -100, "Lightness slider maximum wrap");
        Number("Lightness").Value = 17; Number("Contrast").Value = -34; Number("Chroma weighting").Value = 53; Wait();
        foreach (FilterPreset preset in Enum.GetValues<FilterPreset>().Where(f => f != FilterPreset.Custom))
        {
            filter.SelectedIndex = (int)preset; Wait();
            var expected = new BwSettings { Lightness = 17, Contrast = -34, Chroma = 53 }.WithFilter(preset);
            CheckStrips();
            Check(dialog.Token.Settings == expected, "Preset overwrote global settings or failed to populate weights");
            for (int i = 0; i < 8; i++)
            {
                string name = HueAnchors.Name(i) + " weighting";
                Check(Number(name).Value == expected.Hues.At(i) && Slider(name).Value == expected.Hues.At(i), "Preset did not synchronize hue controls");
            }
        }
        filter.SelectedIndex = (int)FilterPreset.Red; Wait();
        Save(dialog, Path.Combine(output, "OkBW-red-filter.png"));
        Number("Red weighting").Value = 46; Wait();
        Check(filter.SelectedIndex == (int)FilterPreset.Custom && dialog.Token.Settings.Hues.Red == 46, "Manual hue did not select Custom");
        var beforeCustom = dialog.Token.Settings;
        filter.SelectedIndex = (int)FilterPreset.Custom; Wait(); Check(dialog.Token.Settings == beforeCustom, "Custom changed render settings");
        filter.SelectedIndex = 0; Wait(); Check(dialog.Token.Settings.Hues.IsZero && Number("Chroma weighting").Value == 53, "None did not clear only hue weights");
        foreach (var n in numbers)
        {
            string name = n.AccessibleName!; Check(n.Minimum == -100 && n.Maximum == 100 && n.DecimalPlaces == 0 && n.Increment == 1, "Slider numeric contract");
            n.Value = 100; Wait(); Check(Slider(name).Value == 100, "Positive endpoint not synchronized");
            n.Value = -100; Wait(); Check(Slider(name).Value == -100, "Negative endpoint not synchronized");
            Slider(name).Value = 37; Wait(); Check(n.Value == 37, "Slider value did not synchronize numeric entry");
        }
        // The timer must publish during a continuous stream of changes, not just after a pause.
        int published = 0, previous = dialog.Token.Settings.Lightness;
        for (int i = 0; i < 25; i++)
        {
            Slider("Lightness").Value = i; Application.DoEvents(); Thread.Sleep(12); Application.DoEvents();
            int current = dialog.Token.Settings.Lightness; if (current != previous) { published++; previous = current; }
        }
        Wait(); Check(published >= 3 && dialog.Token.Settings.Lightness == 24, "Continuous edits failed to publish previews");
        Button("Reset").PerformClick(); Wait(); CheckStrips();
        Check(dialog.Token.Settings == new BwSettings() && numbers.All(n => n.Value == 0) && filter.SelectedIndex == 0, "Reset failed");
        Number("Blue weighting").Value = -61; Number("Chroma weighting").Value = 23;
        Button("OK").PerformClick(); Check(dialog.DialogResult == DialogResult.OK && dialog.Token.Settings.Hues.Blue == -61 && dialog.Token.Settings.Chroma == 23, "OK lost pending edits");
        var saved = (OkBWToken)dialog.Token.Clone();
        using var reopened = new OkBWDialog { Opacity = 0 }; reopened.Token = saved; reopened.Show(); Application.DoEvents();
        var again = Descendants(reopened).ToArray();
        Check(again.OfType<ComboBox>().Single().SelectedIndex == (int)FilterPreset.Custom && again.OfType<NumericUpDown>().Single(n => n.AccessibleName == "Blue weighting").Value == -61, "Repeat lost custom weights");
        reopened.Scale(new SizeF(1.5f, 1.5f)); Application.DoEvents(); Save(reopened, Path.Combine(output, "OkBW-scaled.png"));
        Check(again.OfType<Button>().All(b => b.Visible && b.Bounds.Right <= b.Parent!.ClientSize.Width && b.Bounds.Bottom <= b.Parent.ClientSize.Height), "Footer clipped at larger scale");
        again.OfType<NumericUpDown>().Single(n => n.AccessibleName == "Blue weighting").Value = 99; Wait();
        again.OfType<Button>().Single(b => b.Text == "Cancel").PerformClick();
        Check(reopened.DialogResult == DialogResult.Cancel && dialog.Token.Settings.Hues.Blue == -61, "Cancel/clone changed previous settings");
    }
    private static void CheckSlider()
    {
        using var slider = new SliderProbe { Size = new(300,28) };
        slider.Key(Keys.Home); Check(slider.Value == -100, "Home"); slider.Key(Keys.End); Check(slider.Value == 100, "End");
        slider.Key(Keys.Left); slider.Key(Keys.PageDown); Check(slider.Value == 89, "Keyboard steps");
        slider.AccessibilityObject.Value = "-37"; Check(slider.Value == -37, "Accessible value");
        slider.AccessibilityObject.DoDefaultAction(); Check(slider.Value == 0, "Accessible reset");
    }
    private sealed class SliderProbe() : ToneSlider(-100,100) { internal void Key(Keys key) => OnKeyDown(new(key)); }
}
