using PerceptualColor.Controls;
using PerceptualColor;
using OkLevels.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;

namespace OkLevels;

internal sealed class LevelsDialog : EffectConfigForm<OkLevelsEffect, LevelsToken>
{
    private LevelsSettings settings = new();
    private AutoOptions autoOptions = new();
    private readonly ComboBox mode = Choice("Oklab", "RGB", "Linear RGB");
    private readonly ComboBox chroma = Choice("Absolute", "Proportional", "Gamut-relative", "Adaptive");
    private readonly NumericUpDown inputBlack = Number(0, 100, 0, 1);
    private readonly NumericUpDown inputWhite = Number(0, 100, 100, 1);
    private readonly NumericUpDown outputBlack = Number(0, 100, 0, 1);
    private readonly NumericUpDown outputWhite = Number(0, 100, 100, 1);
    private readonly NumericUpDown gamma = Number(.1m, 10, 1, 2);
    private readonly NumericUpDown shadow = Number(0, 100, 0, 0);
    private readonly NumericUpDown highlight = Number(0, 100, 0, 0);
    private readonly NumericUpDown shadowGamma = Number(.1m, 10, 1, 2);
    private readonly NumericUpDown highlightGamma = Number(.1m, 10, 1, 2);
    private readonly NumericUpDown midpoint = Number(1, 99, 50, 1);
    private readonly CheckBox split = new() { Text = "Split gamma", AutoSize = true };
    private readonly CheckBox red = new() { Text = "R", Checked = true, AutoSize = true };
    private readonly CheckBox green = new() { Text = "G", Checked = true, AutoSize = true };
    private readonly CheckBox blue = new() { Text = "B", Checked = true, AutoSize = true };
    private readonly FlowLayoutPanel channels = new() { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
    private readonly FlowLayoutPanel chromaRow = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly TableLayoutPanel advanced = new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4 };
    private readonly Button advancedToggle = new FluentButton() { Text = "▸ Advanced adjustments", AutoSize = true, FlatStyle = FlatStyle.Flat };
    private readonly LevelsGraph graph = new() { Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Label status = new() { Text = "Loading…", AutoSize = false, Height = 18,
        MinimumSize = new(0, 18), AutoEllipsis = true, Dock = DockStyle.Fill };
    private readonly Panel[] swatches = Enumerable.Range(0, 5).Select(_ => new Panel { Width = 58, Height = 16, BorderStyle = BorderStyle.FixedSingle }).ToArray();
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 40 };
    private readonly System.Windows.Forms.Timer histogramTimer = new() { Interval = 180 };
    private readonly ToolTip tips = new();
    private CancellationTokenSource? histogramCancellation;
    private readonly ImageAnalysis? analysisFixture;
    private ImageAnalysis? image;
    private Histogram? inputHistogram;
    private (ColorMode Mode, AutoOptions Options)? inputKey;
    private bool syncing;
    private bool loaded;
    private bool disposed;
    private bool imageRespectsSelection;
    private bool showAdvanced;

