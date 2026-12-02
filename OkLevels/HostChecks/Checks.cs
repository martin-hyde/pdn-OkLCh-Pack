using PerceptualColor.Controls;
using OkLevels.Core;
using PaintDotNet.Effects;
using ImageFormat = System.Drawing.Imaging.ImageFormat;

namespace OkLevels;

internal static class Checks
{
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLEVELS_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        using (var effect = new OkLevelsEffect())
        using (var icon = new Bitmap(typeof(OkLevelsEffect), "okLevels.png"))
        {
            if (icon.Width != 32 || icon.Height != 32 || icon.GetPixel(16, 16).A == 0)
                throw new Exception("Missing or invalid embedded icon.");
            var support = new PluginSupportInfo();
            if (support.Author != "MartinHyde" || support.WebsiteUri.AbsoluteUri != "https://github.com/martin-hyde/pdn-OkLCh-Pack" ||
                support.Version != typeof(OkLevelsEffect).Assembly.GetName().Version ||
                !Attribute.IsDefined(typeof(OkLevelsEffect), typeof(PaintDotNet.PluginSupportInfoAttribute)))
                throw new Exception("Incorrect release support metadata.");
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        FluentUiChecks.Run();
        var attribute = Attribute.GetCustomAttribute(typeof(OkLevelsEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        if (attribute?.Category != EffectCategory.Adjustment) throw new Exception("Plugin must be an adjustment.");
        var s = new LevelsSettings { Gamma = 2 };
        var token = new LevelsToken { Settings = s };
        var clone = (LevelsToken)token.Clone();
        clone.Settings = clone.Settings with { Gamma = .5 };
        if (token.Settings.Gamma != 2) throw new Exception("Token clone changed the source.");
        using var dialog = new LevelsDialog(CreateFixture());
        dialog.Opacity = 0;
        dialog.Show(); FluentUiChecks.CheckDialog(dialog);
        dialog.PerformLayout();
        WaitForHistogram(dialog);
        Save(dialog, Path.Combine(output, "okLevels-dialog.png"));
        var toggle = Descendants(dialog).OfType<Button>().Single(c => c.Text.Contains("Advanced adjustments"));
        toggle.PerformClick(); dialog.PerformLayout();
        Save(dialog, Path.Combine(output, "okLevels-advanced.png"));
        var split = Descendants(dialog).OfType<CheckBox>().Single(c => c.Text == "Split gamma");
        split.Checked = true; dialog.PerformLayout();
        if (Descendants(dialog).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Gamma").Visible)
            throw new Exception("Single gamma must be hidden in split mode.");
        WaitForHistogram(dialog); Save(dialog, Path.Combine(output, "okLevels-split.png"));
        var mode = Descendants(dialog).OfType<ComboBox>().First();
        mode.SelectedIndex = 1; dialog.PerformLayout();
        WaitForHistogram(dialog);
        Save(dialog, Path.Combine(output, "okLevels-rgb.png"));
        if (Descendants(dialog).OfType<CheckBox>().Count(c => c.Visible && c.Text is "R" or "G" or "B") != 3)
            throw new Exception("RGB channel controls missing.");
        var inputBlack = Descendants(dialog).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Input black point");
        inputBlack.Value = 20;
        WaitForHistogram(dialog);
        if (Math.Abs(dialog.Token.Settings.InputBlack - 20d / 255) > 1e-12) throw new Exception("Numeric edit did not reach the preview token.");
        var reset = Descendants(dialog).OfType<Button>().Single(c => c.Text == "Reset");
        reset.PerformClick(); WaitForHistogram(dialog);
        if (dialog.Token.Settings.Mode != ColorMode.Rgb || !dialog.Token.Settings.IsIdentity) throw new Exception("Reset must preserve color mode and restore neutral settings.");
        inputBlack.Value = inputBlack.Maximum;
        FluentUiChecks.Key(inputBlack.Controls.OfType<TextBox>().Single(), Keys.Up);
        WaitForHistogram(dialog);
        if (inputBlack.Value != 0 || dialog.Token.Settings.InputBlack != 0)
            throw new Exception("Linked input-black endpoint did not wrap to its usable minimum.");
        var inputWhite = Descendants(dialog).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Input white point");
        inputWhite.Value = inputWhite.Minimum;
        FluentUiChecks.Key(inputWhite.Controls.OfType<TextBox>().Single(), Keys.Down);
        WaitForHistogram(dialog);
        if (inputWhite.Value != 255 || dialog.Token.Settings.InputWhite != 1)
            throw new Exception("Linked input-white endpoint did not wrap to its usable maximum.");
        reset.PerformClick(); WaitForHistogram(dialog);
        Descendants(dialog).OfType<Button>().Single(c => c.Text == "Auto").PerformClick();
        WaitForHistogram(dialog);
        double autoBlack = dialog.Token.Settings.InputBlack * 255, autoWhite = dialog.Token.Settings.InputWhite * 255;
        if (Math.Abs(autoBlack - Math.Round(autoBlack)) > 1e-10 || Math.Abs(autoWhite - Math.Round(autoWhite)) > 1e-10)
            throw new Exception("Auto endpoints disagree with the displayed RGB values.");
        CheckSelectionAnalysis();
        using var options = new AutoOptionsDialog(new());
        options.Opacity = 0; options.Show(); FluentUiChecks.CheckDialog(options); options.PerformLayout(); Save(options, Path.Combine(output, "okLevels-auto.png"));
        Console.WriteLine("PASS: adjustment category, token snapshots, dialog creation and mode controls. Rendered dialog previews.");
        return 0;
    }

    private static void CheckSelectionAnalysis()
    {
        var analysis = new ImageAnalysis([0, 0, 0, 255, 128, 128, 128, 255, 255, 255, 255, 0, 255, 255, 255, 255], [255, 128, 255, 0], 2, 2);
        var selected = analysis.Calculate(new(), new(), false, CancellationToken.None);
        if (Math.Abs(selected.Weight - (1 + 128d / 255)) > 1e-12) throw new Exception("Selection coverage was not weighted.");
        var all = analysis.Calculate(new(), new() { RespectSelection = false, IgnoreTransparent = false }, false, CancellationToken.None);
        if (all.Weight != 4) throw new Exception("Analysis options did not include the full layer.");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { analysis.Calculate(new(), new(), false, cancelled.Token); throw new Exception("Analysis ignored cancellation."); }
        catch (OperationCanceledException) { }
    }

    private static ImageAnalysis CreateFixture()
    {
        const int width = 256, height = 128;
        var pixels = new byte[width * height * 4]; var mask = new byte[width * height];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int p = y * width + x; double v = x / 255d;
            pixels[p * 4] = (byte)(Math.Sqrt(v) * 255); pixels[p * 4 + 1] = (byte)(v * 255);
            pixels[p * 4 + 2] = (byte)(v * v * 255); pixels[p * 4 + 3] = y == 0 ? (byte)0 : (byte)255;
            mask[p] = y < 4 ? (byte)128 : (byte)255;
        }
        return new(pixels, mask, width, height);
    }

    private static void WaitForHistogram(Form form)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 10000)
        {
            Application.DoEvents();
            if (Descendants(form).OfType<LevelsGraph>().Any(g => g.OutputHistogram is not null) &&
                !Descendants(form).OfType<Label>().Any(l => l.Text == "Updating…")) return;
            Thread.Sleep(10);
        }
        throw new Exception("Histogram worker did not settle.");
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
}
