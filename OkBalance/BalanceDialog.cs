using PerceptualColor.Controls;
using OkBalance.Core;
using PaintDotNet.Effects;

namespace OkBalance;

internal sealed class BalanceDialog : EffectConfigForm<BalanceEffect, BalanceToken>
{
    private static readonly string[] RangeNames = ["Shadows", "Midtones", "Highlights"];
    private BalanceSettings settings = new();
    private readonly ColorWheel[] wheels = new ColorWheel[3];
    private readonly NumericUpDown[] lightness = new NumericUpDown[3], a = new NumericUpDown[3], b = new NumericUpDown[3];
    private readonly BalanceSlider[] lightnessSliders = new BalanceSlider[3];
    private readonly NumericUpDown overlap = Number(0, 100, 0, 1), strength = Number(0, 100, 0, 1);
    private readonly BalanceSlider overlapSlider = Slider(0, 100, 50), strengthSlider = Slider(0, 100, 100);
    private readonly TableLayoutPanel advanced = Stack();
    private readonly Button advancedToggle = new FluentButton() { Text = "▸ Advanced adjustments", AutoSize = true, FlatStyle = FlatStyle.Flat };
    private readonly WeightGraph graph = new() { Dock = DockStyle.Fill, Height = 150, Margin = new(0, 4, 0, 4) };
    private readonly Label warning = new() { AutoSize = true, Dock = DockStyle.Fill, Visible = false };
    private readonly ToolTip tooltips = new();
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 50 };
    private bool syncing, loaded;
    private int collapsedHeight;

    internal BalanceDialog()
    {
        Text = "okBalance"; FluentDesign.Initialize(this);
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(760, 550); MinimumSize = new(700, 490);
        Padding = new(16); ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new(0) };
        root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.AutoSize));
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new(0) };
        var content = Stack(); content.Dock = DockStyle.Top;
        var ranges = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 300, ColumnCount = 3, RowCount = 1, Margin = new(0) };
        for (int i = 0; i < 3; i++)
        {
            ranges.ColumnStyles.Add(new(SizeType.Percent, 100f / 3)); ranges.Controls.Add(BuildRange(i), i, 0);
        }
        content.Controls.Add(ranges);
        content.Controls.Add(BuildSliderRow("Tonal range overlap", overlapSlider, overlap));
        content.Controls.Add(BuildSliderRow("Strength", strengthSlider, strength));
        advancedToggle.AccessibleName = "Advanced adjustments";
        advancedToggle.FlatAppearance.BorderSize = 0; advancedToggle.TextAlign = ContentAlignment.MiddleLeft;
        advancedToggle.Margin = new(0, 6, 0, 2); content.Controls.Add(advancedToggle);
        BuildAdvanced(); advanced.Visible = false; content.Controls.Add(advanced);
        content.Controls.Add(warning);
        var hint = new Label { Text = "Wheels add a colour offset. Lightness stays independent.", AutoSize = true, Margin = new(0, 6, 0, 4) };
        content.Controls.Add(hint);
        scroll.Controls.Add(content); root.Controls.Add(scroll, 0, 0); root.Controls.Add(BuildFooter(), 0, 1); Controls.Add(root);
        overlap.ValueChanged += (_, _) => Change(() => settings = settings with { Overlap = (double)overlap.Value / 100 });
        strength.ValueChanged += (_, _) => Change(() => settings = settings with { Strength = (double)strength.Value / 100 });
        overlapSlider.ValueChanged += (_, _) => Change(() => settings = settings with { Overlap = overlapSlider.Value / 100d });
        strengthSlider.ValueChanged += (_, _) => Change(() => settings = settings with { Strength = strengthSlider.Value / 100d });
        graph.BoundariesChanged += (p, q) => Change(() => settings = settings with { ShadowBoundary = p, HighlightBoundary = q });
        advancedToggle.Click += (_, _) => ToggleAdvanced();
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        FormClosing += (_, _) => { previewTimer.Stop(); if (DialogResult == DialogResult.OK) UpdateTokenFromDialog(); };
        tooltips.SetToolTip(overlap, "Width of the smooth transition between adjacent tonal ranges.");
        tooltips.SetToolTip(strength, "Scales the Oklab adjustment vector before gamut mapping.");
        FluentDesign.Apply(this);
        Sync();
    }

    private Control BuildRange(int index)
    {
        string name = RangeNames[index];
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new(6, 0, 6, 0) };
        for (int row = 0; row < 5; row++) panel.RowStyles.Add(new(row == 1 ? SizeType.Percent : SizeType.AutoSize, row == 1 ? 100 : 0));
        panel.Controls.Add(new Label { Text = name, Dock = DockStyle.Fill, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter }, 0, 0);
        var wheel = wheels[index] = new() { Dock = DockStyle.Fill, ReferenceLightness = .25 + index * .25, AccessibleName = name + " colour wheel", Margin = new(0) };
        wheel.ValueChanged += (x, y) => Change(() => settings = settings.WithRange(index, settings.Range(index) with { A = x, B = y }));
        panel.Controls.Add(wheel, 0, 1);
        lightness[index] = Number(-25, 25, 1, .1m); lightness[index].AccessibleName = name + " lightness";
        var numericRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = new(0) };
        numericRow.ColumnStyles.Add(new(SizeType.Percent, 100)); numericRow.ColumnStyles.Add(new(SizeType.AutoSize));
        numericRow.Controls.Add(new Label { Text = "Lightness", AutoSize = true, Margin = new(0, 5, 0, 0) }, 0, 0);
        numericRow.Controls.Add(lightness[index], 1, 0); panel.Controls.Add(numericRow, 0, 2);
        var slider = lightnessSliders[index] = Slider(-250, 250); slider.AccessibleName = name + " lightness slider";
        slider.Dock = DockStyle.Fill; panel.Controls.Add(slider, 0, 3);
        lightness[index].ValueChanged += (_, _) => Change(() => settings = settings.WithRange(index, settings.Range(index) with { Lightness = (double)lightness[index].Value / 100 }));
        slider.ValueChanged += (_, _) => Change(() => settings = settings.WithRange(index, settings.Range(index) with { Lightness = slider.Value / 1000d }));
        var reset = new FluentButton { Text = "Reset", AutoSize = true, Anchor = AnchorStyles.None, AccessibleName = "Reset " + name.ToLowerInvariant() };
        reset.Click += (_, _) => Change(() => settings = settings.WithRange(index, default)); panel.Controls.Add(reset, 0, 4);
        return panel;
    }

    private void BuildAdvanced()
    {
        advanced.Controls.Add(new Label { Text = "Tonal weighting · input lightness 0–100", AutoSize = true, Margin = new(0, 8, 0, 0) });
        advanced.Controls.Add(graph);
        var values = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 3, Margin = new(0) };
        values.ColumnStyles.Add(new(SizeType.Absolute, 45));
        for (int i = 0; i < 3; i++)
        {
            values.ColumnStyles.Add(new(SizeType.Percent, 100f / 3));
            values.Controls.Add(new Label { Text = RangeNames[i], AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, i + 1, 0);
            int index = i;
            a[i] = Number(-.1m, .1m, 3, .001m); b[i] = Number(-.1m, .1m, 3, .001m);
            a[i].AccessibleName = RangeNames[i] + " a offset"; b[i].AccessibleName = RangeNames[i] + " b offset";
            a[i].Anchor = b[i].Anchor = AnchorStyles.None;
            values.Controls.Add(a[i], i + 1, 1); values.Controls.Add(b[i], i + 1, 2);
            a[i].ValueChanged += (_, _) => Change(() => settings = settings.WithRange(index, settings.Range(index) with { A = (double)a[index].Value }));
            b[i].ValueChanged += (_, _) => Change(() => settings = settings.WithRange(index, settings.Range(index) with { B = (double)b[index].Value }));
        }
        values.Controls.Add(new Label { Text = "a", AutoSize = true, Margin = new(0, 6, 0, 0) }, 0, 1);
        values.Controls.Add(new Label { Text = "b", AutoSize = true, Margin = new(0, 6, 0, 0) }, 0, 2);
        advanced.Controls.Add(values);
    }

    private Control BuildFooter()
    {
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var reset = new FluentButton { Text = "Reset All", AutoSize = true };
        reset.Click += (_, _) => Change(() => settings = new());
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        ok.Click += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(reset, 0, 0); footer.Controls.Add(ok, 2, 0); footer.Controls.Add(cancel, 3, 0);
        AcceptButton = ok; CancelButton = cancel; return footer;
    }

    private static TableLayoutPanel Stack() => new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, Margin = new(0), GrowStyle = TableLayoutPanelGrowStyle.AddRows };
    private static NumericUpDown Number(decimal min, decimal max, int decimals, decimal step) => new FluentNumberBox()
    { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = step, Width = 86, TextAlign = HorizontalAlignment.Right };
    private static BalanceSlider Slider(int min, int max, int neutral = 0) => new(min, max, neutral) { Height = 28, Margin = new(0) };
    private static Control BuildSliderRow(string name, BalanceSlider slider, NumericUpDown number)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new(0, 4, 0, 0) };
        row.ColumnStyles.Add(new(SizeType.Absolute, 150)); row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.ColumnStyles.Add(new(SizeType.AutoSize));
        row.Controls.Add(new Label { Text = name, AutoSize = true, Margin = new(0, 6, 0, 0) }, 0, 0);
        slider.Dock = DockStyle.Fill; number.AccessibleName = name; slider.AccessibleName = name + " slider";
        row.Controls.Add(slider, 1, 0); row.Controls.Add(number, 2, 0); return row;
    }

    private void ToggleAdvanced()
    {
        bool expanding = !advanced.Visible;
        if (expanding) collapsedHeight = ClientSize.Height;
        advanced.Visible = expanding; advancedToggle.Text = expanding ? "▾ Advanced adjustments" : "▸ Advanced adjustments";
        if (expanding)
        {
            int maximum = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height) - (int)(40 * DeviceDpi / 96f);
            ClientSize = new(ClientSize.Width, Math.Max(ClientSize.Height, Math.Min(maximum, ClientSize.Height + advanced.PreferredSize.Height)));
        }
        else ClientSize = new(ClientSize.Width, Math.Max(MinimumSize.Height - (Height - ClientSize.Height), collapsedHeight));
    }
    private void Change(Action action)
    {
        if (syncing) return;
        var previous = settings;
        action(); settings = settings.Validated(); Sync();
        if (settings != previous && loaded && !previewTimer.Enabled) previewTimer.Start();
    }
    private void Sync()
    {
        syncing = true;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                var value = settings.Range(i); wheels[i].SetValue(value.A, value.B);
                NumericValue.Set(lightness[i], value.Lightness * 100);
                lightnessSliders[i].Value = (int)Math.Round(value.Lightness * 1000);
                NumericValue.Set(a[i], value.A); NumericValue.Set(b[i], value.B);
            }
            NumericValue.Set(overlap, settings.Overlap * 100); NumericValue.Set(strength, settings.Strength * 100);
            overlapSlider.Value = (int)Math.Round(settings.Overlap * 100); strengthSlider.Value = (int)Math.Round(settings.Strength * 100);
            graph.SetState(settings);
            string message = new BalanceKernel(settings).HasLightnessReversal() ? "Lightness reverses locally. Increase overlap or reduce the lightness offsets to soften the effect." : "";
            if (warning.Text != message) warning.Text = message;
            if (warning.Visible != (message.Length > 0)) warning.Visible = message.Length > 0;
        }
        finally { syncing = false; }
    }
    protected override EffectConfigToken OnCreateInitialToken() => new BalanceToken();
    protected override void OnUpdateTokenFromDialog(BalanceToken token) => token.Settings = settings;
    protected override void OnUpdateDialogFromToken(BalanceToken token) { settings = token.Settings.Validated(); Sync(); }
    protected override void OnLoaded() { base.OnLoaded(); loaded = true; }
    protected override void OnDispose(bool disposing)
    { if (disposing) { previewTimer.Dispose(); tooltips.Dispose(); } base.OnDispose(disposing); }
}