    public LevelsDialog(ImageAnalysis? analysis = null)
    {
        image = analysisFixture = analysis;
        Text = "okLevels"; FluentDesign.Initialize(this);
        AutoScaleMode = AutoScaleMode.Dpi; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        Padding = new(16);
        BuildLayout();
        FluentDesign.Apply(this);
        mode.SelectedIndexChanged += (_, _) => Change(() =>
        {
            settings = settings with { Mode = (ColorMode)mode.SelectedIndex };
            if (settings.Mode == ColorMode.Rgb)
            {
                double black = Math.Round(settings.InputBlack * 255) / 255;
                double white = Math.Round(settings.InputWhite * 255) / 255;
                if (white <= black) { black = Math.Min(black, 254d / 255); white = black + 1d / 255; }
                settings = settings with { InputBlack = black, InputWhite = white,
                    OutputBlack = Math.Round(settings.OutputBlack * 255) / 255, OutputWhite = Math.Round(settings.OutputWhite * 255) / 255 };
            }
        });
        chroma.SelectedIndexChanged += (_, _) => Change(() => settings = settings with { Chroma = (ChromaMode)chroma.SelectedIndex });
        Bind(inputBlack, LevelHandle.InputBlack); Bind(inputWhite, LevelHandle.InputWhite);
        Bind(outputBlack, LevelHandle.OutputBlack); Bind(outputWhite, LevelHandle.OutputWhite); Bind(gamma, LevelHandle.Gamma);
        shadow.ValueChanged += (_, _) => Change(() => settings = settings with { ShadowSoftness = (double)shadow.Value / 100 });
        highlight.ValueChanged += (_, _) => Change(() => settings = settings with { HighlightSoftness = (double)highlight.Value / 100 });
        shadowGamma.ValueChanged += (_, _) => Change(() => settings = settings with { ShadowGamma = (double)shadowGamma.Value });
        highlightGamma.ValueChanged += (_, _) => Change(() => settings = settings with { HighlightGamma = (double)highlightGamma.Value });
        midpoint.ValueChanged += (_, _) => Change(() => settings = settings with { Midpoint = (double)midpoint.Value / 100 });
        split.CheckedChanged += (_, _) => Change(() => settings = settings with { SplitGamma = split.Checked });
        foreach (var c in new[] { red, green, blue }) c.CheckedChanged += (_, _) => Change(() =>
            settings = settings with { Red = red.Checked, Green = green.Checked, Blue = blue.Checked });
        graph.HandleChanged += SetHandle;
        advancedToggle.Click += (_, _) => { showAdvanced = !showAdvanced; SyncControls(); };
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        histogramTimer.Tick += (_, _) => { histogramTimer.Stop(); StartHistograms(); };
        tips.SetToolTip(shadow, "Soft clipping rounds the toe. Nonzero softness means the nominal black point may no longer map to output black.");
        tips.SetToolTip(highlight, "Soft clipping rounds the shoulder. Nonzero softness means the nominal white point may no longer map to output white.");
        tips.SetToolTip(chroma, "Oklab hue stays fixed; chroma is reduced when necessary to fit sRGB. Adaptive blends absolute and gamut-relative equally.");
        foreach (var (control, name) in new (Control, string)[]
        {
            (inputBlack, "Input black point"), (inputWhite, "Input white point"),
            (outputBlack, "Output black point"), (outputWhite, "Output white point"), (gamma, "Gamma"),
            (shadow, "Shadow softness"), (highlight, "Highlight softness"),
            (shadowGamma, "Shadow gamma"), (highlightGamma, "Highlight gamma"), (midpoint, "Midpoint")
        }) { control.AccessibleName = name; if (string.IsNullOrEmpty(tips.GetToolTip(control))) tips.SetToolTip(control, name); }
        tips.SetToolTip(status, "Histograms use every analyzed pixel. The output estimate uses an 8-bit CPU reference of the GPU shader; small floating-point differences can change a bin.");
        SyncControls();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, Width = 560 };
        var colorRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        colorRow.Controls.Add(Caption("Color space:")); mode.Width = 405; colorRow.Controls.Add(mode); root.Controls.Add(colorRow);
        var levels = new TableLayoutPanel { Width = 560, Height = 272, ColumnCount = 4, RowCount = 2, Margin = new(0, 12, 0, 0) };
        levels.ColumnStyles.Add(new(SizeType.Absolute, 153)); levels.ColumnStyles.Add(new(SizeType.Absolute, 190));
        levels.ColumnStyles.Add(new(SizeType.Absolute, 80)); levels.ColumnStyles.Add(new(SizeType.Percent, 100));
        levels.RowStyles.Add(new(SizeType.Absolute, 26)); levels.RowStyles.Add(new(SizeType.Percent, 100));
        levels.Controls.Add(Caption("Input histogram"), 0, 0); levels.Controls.Add(Caption("Input"), 1, 0);
        levels.Controls.Add(Caption("Output"), 2, 0); levels.Controls.Add(Caption("Output histogram"), 3, 0);
        var center = new Panel { Dock = DockStyle.Fill, Margin = new(0) };
        var inputColumn = EndpointColumn(inputWhite, inputBlack, swatches[0], swatches[1], null, null);
        var outputColumn = EndpointColumn(outputWhite, outputBlack, swatches[2], swatches[3], gamma, swatches[4]);
        inputColumn.Dock = outputColumn.Dock = DockStyle.None;
        center.Controls.Add(graph); graph.Controls.Add(inputColumn); graph.Controls.Add(outputColumn);
        inputColumn.BringToFront(); outputColumn.BringToFront();
        graph.Layout += (_, _) =>
        {
            inputColumn.SetBounds((int)(center.Width * .43) - 87, 0, 77, center.Height);
            outputColumn.SetBounds((int)(center.Width * .57) + 24, 0, 77, center.Height);
        };
        levels.Controls.Add(center, 0, 1); levels.SetColumnSpan(center, 4); root.Controls.Add(levels);
        channels.Controls.AddRange([red, green, blue]); channels.Padding = new(224, 0, 0, 0); root.Controls.Add(channels);
        chromaRow.Controls.Add(Caption("Chroma preservation:")); chroma.Width = 375; chromaRow.Controls.Add(chroma); root.Controls.Add(chromaRow);
        advancedToggle.Margin = new(0, 10, 0, 4); advancedToggle.FlatAppearance.BorderSize = 0; root.Controls.Add(advancedToggle);
        advanced.ColumnStyles.Add(new(SizeType.Absolute, 147)); advanced.ColumnStyles.Add(new(SizeType.Absolute, 100));
        advanced.ColumnStyles.Add(new(SizeType.Absolute, 157)); advanced.ColumnStyles.Add(new(SizeType.Absolute, 100));
        advanced.Controls.Add(Caption("Shadow softness (%)"), 0, 0); advanced.Controls.Add(shadow, 1, 0);
        advanced.Controls.Add(Caption("Highlight softness (%)"), 2, 0); advanced.Controls.Add(highlight, 3, 0);
        advanced.Controls.Add(split, 0, 1); advanced.SetColumnSpan(split, 4);
        advanced.Controls.Add(Caption("Shadow gamma"), 0, 2); advanced.Controls.Add(shadowGamma, 1, 2);
        advanced.Controls.Add(Caption("Highlight gamma"), 2, 2); advanced.Controls.Add(highlightGamma, 3, 2);
        advanced.Controls.Add(Caption("Midpoint (%)"), 0, 3); advanced.Controls.Add(midpoint, 1, 3);
        root.Controls.Add(advanced);
        status.Margin = new(0, 8, 0, 8); root.Controls.Add(status);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, AutoSize = true };
        var auto = new FluentButton { Text = "Auto", Width = 74 }; auto.Click += (_, _) => RunAuto();
        var autoMenu = new FluentButton { Text = "▾", Width = 26 }; autoMenu.Click += (_, _) => ShowAutoOptions(autoMenu);
        var reset = new FluentButton { Text = "Reset", Width = 78 };
        reset.Click += (_, _) => Change(() => settings = new() { Mode = settings.Mode });
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        ok.Click += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        footer.ColumnStyles.Add(new(SizeType.Absolute, 78)); footer.ColumnStyles.Add(new(SizeType.Absolute, 30));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 84)); footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 92)); footer.ColumnStyles.Add(new(SizeType.Absolute, 92));
        footer.Controls.Add(auto, 0, 0); footer.Controls.Add(autoMenu, 1, 0); footer.Controls.Add(reset, 2, 0);
        footer.Controls.Add(ok, 4, 0); footer.Controls.Add(cancel, 5, 0); root.Controls.Add(footer);
        AcceptButton = ok; CancelButton = cancel; Controls.Add(root);
    }

    private static TableLayoutPanel EndpointColumn(NumericUpDown white, NumericUpDown black, Panel whiteSwatch, Panel blackSwatch,
        NumericUpDown? gamma, Panel? middleSwatch)
    {
        var column = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 7, ColumnCount = 1, Margin = new(0) };
        column.RowStyles.Add(new(SizeType.Absolute, 28)); column.RowStyles.Add(new(SizeType.Absolute, 22));
        column.RowStyles.Add(new(SizeType.Percent, 50)); column.RowStyles.Add(new(SizeType.Absolute, 28));
        column.RowStyles.Add(new(SizeType.Percent, 50)); column.RowStyles.Add(new(SizeType.Absolute, 22)); column.RowStyles.Add(new(SizeType.Absolute, 28));
        column.Controls.Add(white, 0, 0); column.Controls.Add(whiteSwatch, 0, 1);
        if (gamma is not null) column.Controls.Add(gamma, 0, 3);
        if (middleSwatch is not null) { middleSwatch.Anchor = AnchorStyles.Top | AnchorStyles.Left; column.Controls.Add(middleSwatch, 0, 4); }
        column.Controls.Add(blackSwatch, 0, 5); column.Controls.Add(black, 0, 6);
        return column;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new(0, 5, 7, 3) };
    private static ComboBox Choice(params string[] items)
    {
        var result = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        result.Items.AddRange(items); result.SelectedIndex = 0; return result;
    }
    private static NumericUpDown Number(decimal min, decimal max, decimal value, int digits) => new FluentNumberBox()
        { Minimum = min, Maximum = max, Value = value, DecimalPlaces = digits, Increment = digits == 2 ? .01m : digits == 1 ? .1m : 1, Width = 72 };

    protected override EffectConfigToken OnCreateInitialToken() => new LevelsToken();
    protected override void OnUpdateTokenFromDialog(LevelsToken token) { token.Settings = settings; token.AutoOptions = autoOptions; }
    protected override void OnUpdateDialogFromToken(LevelsToken token)
    {
        settings = token.Settings; autoOptions = token.AutoOptions; SyncControls();
        if (loaded) QueueHistograms();
    }

    protected override void OnLoaded()
    {
        base.OnLoaded(); loaded = true;
        try
        {
            image ??= ImageAnalysis.Capture(Environment, Services.GetService<IImagingFactory>()!, autoOptions.RespectSelection);
            imageRespectsSelection = autoOptions.RespectSelection;
            QueueHistograms();
        }
        catch (Exception ex) { status.Text = "Histogram unavailable: " + ex.Message; }
    }

    private void Bind(NumericUpDown numeric, LevelHandle handle) => numeric.ValueChanged += (_, _) =>
        SetHandle(handle, (double)numeric.Value / (handle == LevelHandle.Gamma ? 1 : settings.Mode == ColorMode.Rgb ? 255 : 100));

    private void SetHandle(LevelHandle handle, double value)
    {
        Change(() =>
        {
            double gap = settings.Mode == ColorMode.Rgb ? 1d / 255 : .001;
            value = handle == LevelHandle.Gamma ? Math.Round(value, 2) : settings.Mode == ColorMode.Rgb ? Math.Round(value * 255) / 255 : Math.Round(value * 1000) / 1000;
            settings = handle switch
            {
                LevelHandle.InputBlack => settings with { InputBlack = Math.Min(value, settings.InputWhite - gap) },
                LevelHandle.InputWhite => settings with { InputWhite = Math.Max(value, settings.InputBlack + gap) },
                LevelHandle.OutputBlack => settings with { OutputBlack = Math.Min(value, settings.OutputWhite) },
                LevelHandle.OutputWhite => settings with { OutputWhite = Math.Max(value, settings.OutputBlack) },
                _ => settings with { Gamma = Math.Clamp(value, .1, 10) }
            };
        });
    }

    private void Change(Action action)
    {
        if (syncing) return;
        action(); SyncControls();
        if (!loaded) return;
        previewTimer.Stop(); previewTimer.Start(); QueueHistograms();
    }

    private void SyncControls()
    {
        if (syncing) return;
        syncing = true; SuspendLayout();
        try
        {
            mode.SelectedIndex = (int)settings.Mode; chroma.SelectedIndex = (int)settings.Chroma;
            bool rgb = settings.Mode == ColorMode.Rgb;
            decimal scale = rgb ? 255 : 100;
            foreach (var n in new[] { inputBlack, inputWhite, outputBlack, outputWhite })
            { n.Minimum = 0; n.Maximum = scale; n.DecimalPlaces = rgb ? 0 : 1; n.Increment = rgb ? 1 : .1m; }
            inputBlack.Value = (decimal)settings.InputBlack * scale; inputWhite.Value = (decimal)settings.InputWhite * scale;
            outputBlack.Value = (decimal)settings.OutputBlack * scale; outputWhite.Value = (decimal)settings.OutputWhite * scale;
            // The opposite endpoint limits the usable range. Expose those bounds
            // to the number boxes so keyboard wrapping cannot stick at a clamp.
            decimal gap = rgb ? 1 : .1m;
            inputBlack.Maximum = inputWhite.Value - gap; inputWhite.Minimum = inputBlack.Value + gap;
            outputBlack.Maximum = outputWhite.Value; outputWhite.Minimum = outputBlack.Value;
            gamma.Value = (decimal)settings.Gamma; shadow.Value = (decimal)settings.ShadowSoftness * 100;
            highlight.Value = (decimal)settings.HighlightSoftness * 100; shadowGamma.Value = (decimal)settings.ShadowGamma;
            highlightGamma.Value = (decimal)settings.HighlightGamma; midpoint.Value = (decimal)settings.Midpoint * 100;
            split.Checked = settings.SplitGamma; red.Checked = settings.Red; green.Checked = settings.Green; blue.Checked = settings.Blue;
            gamma.Visible = !settings.SplitGamma; swatches[4].Visible = !settings.SplitGamma;
            shadowGamma.Enabled = highlightGamma.Enabled = midpoint.Enabled = settings.SplitGamma;
            foreach (Control c in advanced.Controls) if (advanced.GetRow(c) >= 2) c.Visible = settings.SplitGamma;
            channels.Visible = settings.Mode != ColorMode.Oklab; chromaRow.Visible = settings.Mode == ColorMode.Oklab;
            advanced.Visible = showAdvanced; advancedToggle.Text = (showAdvanced ? "▾" : "▸") + " Advanced adjustments";
            double[] values = [settings.InputWhite, settings.InputBlack, settings.OutputWhite, settings.OutputBlack,
                settings.OutputBlack + Math.Pow(.5, 1 / settings.Gamma) * (settings.OutputWhite - settings.OutputBlack)];
            for (int i = 0; i < values.Length; i++)
            {
                double v = settings.Mode == ColorMode.Oklab ? ColorConversion.Encode(values[i] * values[i] * values[i]) :
                    settings.Mode == ColorMode.LinearRgb ? ColorConversion.Encode(values[i]) : values[i];
                int b = ColorConversion.Byte(v); swatches[i].BackColor = Color.FromArgb(b, b, b);
            }
            graph.Settings = settings; graph.Invalidate();
        }
        finally { ResumeLayout(true); syncing = false; }
    }

    private void QueueHistograms()
    {
        histogramCancellation?.Cancel(); histogramTimer.Stop(); histogramTimer.Start();
        status.Text = "Updating…";
        if (graph.InputHistogram?.Mode != settings.Mode)
        { graph.InputHistogram = null; graph.OutputHistogram = null; graph.Invalidate(); }
    }

    private async void StartHistograms()
    {
        if (disposed) return;
        histogramCancellation?.Cancel(); histogramCancellation?.Dispose();
        var cancellation = histogramCancellation = new();
        CancellationToken token = cancellation.Token;
        var s = settings; var options = autoOptions; var key = (s.Mode, options);
        Histogram? cached = inputKey == key ? inputHistogram : null;
        try
        {
            if (image is null || imageRespectsSelection != options.RespectSelection)
            {
                image = analysisFixture ?? ImageAnalysis.Capture(Environment, Services.GetService<IImagingFactory>()!, options.RespectSelection);
                imageRespectsSelection = options.RespectSelection;
            }
            var snapshot = image;
            var result = await Task.Run(() =>
            {
                Histogram input = cached ?? snapshot.Calculate(s, options, false, token);
                Histogram output = s.IsIdentity ? input : snapshot.Calculate(s, options, true, token);
                return (input, output);
            }, token);
            if (disposed || cancellation.IsCancellationRequested) return;
            inputHistogram = result.input; inputKey = key;
            graph.InputHistogram = result.input; graph.OutputHistogram = result.output; graph.Invalidate();
            status.Text = result.input.Weight == 0 ? "No eligible pixels in histogram." : snapshot.Sampled ? "Sampled histograms" : string.Empty;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!disposed && !token.IsCancellationRequested) status.Text = "Histogram unavailable: " + ex.Message; }
    }

    private void RunAuto()
    {
        Histogram histogram;
        try
        {
            histogram = analysisFixture?.Calculate(settings, autoOptions, false, CancellationToken.None) ??
                ImageAnalysis.CalculateAutoInput(Environment, Services.GetService<IImagingFactory>()!, settings, autoOptions);
        }
        catch (Exception ex)
        {
            status.Text = "Auto unavailable: " + ex.Message;
            return;
        }
        Change(() =>
        {
            var automatic = histogram.Auto(settings, autoOptions);
            double scale = settings.Mode == ColorMode.Rgb ? 255 : 1000;
            double black = Math.Round(automatic.InputBlack * scale) / scale;
            double white = Math.Round(automatic.InputWhite * scale) / scale;
            settings = automatic with { InputBlack = white > black ? black : 0, InputWhite = white > black ? white : 1 };
        });
    }

    private void ShowAutoOptions(Control anchor)
    {
        using var popup = new AutoOptionsDialog(autoOptions);
        if (popup.ShowDialog(this) == DialogResult.OK) { autoOptions = popup.GetOptions(); QueueHistograms(); UpdateTokenFromDialog(); }
    }

    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            disposed = true; histogramCancellation?.Cancel(); histogramCancellation?.Dispose();
            previewTimer.Dispose(); histogramTimer.Dispose(); tips.Dispose();
        }
        base.OnDispose(disposing);
    }
}

