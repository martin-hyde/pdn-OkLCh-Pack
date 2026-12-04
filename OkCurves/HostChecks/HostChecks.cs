using PaintDotNet.Effects.Gpu;
using PerceptualColor.Controls;
using System.Collections.Immutable;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using OkCurves.Core;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;

namespace OkCurves;

internal static class HostChecks
{
    private static int count;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
    internal static int Run(string output)
    {
        if (Environment.GetEnvironmentVariable("OKLCH_GPU_CHECK") == "1") { GpuChecks.Run(); return 0; }
        using (var effect = new CurvesEffect())
        using (var icon = new Bitmap(typeof(CurvesEffect), "okCurves.png"))
        {
            if (icon.Width != 32 || icon.Height != 32 || icon.GetPixel(16, 16).A == 0)
                throw new Exception("Missing or invalid embedded icon.");
            var support = new PluginSupportInfo();
            if (support.Author != "MartinHyde" || support.WebsiteUri.AbsoluteUri != "https://github.com/martin-hyde/pdn-OkLCh-Pack" ||
                support.Version != typeof(CurvesEffect).Assembly.GetName().Version ||
                !Attribute.IsDefined(typeof(CurvesEffect), typeof(PaintDotNet.PluginSupportInfoAttribute)))
                throw new Exception("Incorrect release support metadata.");
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        FluentUiChecks.Run();
        var category = Attribute.GetCustomAttribute(typeof(CurvesEffect), typeof(EffectCategoryAttribute)) as EffectCategoryAttribute;
        Check(category?.Category == EffectCategory.Adjustment, "Missing adjustment registration.");
        var token = new CurvesToken(); var clone = (CurvesToken)token.Clone();
        clone.Settings = new() { First = new([new(0, 0), new(.5, .8), new(1, 1)]) };
        Check(token.Settings.IsIdentity, "Token clone mutated original.");
        using (var effect = new CurvesEffect()) Check(effect is GpuImageEffect<CurvesToken>, "GPU renderer not registered.");
        CheckTiles(); CheckGestures(output); CheckDialog(output); CheckLiveHistograms(output);
        Console.WriteLine($"PASS: {count:N0} host checks: dialog, map drafts, tokens, gestures, Bézier handles, pencil, presets and menu lifetime, live result histograms, tiles, profiles, alpha, cancellation. Rendered UI previews.");
        return 0;
    }

    private static unsafe void CheckTiles()
    {
        const int width = 19, height = 73;
        byte[] pixels = new byte[width * height * 4]; new Random(923).NextBytes(pixels);
        for (int i = 0; i < pixels.Length; i += 28) pixels[i + 3] = 0;
        byte[] original = (byte[])pixels.Clone();
        using IImagingFactory factory = ImagingFactory.CreateRef();
        using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
        using var p3 = factory.CreateColorContext(KnownColorSpace.DisplayP3);
        using var source = new ArrayBitmapSource(pixels, width, height);
        foreach (bool identity in new[] { false, true })
        foreach (var bounds in new[] { new RectInt32(0, 0, width, height), new RectInt32(3, 2, 7, 65), new RectInt32(18, 72, 1, 1) })
        {
            var kernel = new CurvesKernel(identity ? new() : new() { First = new([new(0, 0), new(.5, .8), new(1, 1)]) });
            int stride = bounds.Width * 4 + 12;
            byte[] output = Enumerable.Repeat((byte)0xCD, 16 + stride * bounds.Height + 16).ToArray();
            byte[] expected = (byte[])output.Clone();
            for (int y = 0; y < bounds.Height; y++) for (int x = 0; x < bounds.Width; x++)
                kernel.TransformPixel(pixels.AsSpan(((bounds.Top + y) * width + bounds.Left + x) * 4, 4), expected.AsSpan(16 + y * stride + x * 4, 4));
            fixed (byte* pointer = output)
            {
                var region = new RegionPtr<ColorBgra32>((ColorBgra32*)(pointer + 16), bounds.Width, bounds.Height, stride);
                TileRenderer.Render(source, srgb, srgb, bounds, region, kernel, CancellationToken.None);
                Check(expected.SequenceEqual(output), "Tile output differs from reference or overwrote row padding.");
                Array.Fill(output, (byte)0xCD);
                using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); bool canceled = false;
                try { TileRenderer.Render(source, srgb, srgb, bounds, region, kernel, cancellation.Token); }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled && output.All(b => b == 0xCD), "Cancellation wrote output.");
            }
        }
        foreach (bool identity in new[] { false, true })
        {
            byte[] output = new byte[pixels.Length];
            var kernel = new CurvesKernel(identity ? new() : new() { First = new([new(0, 0), new(.5, .7), new(1, 1)]) });
            fixed (byte* p = output)
                TileRenderer.Render(source, p3, srgb, new(0, 0, width, height), new((ColorBgra32*)p, width, height, width * 4), kernel, CancellationToken.None);
            if (identity) Check(output.SequenceEqual(pixels), "Profile conversion changed identity output.");
            else
            {
                Check(!output.SequenceEqual(pixels), "Profile conversion lost adjustment.");
                for (int i = 0; i < output.Length; i += 4)
                {
                    Check(output[i + 3] == pixels[i + 3], "Profile conversion changed alpha.");
                    if (pixels[i + 3] == 0) Check(output.AsSpan(i, 4).SequenceEqual(pixels.AsSpan(i, 4)), "Profile conversion changed hidden RGB.");
                }
            }
        }
        Check(pixels.SequenceEqual(original) && !source.IsDisposed, "Rendering changed or disposed source pixels.");
    }

    private static void CheckGestures(string output)
    {
        using var form = new Form { ClientSize = new(500, 500), Opacity = 0 };
        using var graph = new GraphProbe { Dock = DockStyle.Fill };
        form.Controls.Add(graph); form.Show(); Application.DoEvents();
        CurvesSettings settings = new();
        graph.SetState(settings); graph.CurvesChanged += (a, b) => settings = settings with { First = a, Second = b };
        graph.Down(.5, .7); graph.Up(.5, .7);
        Check(settings.First.Points.Length == 3, "Click did not add point.");
        graph.Down(.5, .7); graph.MoveTo(.6, .8); graph.Up(.6, .8);
        Check(Math.Abs(settings.First.Points[1].X - .6) < .01 && Math.Abs(settings.First.Points[1].Y - .8) < .01, "Dragging failed.");
        graph.Key(Keys.Down); Check(settings.First.Points[1].Y < .8, "Keyboard move failed.");
        var beforeHandle = settings.First;
        var evaluator = new CurveEvaluator(beforeHandle, false); var knot = beforeHandle.Points[1];
        double dx = (1 - knot.X) / 3, hy = knot.Y + dx * evaluator.Tangent(1);
        graph.Down(knot.X + dx, hy); graph.MoveTo(knot.X + dx, .65); graph.Up(knot.X + dx, .65);
        Check(settings.First.Points[1].Slope is not null, "Dragging a Bézier handle did not set a tangent.");
        graph.Key(Keys.Delete); Check(settings.First.Points.Length == 2, "Delete did not remove point.");
        graph.Down(0, 0); graph.MoveTo(0, .2); graph.Up(0, .2);
        Check(settings.First.Points[0].Y > .18 && settings.First.Points[0].X == 0, "Border hit testing prevented moving an endpoint.");
        graph.Down(1, 1); graph.MoveTo(1, .8); graph.Up(1, .8);
        Check(settings.First.Points[^1].Y < .82 && settings.First.Points[^1].X == 1, "Right endpoint could not be dragged.");
        settings = new(); graph.SetState(settings, true);
        graph.Down(0, 0); graph.Key(Keys.Delete); graph.Up(0, 0);
        Check(settings.First.Points.Length == 2, "Endpoint was deleted.");
        graph.PencilTool = true;
        graph.Down(.2, .8); graph.MoveTo(.8, .2); graph.MoveTo(.4, .6); graph.Up(.4, .6);
        Check(settings.First.Points.Length == 257 && new CurveEvaluator(settings.First, false).Evaluate(.4) > .58, "Pencil gesture failed.");
        settings = CurvesSettings.Identity(TransferMap.HueToChroma); graph.SetState(settings, true); graph.PencilTool = false;
        graph.Down(1, .5); graph.MoveTo(1, .8); graph.Up(1, .8);
        Check(settings.First.Points[0].Y == settings.First.Points[^1].Y && settings.First.Points[0].Y > .78, "Dragging a hue endpoint did not move its partner.");
        graph.PencilTool = false; settings = CurvesSettings.Identity(TransferMap.OpponentChannels) with
        { First = new([new(0, 0), new(.4, .6), new(1, 1)]), Second = new([new(0, 0), new(.7, .3), new(1, 1)]) };
        graph.EditFirst = graph.EditSecond = true; graph.SetState(settings, true);
        graph.Down(.4, .6); graph.MoveTo(.5, .7); graph.Up(.5, .7);
        settings.Validate();
        Check(settings.Second.Points.Any(p => Math.Abs(p.X - .5) < .01 && p.Y > .68), "Editing both opponent curves with different knots failed.");
        graph.EditFirst = false; graph.EditSecond = false;
        var frozen = settings;
        graph.Down(.2, .8); graph.Up(.2, .8);
        Check(settings == frozen, "Unselected channels remained editable.");
        Check(!new CurvesKernel(settings).IsIdentity, "Editing toggles disabled rendering.");
        graph.EditFirst = graph.EditSecond = true; graph.SetState(settings, true);
        graph.Down(.25, .8); graph.Up(.25, .8); graph.Key(Keys.Up);
        settings.Validate(); Check(settings.First.Points.Any(p => Math.Abs(p.X - .25) < .01) && settings.Second.Points.Any(p => Math.Abs(p.X - .25) < .01), "Joint insertion lost selected point.");
        form.Close();
    }

    private static void CheckDialog(string output)
    {
        byte[] pixels = new byte[256 * 4], mask = Enumerable.Repeat((byte)255, 256).ToArray();
        for (int x = 0; x < 256; x++) { pixels[x * 4] = (byte)x; pixels[x * 4 + 1] = (byte)x; pixels[x * 4 + 2] = (byte)x; pixels[x * 4 + 3] = 255; }
        string presetDirectory = Path.Combine(output, "presets"); Directory.CreateDirectory(presetDirectory);
        var presetSettings = CurvesSettings.Identity(TransferMap.HueToChroma) with { First = new([new(0, .5), new(.2, .8), new(.7, .2), new(1, .5)]) };
        Presets.Save(Path.Combine(presetDirectory, "fixture.okcurves.json"), "Fixture preset", presetSettings);
        using var dialog = new CurvesDialog(new(pixels, mask), presetDirectory) { Opacity = 0 };
        dialog.Show(); FluentUiChecks.CheckDialog(dialog); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        var map = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Transfer map");
        var interpolation = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Interpolation");
        var tool = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Drawing tool");
        var graph = all.OfType<CurveGraph>().Single();
        var presetOptions = all.OfType<Button>().Single(c => c.AccessibleName == "Preset options");
        var presetMenu = dialog.ShowPresetMenu(presetOptions);
        Application.DoEvents();
        presetMenu.Close(ToolStripDropDownCloseReason.AppClicked);
        Check(!presetMenu.IsDisposed, "Closing preset options disposed the menu during WinForms close processing.");
        Check(!presetMenu.Items["DeletePreset"]!.Enabled, "Custom curve must not enable preset deletion.");
        foreach (var reason in new[] { ToolStripDropDownCloseReason.AppClicked, ToolStripDropDownCloseReason.AppFocusChange,
            ToolStripDropDownCloseReason.Keyboard, ToolStripDropDownCloseReason.ItemClicked, ToolStripDropDownCloseReason.CloseCalled })
        {
            presetOptions.PerformClick();
            Check(presetMenu.Visible, "Preset options button did not reopen the menu.");
            presetMenu.Close(reason); Application.DoEvents();
            Check(!presetMenu.IsDisposed && !presetMenu.Visible, $"Preset menu lifetime failed for {reason}.");
            Check(ReferenceEquals(presetMenu, dialog.ShowPresetMenu(presetOptions)), "Reopening allocated another menu.");
            presetMenu.Close();
        }
        int callbacks = 0;
        var callbackItem = presetMenu.Items.Add("Regression callback", null, (_, _) => callbacks++);
        dialog.ShowPresetMenu(presetOptions); presetMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
        callbackItem.PerformClick();
        Check(callbacks == 1 && !callbackItem.IsDisposed, "Closing the dropdown disposed its items before their click callbacks.");
        presetMenu.Items.Remove(callbackItem); callbackItem.Dispose();
        Save(dialog, Path.Combine(output, "okCurves-default.png"));
        interpolation.SelectedIndex = 1; Wait();
        Check(dialog.Token.Settings.First.Interpolation == CurveInterpolation.Linear, "Interpolation did not reach token.");
        map.SelectedIndex = 4; Wait(); map.SelectedIndex = 0; Wait();
        Check(dialog.Token.Settings.First.Interpolation == CurveInterpolation.Linear, "Map draft lost interpolation.");
        var preset = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Preset");
        preset.SelectedIndex = 1; Wait();
        Check(dialog.Token.Settings.Map == TransferMap.HueToChroma && !dialog.Token.Settings.IsIdentity, "Preset was not applied.");
        dialog.ShowPresetMenu(presetOptions);
        Check(presetMenu.Items["DeletePreset"]!.Enabled, "Saved preset did not enable deletion on reopening the menu.");
        presetMenu.Close();
        Save(dialog, Path.Combine(output, "okCurves-hue.png"));
        map.SelectedIndex = 0; Wait(); Check(dialog.Token.Settings.IsIdentity, "Unselected map draft affected rendering.");
        Check(preset.SelectedIndex == 0, "Switching maps left a misleading preset label.");
        map.SelectedIndex = 4; Wait(); Check(!dialog.Token.Settings.IsIdentity, "Switching maps lost draft points.");
        map.SelectedIndex = 2; Wait();
        Check(all.OfType<CheckBox>().Single(c => c.Text == "b").Visible, "Opponent channel checkbox missing.");
        Save(dialog, Path.Combine(output, "okCurves-opponent.png"));
        map.SelectedIndex = 4; Wait();
        all.OfType<CheckBox>().Single(c => c.Text == "Histogram").Checked = true;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (graph.Histogram is null && watch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(5); }
        Check(graph.Histogram is not null, "Histogram did not load.");
        tool.SelectedIndex = 1; Check(graph.PencilTool, "Pencil tool selector failed.");
        Save(dialog, Path.Combine(output, "okCurves-pencil.png"));
        tool.SelectedIndex = 0;
        all.OfType<Button>().Single(c => c.Text == "Reset").PerformClick(); Wait();
        Check(dialog.Token.Settings.IsIdentity && dialog.Token.Settings.Map == TransferMap.HueToChroma, "Reset did not preserve current map.");
        dialog.ClientSize = new(440, 520); Application.DoEvents();
        Check(Math.Abs(graph.Plot.Width - graph.Plot.Height) < .01, "Graph is not square after resizing.");
        Save(dialog, Path.Combine(output, "okCurves-small.png"));
        dialog.ClientSize = new(800, 800); Application.DoEvents();
        Save(dialog, Path.Combine(output, "okCurves-large.png"));
        dialog.ShowPresetMenu(presetOptions);
        dialog.Close();
        Check(presetMenu.IsDisposed, "Disposing the dialog leaked its open preset menu.");
        using var reopened = new CurvesDialog(new(pixels, mask), presetDirectory) { Opacity = 0 };
        reopened.Show(); Application.DoEvents();
        var reopenedButton = Descendants(reopened).OfType<Button>().Single(c => c.AccessibleName == "Preset options");
        var reopenedMenu = reopened.ShowPresetMenu(reopenedButton);
        reopenedMenu.Close(ToolStripDropDownCloseReason.AppClicked);
        Check(!reopenedMenu.IsDisposed, "A newly opened dialog reused a disposed preset menu.");
        reopened.Close(); Check(reopenedMenu.IsDisposed, "Second dialog leaked its preset menu.");
    }
    private static void Wait()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 100) { Application.DoEvents(); Thread.Sleep(2); }
    }
    private static void CheckLiveHistograms(string output)
    {
        byte[] pixels = new byte[256 * 4], mask = Enumerable.Repeat((byte)255, 256).ToArray();
        for (int x = 0; x < 256; x++) { pixels[x * 4] = (byte)x; pixels[x * 4 + 1] = (byte)x; pixels[x * 4 + 2] = (byte)x; pixels[x * 4 + 3] = 255; }
        using var dialog = new CurvesDialog(new(pixels, mask), Path.Combine(output, "presets")) { Opacity = 0 };
        dialog.Show(); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        var graph = all.OfType<CurveGraph>().Single();
        var histogram = all.OfType<CheckBox>().Single(c => c.Text == "Histogram");
        var maps = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Transfer map");
        var reset = all.OfType<Button>().Single(c => c.Text == "Reset");
        histogram.Checked = true; WaitForResult(dialog, graph);
        var input = graph.Histogram!;
        Check(ReferenceEquals(input, graph.ResultHistogram), "Identity did not reuse the source histogram.");
        var plot = graph.Plot;
        void Mouse(uint message, double x, double y)
        {
            int px = (int)Math.Round(plot.Left + x * plot.Width), py = (int)Math.Round(plot.Bottom - y * plot.Height);
            SendMessage(graph.Handle, message, message == 0x202 ? 0 : 1, (nint)((py << 16) | (px & 0xFFFF)));
        }
        Mouse(0x201, .5, .75); Mouse(0x202, .5, .75); WaitForResult(dialog, graph);
        Check(ReferenceEquals(input, graph.Histogram), "Curve edits recalculated or replaced the source histogram.");
        Check(!input.For(TransferMap.LightnessToLightness, 0).SequenceEqual(graph.ResultHistogram!.For(TransferMap.LightnessToLightness, 0)), "Curve edit did not change the result histogram.");
        Check(graph.ResultHistogramSettings == dialog.Token.Settings && !dialog.Token.Settings.IsIdentity, "Histogram and preview tokens disagree.");
        var bright = graph.ResultHistogram;
        Save(dialog, Path.Combine(output, "okCurves-live-histogram.png"));
        Mouse(0x201, .5, .75); Mouse(0x200, .55, .3); Mouse(0x202, .55, .3); WaitForResult(dialog, graph);
        Check(!bright.Channels[0].SequenceEqual(graph.ResultHistogram!.Channels[0]), "Dragging a point did not refresh the result histogram.");
        // Exercise the real graph menu callbacks for undo and redo without changing focus.
        graph.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Undo").PerformClick(); WaitForResult(dialog, graph);
        Check(bright.Channels[0].SequenceEqual(graph.ResultHistogram!.Channels[0]), "Undo did not restore the result histogram.");
        graph.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Redo").PerformClick(); WaitForResult(dialog, graph);
        Check(!bright.Channels[0].SequenceEqual(graph.ResultHistogram!.Channels[0]), "Redo did not refresh the result histogram.");
        histogram.Checked = false;
        Check(graph.ResultHistogram is null && !graph.ShowHistogram, "Hiding histograms retained a stale result overlay.");
        reset.PerformClick(); histogram.Checked = true; WaitForResult(dialog, graph);
        Check(ReferenceEquals(input, graph.ResultHistogram), "Reset did not restore the source distribution.");
        // Changes made before an earlier worker returns must never replace a later reset.
        Mouse(0x201, .5, .8); Mouse(0x202, .5, .8);
        for (int i = 0; i < 20; i++) { maps.SelectedIndex = i % 10; Application.DoEvents(); }
        maps.SelectedIndex = 0; reset.PerformClick(); WaitForResult(dialog, graph);
        Wait(); Wait();
        Check(graph.ResultHistogramSettings == dialog.Token.Settings && ReferenceEquals(input, graph.ResultHistogram), "An older histogram calculation overwrote the latest map/reset.");
        var tools = all.OfType<ComboBox>().Single(c => c.AccessibleName == "Drawing tool");
        tools.SelectedIndex = 1;
        Mouse(0x201, .2, .8); Mouse(0x200, .8, .2); Mouse(0x202, .8, .2); WaitForResult(dialog, graph);
        Check(!ReferenceEquals(input, graph.ResultHistogram) && dialog.Token.Settings.First.Points.Length == 257, "Pencil did not update the result histogram.");
        histogram.Checked = false; reset.PerformClick();
        histogram.Checked = true; Mouse(0x201, .5, .7); Mouse(0x202, .5, .7);
        dialog.Close(); Wait(); // A pending timer/worker must tolerate dialog disposal.
        Check(dialog.IsDisposed, "Closing during a histogram update failed.");
    }
    private static void WaitForResult(CurvesDialog dialog, CurveGraph graph)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            if (graph.ResultHistogram is not null && !graph.ResultHistogramPending && graph.ResultHistogramSettings == dialog.Token.Settings) return;
            Thread.Sleep(5);
        }
        throw new Exception("Result histogram did not reach the current preview settings.");
    }
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    private static void Save(Form form, string file)
    {
        using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height)); bitmap.Save(file, ImageFormat.Png);
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control control in parent.Controls) { yield return control; foreach (var child in Descendants(control)) yield return child; }
    }
    private sealed class GraphProbe : CurveGraph
    {
        private Point At(double x, double y) => new((int)Math.Round(Plot.Left + x * Plot.Width), (int)Math.Round(Plot.Bottom - y * Plot.Height));
        internal void Down(double x, double y) { var p = At(x, y); OnMouseDown(new(MouseButtons.Left, 1, p.X, p.Y, 0)); }
        internal void MoveTo(double x, double y) { var p = At(x, y); OnMouseMove(new(MouseButtons.Left, 0, p.X, p.Y, 0)); }
        internal void Up(double x, double y) { var p = At(x, y); OnMouseUp(new(MouseButtons.Left, 1, p.X, p.Y, 0)); }
        internal void Key(Keys keys) => OnKeyDown(new(keys));
    }
}
