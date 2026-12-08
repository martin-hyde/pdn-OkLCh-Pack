using OkBW.Core;
using PaintDotNet.Effects;
using PerceptualColor.Controls;

namespace OkBW;

internal sealed class OkBWDialog : EffectConfigForm<OkBWEffect, OkBWToken>
{
    private BwSettings settings = new();
    private readonly ComboBox filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Filter" };
    private readonly NumericUpDown[] numbers = new NumericUpDown[11];
    private readonly ToneSlider[] sliders = new ToneSlider[11];
    private readonly BwColorStrip originalStrip = new(false) { Dock = DockStyle.Fill, Height = 28, Margin = new(0, 3, 0, 7), AccessibleName = "Original colors", AccessibleRole = AccessibleRole.Graphic };
    private readonly BwColorStrip resultStrip = new(true) { Dock = DockStyle.Fill, Height = 28, Margin = new(0, 3, 0, 10), AccessibleName = "Monochrome result", AccessibleRole = AccessibleRole.Graphic };
    private readonly ToolTip tooltips = new();
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 50 };
    private bool syncing, loaded;

    internal OkBWDialog()
    {
        Text = "okB&W"; FluentDesign.Initialize(this);
        ClientSize = new(680, 690); MinimumSize = new(570, 360);
        Padding = new(16); ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false; MaximizeBox = false;
        filter.Items.AddRange(["None", "Yellow", "Orange", "Red", "Green", "Blue", "Custom"]);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new(0) };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.AutoSize));
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new(0) };
        var content = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Margin = new(0), GrowStyle = TableLayoutPanelGrowStyle.AddRows };
        content.ColumnStyles.Add(new(SizeType.Percent, 100));
        content.Controls.Add(Header());
        content.Controls.Add(Label("Original colors")); content.Controls.Add(originalStrip);
        content.Controls.Add(Label("Monochrome result")); content.Controls.Add(resultStrip);
        content.Controls.Add(SliderRow(0, "Lightness")); content.Controls.Add(SliderRow(1, "Contrast"));
        content.Controls.Add(new Label { Dock = DockStyle.Fill, Height = 1, BorderStyle = BorderStyle.Fixed3D, Margin = new(0, 10, 0, 10) });
        content.Controls.Add(new Label { Text = "Hue weighting", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new(0, 4, 0, 5) });
        for (int i = 0; i < 8; i++) content.Controls.Add(SliderRow(i + 2, HueAnchors.Name(i) + " weighting", i));
        var chromaRow = SliderRow(10, "Chroma weighting"); chromaRow.Margin = new(0, 9, 0, 0); content.Controls.Add(chromaRow);
        scroll.Controls.Add(content); root.Controls.Add(scroll, 0, 0); root.Controls.Add(Footer(), 0, 1); Controls.Add(root);
        filter.SelectedIndexChanged += (_, _) => Change(() => settings = settings.WithFilter((FilterPreset)filter.SelectedIndex));
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        FormClosing += (_, _) => { previewTimer.Stop(); if (DialogResult == DialogResult.OK) UpdateTokenFromDialog(); };
        tooltips.SetToolTip(filter, "Editable color-filter presets. Only the hue weights change.");
        tooltips.SetToolTip(originalStrip, "Eight example colors with the same starting lightness.");
        tooltips.SetToolTip(resultStrip, "Shows how the current settings convert those example colors to gray.");
        FluentDesign.Apply(this);
        Sync();
    }
    private Control Header()
    {
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new(0, 0, 0, 9) };
        header.ColumnStyles.Add(new(SizeType.Absolute, 84)); header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.Controls.Add(Label("Filter"), 0, 0); filter.Margin = new(0); header.Controls.Add(filter, 1, 0); return header;
    }
    private static Label Label(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(0) };
    private Control SliderRow(int index, string name, int hue = -1)
    {
        bool global = index is 0 or 1;
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, RowCount = global ? 2 : 1, Margin = new(0), GrowStyle = TableLayoutPanelGrowStyle.FixedSize };
        row.ColumnStyles.Add(new(SizeType.AutoSize)); row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.ColumnStyles.Add(new(SizeType.AutoSize));
        Control label;
        if (hue < 0) label = Label(name);
        else
        {
            var labelPanel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Anchor = AnchorStyles.Left, Margin = new(0) };
            labelPanel.ColumnStyles.Add(new(SizeType.Absolute, 18)); labelPanel.ColumnStyles.Add(new(SizeType.AutoSize));
            labelPanel.Controls.Add(new HueDot(hue) { Size = new(12, 12), Anchor = AnchorStyles.Left, Margin = new(0), AccessibleName = HueAnchors.Name(hue) + " source color" }, 0, 0);
            labelPanel.Controls.Add(Label(HueAnchors.Name(hue)), 1, 0); label = labelPanel;
        }
        // Keep hue sliders aligned while letting the column grow if its
        // labels need more room at the current DPI or font size.
        if (!global) label.MinimumSize = new Size(index == 10 ? 128 : 84, 0);
        var slider = sliders[index] = new ToneSlider(-100, 100) { Dock = DockStyle.Fill, Height = 26, Margin = new(0, global ? 2 : 0, global ? 0 : 5, global ? 7 : 0), AccessibleName = name + " slider" };
        var number = numbers[index] = new FluentNumberBox() { Minimum = -100, Maximum = 100, Increment = 1, DecimalPlaces = 0, Width = 80, TextAlign = HorizontalAlignment.Right, Anchor = AnchorStyles.Right, Margin = new(0), AccessibleName = name };
        row.Controls.Add(label, 0, 0); row.Controls.Add(number, 2, 0);
        if (global) { row.SetColumnSpan(label, 2); row.Controls.Add(slider, 0, 1); row.SetColumnSpan(slider, 3); }
        else row.Controls.Add(slider, 1, 0);
        slider.ValueChanged += (_, _) => Change(() => SetValue(index, slider.Value));
        number.ValueChanged += (_, _) => Change(() => SetValue(index, (int)number.Value));
        string hint = index switch
        {
            0 => "Add a global Oklab lightness offset. +10 adds 0.10 to L.",
            1 => "Scale weighted lightness around L = 0.5. -100 gives 0.25 times contrast; +100 gives 4 times contrast.",
            10 => "Adjust the brightness of more colorful pixels in the black-and-white result.",
            _ => "Lighten or darken this source hue. Nearly neutral colors receive less hue weighting."
        };
        tooltips.SetToolTip(number, hint); tooltips.SetToolTip(slider, hint); return row;
    }
    private Control Footer()
    {
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1, Margin = new(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var reset = new FluentButton { Text = "Reset", Width = 78 };
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        reset.Click += (_, _) => Change(() => settings = new());
        ok.Click += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        footer.Controls.Add(reset, 0, 0); footer.Controls.Add(ok, 2, 0); footer.Controls.Add(cancel, 3, 0);
        AcceptButton = ok; CancelButton = cancel; return footer;
    }
    private int Value(int index) => index switch { 0 => settings.Lightness, 1 => settings.Contrast, 10 => settings.Chroma, _ => settings.Hues.At(index - 2) };
    private void SetValue(int index, int value) => settings = index switch
    {
        0 => settings with { Lightness = value }, 1 => settings with { Contrast = value }, 10 => settings with { Chroma = value },
        _ => settings.WithHue(index - 2, value)
    };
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
            filter.SelectedIndex = (int)settings.Filter;
            for (int i = 0; i < 11; i++) { int value = Value(i); numbers[i].Value = value; sliders[i].Value = value; }
            resultStrip.SetSettings(settings);
        }
        finally { syncing = false; }
    }
    protected override EffectConfigToken OnCreateInitialToken() => new OkBWToken();
    protected override void OnUpdateTokenFromDialog(OkBWToken token) => token.Settings = settings;
    protected override void OnUpdateDialogFromToken(OkBWToken token) { settings = token.Settings.Validated(); Sync(); }
    private void FitWorkingArea()
    {
        int maximum = Screen.FromControl(this).WorkingArea.Height;
        if (Height > maximum)
            Height = maximum;
    }

    protected override void OnLoaded() { base.OnLoaded(); loaded = true; FitWorkingArea(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (loaded) FitWorkingArea();
    }
    protected override void OnDispose(bool disposing)
    { if (disposing) { previewTimer.Dispose(); tooltips.Dispose(); } base.OnDispose(disposing); }
}
