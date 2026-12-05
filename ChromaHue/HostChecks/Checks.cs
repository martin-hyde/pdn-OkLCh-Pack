using PerceptualColor.Controls;
using ChromaHue.Core;
using PaintDotNet.Effects;
using ImageFormat = System.Drawing.Imaging.ImageFormat;

namespace ChromaHue;

internal static class Checks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLCH_SCRGB_CONTRACT") == "1") { ScRgbContractChecks.Run(); return 0; }
        if (Environment.GetEnvironmentVariable("CHROMAHUE_BENCHMARK") == "1") { RenderBenchmark.Run(output); return 0; }
        if (Environment.GetEnvironmentVariable("CHROMAHUE_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        using (var effect = new ChromaHueEffect())
        using (var icon = new Bitmap(typeof(ChromaHueEffect), "ChromaHue.png"))
        {
            if (icon.Width != 32 || icon.Height != 32 || icon.GetPixel(16, 16).A == 0)
                throw new Exception("Missing or invalid embedded icon.");
            var support = new PluginSupportInfo();
            if (support.Author != "MartinHyde" || support.WebsiteUri.AbsoluteUri != "https://github.com/martin-hyde/pdn-OkLCh-Pack" ||
                support.Version != typeof(ChromaHueEffect).Assembly.GetName().Version ||
                !Attribute.IsDefined(typeof(ChromaHueEffect), typeof(PaintDotNet.PluginSupportInfoAttribute)))
                throw new Exception("Incorrect release support metadata.");
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        FluentUiChecks.Run();
        var attribute = Attribute.GetCustomAttribute(typeof(ChromaHueEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        Require(attribute?.Category == EffectCategory.Adjustment, "Plugin must be an adjustment.");
        var token = new ChromaToken { Settings = new() { HueDegrees = 42 }, ShowGamutWarning = true };
        var clone = (ChromaToken)token.Clone(); clone.Settings = clone.Settings with { Chroma = 0 }; clone.ShowGamutWarning = false;
        Require(token.Settings.Chroma == 1 && token.ShowGamutWarning, "Clone changed original token.");
        using var dialog = new ChromaDialog(CreateFixture());
        dialog.Opacity = 0; dialog.Show(); FluentUiChecks.CheckDialog(dialog); dialog.PerformLayout(); Pump(100);
        Save(dialog, Path.Combine(output, "chroma-hue-dialog.png"));
        var toggle = Descendants(dialog).OfType<Button>().Single(c => c.Text.Contains("Advanced adjustments"));
        var warning = Descendants(dialog).OfType<CheckBox>().Single();
        Require(!warning.Visible, "Advanced settings must start collapsed.");
        toggle.PerformClick(); dialog.PerformLayout();
        warning.Checked = true;
        WaitForWarning(dialog);
        Save(dialog, Path.Combine(output, "chroma-hue-advanced.png"));
        var hue = Number(dialog, "Hue"); var slider = Descendants(dialog).OfType<AdjustmentSlider>().Single(c => c.AccessibleName == "Hue slider");
        // A drag produces new values faster than the preview interval. At least
        // one intermediate value must reach the render token before it stops.
        bool previewDuringDrag = false;
        for (int value = 1; value <= 16; value++)
        {
            slider.Value = value;
            Pump(10);
            previewDuringDrag |= dialog.Token.Settings.HueDegrees > 0;
        }
        Require(previewDuringDrag, "Continuous slider movement starved the canvas preview.");
        slider.Value = 0; Pump(100);
        Require(slider.AccessibilityObject.Role == AccessibleRole.Slider, "Slider accessibility role missing.");
        slider.AccessibilityObject.Value = "999"; Pump(100);
        Require(hue.Value == 180 && dialog.Token.Settings.HueDegrees == 180, "Accessible value did not clamp/synchronize.");
        slider.Focus();
        SendMessage(slider.Handle, 0x100, (nint)Keys.Home, 0); Pump(100);
        Require(hue.Value == -180, "Home key failed.");
        SendMessage(slider.Handle, 0x100, (nint)Keys.Right, 0); Pump(100);
        Require(hue.Value == -179, "Arrow key failed.");
        SendMessage(slider.Handle, 0x100, (nint)Keys.End, 0); Pump(100);
        Require(hue.Value == 180, "End key failed.");
        SendMessage(slider.Handle, 0x100, (nint)Keys.Right, 0); Pump(100);
        Require(hue.Value == -180 && dialog.Token.Settings.HueDegrees == -180, "Hue slider maximum did not wrap.");
        SendMessage(slider.Handle, 0x100, (nint)Keys.Down, 0); Pump(100);
        Require(hue.Value == 180 && dialog.Token.Settings.HueDegrees == 180, "Hue slider minimum did not wrap.");
        var hueEdit = hue.Controls.OfType<TextBox>().Single();
        FluentUiChecks.Key(hueEdit, Keys.Up); Pump(100);
        Require(hue.Value == -180 && slider.Value == -180 && dialog.Token.Settings.HueDegrees == -180, "Hue number maximum did not wrap/synchronize.");
        FluentUiChecks.Key(hueEdit, Keys.Down); Pump(100);
        Require(hue.Value == 180 && slider.Value == 180 && dialog.Token.Settings.HueDegrees == 180, "Hue number minimum did not wrap/synchronize.");
        SendMessage(slider.Handle, 0x201, 1, 0); SendMessage(slider.Handle, 0x202, 0, 0); Pump(100);
        Require(hue.Value == -180, "Mouse track start failed.");
        SendMessage(slider.Handle, 0x201, 1, slider.Width - 1); SendMessage(slider.Handle, 0x202, 0, slider.Width - 1); Pump(100);
        Require(hue.Value == 180, "Mouse track end failed.");
        hue.Value = 42; Pump(100);
        Require(slider.Value == 42 && dialog.Token.Settings.HueDegrees == 42, "Numeric hue did not synchronize.");
        Descendants(dialog).OfType<Button>().Single(c => c.AccessibleName == "Reset Hue").PerformClick(); Pump(100);
        Require(hue.Value == 0 && slider.Value == 0 && dialog.Token.Settings.HueDegrees == 0, "Per-control reset failed.");
        slider.Value = -65; Pump(100);
        Require(hue.Value == -65 && dialog.Token.Settings.HueDegrees == -65, "Slider hue did not synchronize.");
        Number(dialog, "Chroma").Value = 150;
        Number(dialog, "Vibrance").Value = 30;
        Number(dialog, "Lightness").Value = -10;
        var preservation = Descendants(dialog).OfType<ComboBox>().Single(); preservation.SelectedIndex = 1;
        WaitForWarning(dialog);
        Require(dialog.Token.Settings.Chroma == 1.5 && dialog.Token.Settings.Vibrance == .3 && dialog.Token.Settings.Lightness == -.1 &&
            dialog.Token.Settings.Preservation == ChromaPreservation.GamutRelative, "Control scale/token mismatch.");
        Save(dialog, Path.Combine(output, "chroma-hue-adjusted.png"));
        // Start several incompatible analyses, then ensure the last snapshot wins.
        Number(dialog, "Lightness").Value = 100; Pump(250);
        Number(dialog, "Lightness").Value = 0; Number(dialog, "Chroma").Value = 0;
        WaitForWarning(dialog);
        Require(Status(dialog).Text.Contains("0.00%"), "Stale gamut count published after zero chroma.");
        Descendants(dialog).OfType<Button>().Single(c => c.Text == "Reset").PerformClick(); Pump(100);
        Require(dialog.Token.Settings.IsIdentity && dialog.Token.Settings.Preservation == ChromaPreservation.Absolute && !dialog.Token.ShowGamutWarning,
            "Reset failed to restore all settings.");
        Require(!Status(dialog).Visible, "Disabled readout is visible.");
        // OK flushes a value before the coalescing timer has fired.
        hue.Value = 73;
        Descendants(dialog).OfType<Button>().Single(c => c.Text == "OK").PerformClick();
        Require(dialog.Token.Settings.HueDegrees == 73 && dialog.DialogResult == DialogResult.OK, "OK lost the pending change.");
        using var canceledDialog = new ChromaDialog(CreateFixture());
        canceledDialog.Opacity = 0; canceledDialog.Show();
        Number(canceledDialog, "Hue").Value = 123;
        Descendants(canceledDialog).OfType<Button>().Single(c => c.Text == "Cancel").PerformClick();
        Require(canceledDialog.DialogResult == DialogResult.Cancel, "Cancel did not discard the dialog.");
        CheckAnalysis();
        Console.WriteLine("PASS: adjustment registration, immutable token clones, synchronized sliders/numbers, continuous-drag preview, scales, reset, OK flush, Cancel, stale diagnostics, selection/alpha eligibility and cancellation. Rendered dialog previews.");
        return 0;
    }

    private static void CheckAnalysis()
    {
        // Red: partial alpha/selection eligible; gray: eligible but never reduced.
        // Blue: fully transparent; green: unselected.
        var image = new GamutAnalysis([0, 0, 255, 31, 128, 128, 128, 255, 255, 0, 0, 0, 0, 255, 0, 255], [1, 255, 255, 0], 2, 2);
        var count = image.Calculate(new() { Chroma = 2 }, CancellationToken.None);
        Require(count == new GamutCount(2, 1), "Gamut count eligibility or partial coverage is wrong.");
        Require(image.Calculate(new(), CancellationToken.None) == new GamutCount(2, 0), "Identity warning is nonzero.");
        Require(image.Calculate(new() { Chroma = 0 }, CancellationToken.None) == new GamutCount(2, 0), "Desaturation warning is nonzero.");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        bool rejected = false;
        try { image.Calculate(new() { HueDegrees = 42 }, cancellation.Token); } catch (OperationCanceledException) { rejected = true; }
        Require(rejected, "Analysis ignored cancellation.");
    }

    private static GamutAnalysis CreateFixture()
    {
        const int width = 256, height = 128;
        var pixels = new byte[width * height * 4]; var mask = new byte[width * height];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int p = y * width + x;
            pixels[p * 4] = (byte)x; pixels[p * 4 + 1] = (byte)(y * 2); pixels[p * 4 + 2] = (byte)(255 - x);
            pixels[p * 4 + 3] = y == 0 ? (byte)0 : (byte)255;
            mask[p] = y < 4 ? (byte)128 : (byte)255;
        }
        return new(pixels, mask, width, height);
    }
    private static NumericUpDown Number(Form form, string name) => Descendants(form).OfType<NumericUpDown>().Single(c => c.AccessibleName == name);
    private static Label Status(Form form) => Descendants(form).OfType<Label>().Single(c => c.MaximumSize.Width == 326);
    private static void WaitForWarning(Form form)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 10000)
        {
            Application.DoEvents();
            if (Status(form).Text.Contains("require chroma reduction")) { Pump(60); return; }
            if (Status(form).Text.Contains("unavailable")) throw new Exception(Status(form).Text);
            Thread.Sleep(10);
        }
        throw new Exception("Gamut worker did not settle.");
    }
    private static void Pump(int milliseconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(5); }
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control c in parent.Controls) { yield return c; foreach (Control child in Descendants(c)) yield return child; }
    }
    private static void Save(Form form, string file)
    {
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(file, ImageFormat.Png);
        Console.WriteLine($"{Path.GetFileName(file)}: {bitmap.Width} × {bitmap.Height}");
    }
    private static void Require(bool success, string message) { if (!success) throw new Exception(message); }
}
