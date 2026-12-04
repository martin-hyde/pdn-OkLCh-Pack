using PaintDotNet.Effects.Gpu;
using PerceptualColor.Controls;
using System.Drawing.Imaging;
using OkBalance.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace OkBalance;

internal static partial class HostChecks
{
    private static int count;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLCH_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        if (System.Environment.GetEnvironmentVariable("OKBALANCE_BENCHMARK") == "1") { CheckRenderPerformance(); return 0; }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        FluentUiChecks.Run();
        CheckNumericLimits();
        using (var effect = new BalanceEffect())
        using (var icon = new Bitmap(typeof(BalanceEffect), "okBalance.png"))
        {
            Check(icon.Width == 32 && icon.Height == 32 && icon.GetPixel(16, 16).A != 0, "Invalid embedded logo.");
            Check(effect is GpuImageEffect<BalanceToken>, "Missing CPU renderer registration.");
        }
        var category = Attribute.GetCustomAttribute(typeof(BalanceEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        Check(category?.Category == EffectCategory.Adjustment, "Missing Adjustments registration.");
        Check(new PluginSupportInfo().Version == typeof(BalanceEffect).Assembly.GetName().Version, "Support version mismatch.");
        var token = new BalanceToken(); var clone = (BalanceToken)token.Clone(); clone.Settings = new() { Shadow = new(0, -.04) };
        Check(token.Settings.IsIdentity, "Token clone mutated original.");
        CheckTiles(); CheckWheel(); CheckDialog(output); CheckSlider(); CheckWeightGraph(output); CheckGraphPreview(); CheckDragRedraws();
        Console.WriteLine($"PASS: {count:N0} host checks: metadata, embedded logo, immutable tokens, wheel and slider gestures and keyboard, synchronized controls, continuous previews, unrelated redraw regression, resets, boundaries, tile bounds and padding, profiles, hidden RGB, alpha, cancellation. Saved dialog previews.");
        return 0;
    }

    private static void CheckWheel()
    {
        using var form = new Form { ClientSize = new(280, 280), Opacity = 0, ShowInTaskbar = false };
        using var wheel = new WheelProbe { Dock = DockStyle.Fill };
        form.Controls.Add(wheel); form.Show(); Application.DoEvents();
        double a = 0, b = 0; wheel.ValueChanged += (x, y) => { a = x; b = y; };
        wheel.Down(.3, -.4); wheel.Up();
        Check(Math.Abs(a - .03) < .001 && Math.Abs(b + .04) < .001, "Wheel click coordinates incorrect.");
        wheel.Down(0, 0); wheel.MoveTo(2, 2); wheel.Up();
        Check(Math.Abs(Math.Sqrt(a * a + b * b) - .1) < 1e-12, "Dragging outside the wheel was not constrained.");
        wheel.Key(Keys.Home); Check(a == 0 && b == 0, "Home did not reset color.");
        wheel.Key(Keys.Right); Check(Math.Abs(a - .001) < 1e-12 && b == 0, "Keyboard right did not add a.");
        wheel.Key(Keys.Up | Keys.Shift); Check(Math.Abs(b - .005) < 1e-12, "Shift-up did not add b.");
        wheel.DoubleClickCenter(); Check(a == 0 && b == 0, "Double-click center did not reset color.");
        // Programmatic synchronization must not feed another edit back into the dialog.
        wheel.SetValue(.02, -.03); Check(a == 0 && b == 0, "SetValue emitted an editing event.");
        form.Close();
    }

    private static void CheckDialog(string output)
    {
        using var dialog = new BalanceDialog { Opacity = 0 };
        dialog.Show(); FluentUiChecks.CheckDialog(dialog); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        NumericUpDown Number(string name) => all.OfType<NumericUpDown>().Single(c => c.AccessibleName == name);
        Button Button(string name) => all.OfType<Button>().Single(c => c.AccessibleName == name || c.Text == name);
        var wheels = all.OfType<ColorWheel>().ToArray();
        Check(wheels.Length == 3 && wheels.All(w => w.Visible && w.Width > 100), "Three simultaneous wheels missing.");
        Check(dialog.Token.Settings.IsIdentity, "Default token is not neutral.");
        Check(!all.OfType<WeightGraph>().Single().Visible, "Advanced controls were expanded by default.");
        Save(dialog, Path.Combine(output, "okBalance-default.png"));
        Number("Shadows lightness").Value = 4.2m;
        Number("Tonal range overlap").Value = 75;
        Number("Strength").Value = 50; Wait();
        Check(Math.Abs(dialog.Token.Settings.Shadow.Lightness - .042) < 1e-12 && dialog.Token.Settings.Overlap == .75 && dialog.Token.Settings.Strength == .5, "Visible controls did not update the token.");
        Check(Math.Abs(dialog.Token.Settings.ShadowBoundary - 1d / 3) < 1e-12, "Display rounding altered an untouched boundary.");
        Button("Advanced adjustments").PerformClick(); Application.DoEvents();
        Check(all.OfType<WeightGraph>().Single().Visible, "Advanced panel did not open.");
        Number("Shadows b offset").Value = -.045m;
        Number("Highlights a offset").Value = .01m; Number("Highlights b offset").Value = .035m; Wait();
        Check(Math.Abs(wheels.Single(w => w.AccessibleName == "Shadows color wheel").B + .045) < 1e-12, "Numeric entry did not synchronize wheel.");
        Check(dialog.Token.Settings.Highlight.B == .035, "Numeric color did not reach the token.");
        Save(dialog, Path.Combine(output, "okBalance-advanced.png"));
        Number("Shadows a offset").Value = .1m; Number("Shadows b offset").Value = .1m; Wait();
        var shadow = dialog.Token.Settings.Shadow;
        Check(Math.Abs(Math.Sqrt(shadow.A * shadow.A + shadow.B * shadow.B) - .1) < 1e-12, "Numeric offsets escaped the wheel radius.");
        double q = dialog.Token.Settings.HighlightBoundary;
        Number("Shadows / midtones boundary").Value = Number("Shadows / midtones boundary").Maximum; Wait();
        Check(dialog.Token.Settings.HighlightBoundary == q && dialog.Token.Settings.ShadowBoundary <= q - .1 + 1e-12, "Moving a boundary moved the other boundary.");
        double p = dialog.Token.Settings.ShadowBoundary;
        Number("Midtones / highlights boundary").Value = Number("Midtones / highlights boundary").Minimum; Wait();
        Check(dialog.Token.Settings.ShadowBoundary == p && dialog.Token.Settings.HighlightBoundary >= p + .1 - 1e-12, "Highlight boundary crossed its minimum separation.");
        Button("Reset shadows").PerformClick(); Wait();
        Check(dialog.Token.Settings.Shadow == default && dialog.Token.Settings.Highlight.B == .035, "Per-range reset changed another range.");
        Button("Reset All").PerformClick(); Wait();
        Check(dialog.Token.Settings == new BalanceSettings(), "Reset All did not restore all render settings.");
        Check(Number("Strength").Value == 100 && Number("Tonal range overlap").Value == 50, "Reset did not synchronize controls.");
        dialog.ClientSize = new(690, 470); Application.DoEvents();
        Check(wheels.All(w => Math.Abs(w.WheelBounds.Width - w.WheelBounds.Height) < .01), "Resizing distorted a color wheel.");
        Check(Button("OK").Visible && Button("OK").Bottom <= Button("OK").Parent!.ClientSize.Height, "Footer clipped at minimum size.");
        Save(dialog, Path.Combine(output, "okBalance-small.png"));
        dialog.ClientSize = new(980, 900); Application.DoEvents(); Save(dialog, Path.Combine(output, "okBalance-large.png"));
        // Flush pending edits on OK, even before the coalescing timer gets a tick.
        Number("Highlights lightness").Value = -3.5m; Button("OK").PerformClick();
        Check(dialog.DialogResult == DialogResult.OK && Math.Abs(dialog.Token.Settings.Highlight.Lightness + .035) < 1e-12,
            $"OK lost a pending edit: {dialog.DialogResult}, {dialog.Token.Settings.Highlight.Lightness:R}.");
        using var reopened = new BalanceDialog { Opacity = 0 };
        reopened.Token = (BalanceToken)dialog.Token.Clone(); reopened.Show(); Application.DoEvents();
        Check(Math.Abs(Descendants(reopened).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Highlights lightness").Value + 3.5m) < .0001m, "Repeat/reopen lost token settings.");
        reopened.Scale(new SizeF(1.5f, 1.5f)); Application.DoEvents(); Save(reopened, Path.Combine(output, "okBalance-scaled.png"));
        Descendants(reopened).OfType<Button>().Single(c => c.Text == "Cancel").PerformClick();
        Check(reopened.DialogResult == DialogResult.Cancel, "Cancel did not cancel.");
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void Wait()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 100) { Application.DoEvents(); Thread.Sleep(2); }
    }
    private static void Save(Form form, string path)
    {
        using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new(0, 0, bitmap.Width, bitmap.Height));
        bitmap.Save(path, ImageFormat.Png);
    }
    private sealed class WheelProbe : ColorWheel
    {
        private Point Point(double x, double y)
        {
            var r = WheelBounds; return new((int)Math.Round(r.Left + (x + 1) * r.Width / 2), (int)Math.Round(r.Top + (1 - y) * r.Height / 2));
        }
        internal void Down(double x, double y) { var p = Point(x, y); OnMouseDown(new(MouseButtons.Left, 1, p.X, p.Y, 0)); }
        internal void MoveTo(double x, double y) { var p = Point(x, y); OnMouseMove(new(MouseButtons.Left, 0, p.X, p.Y, 0)); }
        internal void Up() => OnMouseUp(new(MouseButtons.Left, 1, 0, 0, 0));
        internal void Key(Keys key) => OnKeyDown(new(key));
        internal void DoubleClickCenter() { var p = Point(0, 0); OnMouseDoubleClick(new(MouseButtons.Left, 2, p.X, p.Y, 0)); }
    }
}
