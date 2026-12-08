using PerceptualColor.Controls;
using LightnessContrast.Core;
using PaintDotNet.Effects;

namespace LightnessContrast;

internal sealed class LightnessContrastDialog : EffectConfigForm<LightnessContrastEffect, LightnessContrastToken>
{
    private ToneSettings settings = new();
    private readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Mode" };
    private readonly Label brightnessLabel = new() { Text = "Lightness", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly NumericUpDown brightness = Number(-100, 100), contrast = Number(-100, 100);
    private readonly ToneSlider lightnessSlider = new(-100, 100) { Dock = DockStyle.Fill, AccessibleName = "Lightness slider" };
    private readonly ToneSlider exposureSlider = new(-40, 40) { Dock = DockStyle.Fill, AccessibleName = "Exposure slider", Visible = false };
    private readonly ToneSlider contrastSlider = new(-100, 100) { Dock = DockStyle.Fill, AccessibleName = "Contrast slider" };
    private readonly ToolTip tooltips = new();
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 50 };
    private readonly TableLayoutPanel rows;
    private readonly TableLayoutPanel footer;
    private bool syncing, loaded;

    internal LightnessContrastDialog()
    {
        Text = "Lightness / Contrast"; FluentDesign.Initialize(this);
        ClientSize = new(520, 205); MinimumSize = new(460, 240);
        Padding = new(16); ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false; MaximizeBox = false;
        mode.Items.AddRange(["Oklab lightness", "Relative luminance"]);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new(0) };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.AutoSize));
        rows = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 3, Margin = new(0) };
        rows.ColumnStyles.Add(new(SizeType.AutoSize)); rows.ColumnStyles.Add(new(SizeType.Percent, 100)); rows.ColumnStyles.Add(new(SizeType.AutoSize));
        rows.Controls.Add(new Label { Text = "Mode", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        rows.Controls.Add(mode, 1, 0); rows.SetColumnSpan(mode, 2);
        rows.Controls.Add(brightnessLabel, 0, 1);
        var sliderPanel = new Panel { Dock = DockStyle.Fill, Height = 32, Margin = new(0, 7, 5, 3) };
        sliderPanel.Controls.Add(lightnessSlider); sliderPanel.Controls.Add(exposureSlider);
        rows.Controls.Add(sliderPanel, 1, 1); rows.Controls.Add(brightness, 2, 1);
        rows.Controls.Add(new Label { Text = "Contrast", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        contrastSlider.Height = 32; contrastSlider.Margin = new(0, 7, 5, 3);
        rows.Controls.Add(contrastSlider, 1, 2); rows.Controls.Add(contrast, 2, 2); contrast.AccessibleName = "Contrast";
        root.Controls.Add(rows, 0, 0);
        footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0, 12, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var reset = new FluentButton { Text = "Reset", AutoSize = true };
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(reset, 0, 0); footer.Controls.Add(ok, 2, 0); footer.Controls.Add(cancel, 3, 0);
        root.Controls.Add(footer, 0, 1); Controls.Add(root); AcceptButton = ok; CancelButton = cancel;
        mode.SelectedIndexChanged += (_, _) => Change(() => settings = settings with { Mode = (ToneMode)mode.SelectedIndex });
        brightness.ValueChanged += (_, _) => Change(() => settings = settings.Mode == ToneMode.OklabLightness
            ? settings with { Lightness = (int)brightness.Value } : settings with { Exposure = (double)brightness.Value });
        contrast.ValueChanged += (_, _) => Change(() => settings = settings with { Contrast = (int)contrast.Value });
        lightnessSlider.ValueChanged += (_, _) => Change(() => settings = settings with { Lightness = lightnessSlider.Value });
        exposureSlider.ValueChanged += (_, _) => Change(() => settings = settings with { Exposure = exposureSlider.Value / 10d });
        contrastSlider.ValueChanged += (_, _) => Change(() => settings = settings with { Contrast = contrastSlider.Value });
        reset.Click += (_, _) => Change(() => settings = new());
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        ok.Click += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        FormClosing += (_, _) => { previewTimer.Stop(); if (DialogResult == DialogResult.OK) UpdateTokenFromDialog(); };
        tooltips.SetToolTip(contrast, "Scale tonal differences around a fixed neutral-gray pivot. Contrast is applied before lightness or exposure.");
        FluentDesign.Apply(this);
        Sync();
    }
    private static NumericUpDown Number(decimal min, decimal max) => new FluentNumberBox()
    { Minimum = min, Maximum = max, Width = 80, TextAlign = HorizontalAlignment.Right, Anchor = AnchorStyles.Right, Margin = new(0, 7, 0, 3) };
    private void Change(Action action)
    {
        if (syncing) return;
        var previous = settings; action(); settings = settings.Validated(); Sync();
        if (settings != previous && loaded && !previewTimer.Enabled) previewTimer.Start();
    }
    private void Sync()
    {
        syncing = true;
        try
        {
            bool exposure = settings.Mode == ToneMode.RelativeLuminance;
            mode.SelectedIndex = (int)settings.Mode;
            brightnessLabel.Text = exposure ? "Exposure (EV)" : "Lightness";
            brightness.AccessibleName = brightnessLabel.Text;
            brightness.Value = 0; brightness.Minimum = exposure ? -4 : -100; brightness.Maximum = exposure ? 4 : 100;
            brightness.DecimalPlaces = exposure ? 1 : 0; brightness.Increment = exposure ? .1m : 1;
            brightness.Value = exposure ? decimal.Round((decimal)settings.Exposure, 1) : settings.Lightness;
            lightnessSlider.Value = settings.Lightness; exposureSlider.Value = (int)Math.Round(settings.Exposure * 10);
            lightnessSlider.Visible = !exposure; exposureSlider.Visible = exposure;
            contrast.Value = settings.Contrast; contrastSlider.Value = settings.Contrast;
            tooltips.SetToolTip(mode, exposure
                ? "Adjust exposure in stops and contrast in linear-light luminance, preserving RGB chromaticity where the RGB gamut permits."
                : "Adjust perceived brightness while preserving hue and chroma where the RGB gamut permits.");
            tooltips.SetToolTip(brightness, exposure ? "Exposure in stops (EV). +1 doubles linear luminance; -1 halves it." : "Add an offset to Oklab lightness. +10 adds 0.10 to L.");
        }
        finally { syncing = false; }
    }
    protected override EffectConfigToken OnCreateInitialToken() => new LightnessContrastToken();
    protected override void OnUpdateTokenFromDialog(LightnessContrastToken token) => token.Settings = settings;
    protected override void OnUpdateDialogFromToken(LightnessContrastToken token) { settings = token.Settings.Validated(); Sync(); }
    private void FitContent()
    {
        int width = ClientSize.Width - Padding.Horizontal;
        if (width <= 0) return;
        var available = new Size(width, 0);
        int height = Padding.Vertical + rows.GetPreferredSize(available).Height +
            footer.GetPreferredSize(available).Height + footer.Margin.Vertical;
        if (ClientSize.Height < height)
            ClientSize = new Size(ClientSize.Width, height);
    }

    protected override void OnLoaded() { base.OnLoaded(); loaded = true; FitContent(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (loaded) FitContent();
    }
    protected override void OnDispose(bool disposing)
    { if (disposing) { previewTimer.Dispose(); tooltips.Dispose(); } base.OnDispose(disposing); }
}