internal sealed class AutoOptionsDialog : PdnBaseForm
{
    private readonly NumericUpDown shadows = new FluentNumberBox() { DecimalPlaces = 2, Maximum = 49, Increment = .1m, Width = 80 };
    private readonly NumericUpDown highlights = new FluentNumberBox() { DecimalPlaces = 2, Maximum = 49, Increment = .1m, Width = 80 };
    private readonly CheckBox transparent = new() { Text = "Ignore fully transparent pixels", AutoSize = true };
    private readonly CheckBox selection = new() { Text = "Respect current selection", AutoSize = true };
    public AutoOptions GetOptions() => new() { ShadowPercent = (double)shadows.Value, HighlightPercent = (double)highlights.Value,
        IgnoreTransparent = transparent.Checked, RespectSelection = selection.Checked };
    public AutoOptionsDialog(AutoOptions options)
    {
        Text = "Auto"; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new(16);
        UseAppThemeColors = true;
        FluentDesign.Initialize(this); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false; ShowInTaskbar = false;
        shadows.Value = (decimal)options.ShadowPercent; highlights.Value = (decimal)options.HighlightPercent;
        transparent.Checked = options.IgnoreTransparent; selection.Checked = options.RespectSelection;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = "Shadow clipping (%)", AutoSize = true }, 0, 0); layout.Controls.Add(shadows, 1, 0);
        layout.Controls.Add(new Label { Text = "Highlight clipping (%)", AutoSize = true }, 0, 1); layout.Controls.Add(highlights, 1, 1);
        layout.Controls.Add(transparent, 0, 2); layout.SetColumnSpan(transparent, 2);
        layout.Controls.Add(selection, 0, 3); layout.SetColumnSpan(selection, 2);
        var ok = new FluentButton { Text = "OK", DialogResult = DialogResult.OK }; var cancel = new FluentButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
        layout.Controls.Add(ok, 0, 4); layout.Controls.Add(cancel, 1, 4); AcceptButton = ok; CancelButton = cancel; Controls.Add(layout);
        FluentDesign.Apply(this);
    }
}
