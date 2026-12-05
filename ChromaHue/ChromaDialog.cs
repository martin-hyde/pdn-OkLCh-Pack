using PerceptualColor.Controls;
using ChromaHue.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;

namespace ChromaHue;

internal sealed class ChromaDialog : EffectConfigForm<ChromaHueEffect, ChromaToken>
{
    private ChromaSettings settings = new();
    private readonly AdjustmentSlider[] sliders = new AdjustmentSlider[4];
    private readonly NumericUpDown[] numbers = new NumericUpDown[4];
    private readonly HueStrip original = new(), adjusted = new();
    private readonly ComboBox preservation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly CheckBox warning = new() { Text = "Show gamut warning", AutoSize = true };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new(326, 0), Margin = new(0, 6, 0, 6) };
    private readonly Button advancedToggle = new FluentButton() { Text = "▸ Advanced adjustments", AutoSize = true, FlatStyle = FlatStyle.Flat };
    private readonly TableLayoutPanel advanced = new() { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 40 };
    private readonly System.Windows.Forms.Timer warningTimer = new() { Interval = 220 };
    private readonly ToolTip tips = new();
    private GamutAnalysis? image;
    private CancellationTokenSource? analysisCancellation;
    private bool syncing, loaded, disposed, showAdvanced;
    private long generation;

    public ChromaDialog(GamutAnalysis? analysis = null)
    {
        image = analysis;
        Text = "Chroma / Hue"; FluentDesign.Initialize(this);
        AutoScaleMode = AutoScaleMode.Dpi; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; Padding = new(16);
        BuildLayout();
        FluentDesign.Apply(this);
        preservation.SelectedIndexChanged += (_, _) => Change(() => settings = settings with { Preservation = (ChromaPreservation)preservation.SelectedIndex });
        warning.CheckedChanged += (_, _) => Change(() => { });
        advancedToggle.Click += (_, _) => { showAdvanced = !showAdvanced; SyncControls(); };
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); PublishPreview(); };
        warningTimer.Tick += (_, _) => { warningTimer.Stop(); StartWarning(); };
        tips.SetToolTip(original, "Reference colors at Oklch L = 0.70, C = 0.10, in 0–360° hue order. This is not an image histogram.");
        tips.SetToolTip(adjusted, "The same reference colors after all adjustments and gamut mapping. Use the canvas to judge the image.");
        tips.SetToolTip(preservation, "Absolute keeps Oklch chroma where possible. Gamut-relative keeps the fraction of available sRGB chroma when hue or lightness changes.");
        tips.SetToolTip(warning, "Estimate chroma reduction among selected, nontransparent pixels in the target gamut. Large selections are sampled.");
        SyncControls();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, MinimumSize = new(380, 0) };
        var parameters = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill, Margin = new(0) };
        parameters.ColumnStyles.Add(new(SizeType.Percent, 100));
        parameters.ColumnStyles.Add(new(SizeType.Absolute, 68)); parameters.ColumnStyles.Add(new(SizeType.Absolute, 34));
        string[] names = ["Hue", "Chroma", "Vibrance", "Lightness"];
        int[] min = [-180, 0, -100, -100], max = [180, 200, 100, 100];
        string[] help = ["Rotate Oklch hue. Positive angles rotate toward the positive b-axis.",
            "Multiplier of baseline chroma: 150% means 1.5×, subject to vibrance and gamut limits.",
            "Adjust lower-relative-chroma colors more strongly. Even −100% leaves boundary colors unchanged.",
            "Additive offset to Oklab lightness on its 0–100 scale; not a percentage multiplier. Endpoints clip to black or white."];
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var label = Caption(names[i] + (i == 0 ? " (°)" : i is 1 or 2 ? " (%)" : ""));
            label.Margin = new(0, i == 0 ? 0 : 8, 0, 0);
            label.DoubleClick += (_, _) => SetParameter(index, index == 1 ? 100 : 0);
            var slider = sliders[i] = new AdjustmentSlider(min[i], max[i], i == 1 ? 100 : 0, i)
                { Height = 28, Dock = DockStyle.Fill, Margin = new(0, 0, 6, 0), AccessibleName = names[i] + " slider" };
            var number = numbers[i] = new FluentNumberBox { Minimum = min[i], Maximum = max[i], Width = 78,
                AccessibleName = names[i], TextAlign = HorizontalAlignment.Right, Margin = new(3, 1, 3, 0) };
            var resetParameter = new ParameterResetButton { Width = 28, Height = 28, Margin = new(2, 1, 0, 0),
                AccessibleName = "Reset " + names[i], Padding = new(0), UseVisualStyleBackColor = true };
            resetParameter.Click += (_, _) => SetParameter(index, index == 1 ? 100 : 0);
            slider.ValueChanged += (_, _) => SetParameter(index, slider.Value);
            number.ValueChanged += (_, _) => SetParameter(index, (int)number.Value);
            tips.SetToolTip(label, help[i] + " Double-click this label to reset.");
            tips.SetToolTip(slider, help[i]); tips.SetToolTip(number, help[i]); tips.SetToolTip(resetParameter, "Reset " + names[i]);
            parameters.Controls.Add(label, 0, i * 2); parameters.SetColumnSpan(label, 3);
            parameters.Controls.Add(slider, 0, i * 2 + 1); parameters.Controls.Add(number, 1, i * 2 + 1);
            parameters.Controls.Add(resetParameter, 2, i * 2 + 1);
        }
        root.Controls.Add(parameters);
        advancedToggle.FlatAppearance.BorderSize = 0; advancedToggle.Margin = new(0, 10, 0, 0); root.Controls.Add(advancedToggle);
        preservation.Items.AddRange(["Absolute", "Gamut-relative"]); preservation.SelectedIndex = 0;
        advanced.Controls.Add(Caption("Chroma preservation:"), 0, 0); advanced.Controls.Add(preservation, 1, 0);
        advanced.Controls.Add(warning, 0, 1); advanced.SetColumnSpan(warning, 2);
        advanced.Controls.Add(status, 0, 2); advanced.SetColumnSpan(status, 2);
        var strips = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, Margin = new(0, 6, 0, 4) };
        strips.Controls.Add(Caption("Original hue")); strips.Controls.Add(original);
        strips.Controls.Add(Caption("Adjusted hue")); strips.Controls.Add(adjusted);
        advanced.Controls.Add(strips, 0, 3); advanced.SetColumnSpan(strips, 2);
        var reset = new FluentButton { Text = "Reset", Width = 80, Margin = new(0, 8, 0, 0) };
        reset.Click += (_, _) => Change(() => { settings = new(); warning.Checked = false; });
        advanced.Controls.Add(reset, 0, 4); advanced.SetColumnSpan(reset, 2); root.Controls.Add(advanced);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true, Margin = new(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 92)); footer.ColumnStyles.Add(new(SizeType.Absolute, 92));
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        ok.Click += (_, _) => { previewTimer.Stop(); PublishPreview(); };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(ok, 1, 0); footer.Controls.Add(cancel, 2, 0);
        root.Controls.Add(footer); Controls.Add(root); AcceptButton = ok; CancelButton = cancel;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new(0, 7, 6, 3) };
    private void SetParameter(int index, int value) => Change(() => settings = index switch
    {
        0 => settings with { HueDegrees = value }, 1 => settings with { Chroma = value / 100d },
        2 => settings with { Vibrance = value / 100d }, _ => settings with { Lightness = value / 100d }
    });

    private void Change(Action action)
    {
        if (syncing) return;
        syncing = true;
        try { action(); } finally { syncing = false; }
        SyncControls(); QueueWarning();
        // Throttle rather than debounce: continuous dragging must still publish
        // previews, instead of postponing every render until the pointer stops.
        if (loaded && !previewTimer.Enabled) previewTimer.Start();
    }

    private void SyncControls()
    {
        syncing = true; SuspendLayout();
        try
        {
            int[] values = [(int)Math.Round(settings.HueDegrees), (int)Math.Round(settings.Chroma * 100),
                (int)Math.Round(settings.Vibrance * 100), (int)Math.Round(settings.Lightness * 100)];
            for (int i = 0; i < 4; i++) { sliders[i].Value = values[i]; numbers[i].Value = values[i]; }
            preservation.SelectedIndex = (int)settings.Preservation;
            advanced.Visible = showAdvanced; status.Visible = warning.Checked;
            advancedToggle.Text = (showAdvanced ? "▾" : "▸") + " Advanced adjustments";
            if (!loaded) { adjusted.Settings = settings; adjusted.Invalidate(); }
        }
        finally { ResumeLayout(true); syncing = false; }
    }
    private void PublishPreview() { adjusted.Settings = settings; adjusted.Invalidate(); UpdateTokenFromDialog(); }
    protected override EffectConfigToken OnCreateInitialToken() => new ChromaToken();
    protected override void OnUpdateTokenFromDialog(ChromaToken token) { token.Settings = settings; token.ShowGamutWarning = warning.Checked; }
    protected override void OnUpdateDialogFromToken(ChromaToken token)
    {
        settings = token.Settings.Validated();
        syncing = true; warning.Checked = token.ShowGamutWarning; syncing = false;
        SyncControls(); adjusted.Settings = settings; adjusted.Invalidate(); QueueWarning();
    }
    protected override void OnLoaded() { base.OnLoaded(); loaded = true; QueueWarning(); }
    private void QueueWarning()
    {
        generation++; analysisCancellation?.Cancel(); warningTimer.Stop();
        status.Text = warning.Checked ? "Analyzing gamut…" : "";
        if (loaded && warning.Checked && !disposed) warningTimer.Start();
    }
    private async void StartWarning()
    {
        if (disposed || !warning.Checked) return;
        analysisCancellation?.Dispose();
        var cancellation = analysisCancellation = new();
        var token = cancellation.Token; long current = generation; var snapshot = settings;
        try
        {
            image ??= GamutAnalysis.Capture(Environment, Services.GetService<IImagingFactory>()!);
            var source = image;
            GamutCount count = await Task.Run(() => source.Calculate(snapshot, token), token);
            if (disposed || token.IsCancellationRequested || current != generation || !warning.Checked) return;
            status.Text = count.Eligible == 0 ? "No eligible pixels in the sample." :
                $"≈ {100d * count.Reduced / count.Eligible:F2}% require chroma reduction{(source.Sampled ? " (sampled)" : string.Empty)}.";
            tips.SetToolTip(status, $"CPU analysis: {count.Reduced:N0} of {count.Eligible:N0} eligible pixels in the analysis. Approximate GPU result; shader precision and source quantization may differ.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!disposed && current == generation && warning.Checked) status.Text = "Gamut analysis unavailable: " + ex.Message;
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        previewTimer.Stop(); warningTimer.Stop(); analysisCancellation?.Cancel(); base.OnFormClosing(e);
    }
    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            disposed = true; generation++; analysisCancellation?.Cancel(); analysisCancellation?.Dispose();
            previewTimer.Dispose(); warningTimer.Dispose(); tips.Dispose();
        }
        base.OnDispose(disposing);
    }
}
