using System.Globalization;
using OkBalance;
using PaintDotNet.Effects;
using PerceptualColor;
using PaintDotNet.Effects.Gpu;

namespace PerceptualColor.Controls;

internal sealed record MatchDialogState
{
    internal int? TargetRgb { get; init; }
    internal int? ReplacementRgb { get; init; }
    internal ReplacementMode ReplacementMode { get; init; }
    internal MatchSettings Match { get; init; } = new();
    internal bool PreviewMask { get; init; }
    internal bool Decontaminate { get; init; }
}

internal abstract class ColorMatchDialog<TEffect, TToken> : EffectConfigForm<TEffect, TToken>
    where TEffect : GpuImageEffect<TToken>
    where TToken : EffectConfigToken, new()
{
    private readonly TableLayoutPanel content = Stack();
    private readonly TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new(0) };
    private readonly Panel viewport = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = new(0) };
    private readonly TableLayoutPanel footer;
    private readonly TableLayoutPanel custom = Stack();
    private readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Match by" };
    private readonly TargetColorWheel wheel = new() { Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Panel swatch = new() { Width = 28, Height = 24, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox hex = new() { Width = 83, AccessibleName = "Target sRGB hex" };
    private readonly CheckBox invert = new() { Text = "Invert match", AutoSize = true };
    private readonly CheckBox preview = new() { Text = "Preview mask", AutoSize = true };
    private readonly GroupBox advanced = new() { Text = "Advanced", Dock = DockStyle.Fill, AutoSize = true, Padding = new(8) };
    private readonly CheckBox decontaminate = new() { Text = "Decontaminate edge colors", AutoSize = true };
    private readonly Label warning = new() { AutoSize = true, MaximumSize = new(425, 0) };
    private readonly Button ok = new FluentButton { Text = "OK", DialogResult = DialogResult.OK, Width = 82 };
    private readonly ToolTip tips = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    private readonly (float Tolerance, float Softness)[] distances = new (float, float)[Enum.GetValues<MatchMode>().Length];
    private readonly NumberRow tolerance, softness, strength, lightnessWeight, chromaWeight, hueWeight;
    private readonly NumericUpDown hsvHue = ColorNumber("HSV hue (°)", 360, 1);
    private readonly NumericUpDown hsvSaturation = ColorNumber("HSV saturation (%)", 100, 1);
    private readonly NumericUpDown hsvValue = ColorNumber("HSV value (%)", 100, 1);
    private readonly NumericUpDown lchLightness = ColorNumber("Oklch lightness (%)", 100, 1);
    private readonly NumericUpDown lchChroma = ColorNumber("Oklch chroma", .4m, 3);
    private readonly NumericUpDown lchHue = ColorNumber("Oklch hue (°)", 360, 1);
    private readonly BalanceSlider lightnessSlider = new(0, 1000) { Dock = DockStyle.Fill, Height = 26, AccessibleName = "Oklch lightness slider" };
    private readonly bool canReplace;
    private readonly RadioButton sourcePicker = new() { Text = "Source", AutoSize = true, Checked = true };
    private readonly RadioButton replacementPicker = new() { Text = "Replacement", AutoSize = true };
    private readonly Panel sourceSwatch = new() { Width = 20, Height = 20, BorderStyle = BorderStyle.FixedSingle };
    private readonly Panel replacementSwatch = new() { Width = 20, Height = 20, BorderStyle = BorderStyle.FixedSingle };
    private readonly ComboBox replacementMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Replacement mode" };
    private MatchDialogState settings = new();
    private bool editingReplacement;
    private int initialRgb = 0xffffff;
    private bool syncing, loaded;

    protected ColorMatchDialog(string title, bool canReplace)
    {
        Text = title;
        this.canReplace = canReplace;
        FluentDesign.Initialize(this);
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        Padding = new(14);
        // Size the window independently of the percent columns inside it.
        ClientSize = new(478, 420);
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        viewport.Controls.Add(content);
        layout.Controls.Add(viewport, 0, 0);
        Controls.Add(layout);

        var target = new TableLayoutPanel { Dock = DockStyle.Fill, Height = canReplace ? 218 : 214, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        target.RowStyles.Add(new(SizeType.Percent, 100));
        target.ColumnStyles.Add(new(SizeType.Absolute, 172));
        target.ColumnStyles.Add(new(SizeType.Percent, 100));
        target.Controls.Add(wheel, 0, 0);
        var targetFields = Stack();
        targetFields.Dock = DockStyle.None;
        targetFields.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        targetFields.Margin = new(10, 0, 0, 0);
        var targetColor = Flow();
        if (canReplace)
        {
            var swatches = Flow();
            swatches.Controls.AddRange([sourcePicker, sourceSwatch, replacementPicker, replacementSwatch]);
            targetFields.Controls.Add(swatches);
            targetColor.Controls.Add(new Label { Text = "Hex", AutoSize = true, Margin = new(3, 5, 3, 0) });
        }
        else
        {
            targetColor.Controls.Add(swatch);
            targetFields.Controls.Add(new Label { Text = "Target color", AutoSize = true });
        }
        targetColor.Controls.Add(hex);
        targetFields.Controls.Add(targetColor);
        targetFields.Controls.Add(ColorValues("HSV", ("H °", hsvHue), ("S %", hsvSaturation), ("V %", hsvValue)));
        targetFields.Controls.Add(ColorValues("Oklch", ("L %", lchLightness), ("C", lchChroma), ("H °", lchHue)));
        targetFields.Controls.Add(lightnessSlider);
        target.Controls.Add(targetFields, 1, 0);
        content.Controls.Add(target);
        tips.SetToolTip(wheel, "Click or drag to pick a color. Angle selects hue and distance from the center selects chroma. Adjust lightness to choose a hue at pure black or white.");
        tips.SetToolTip(hex, "To sample the canvas, set the primary color before opening the effect.");
        if (canReplace)
        {
            replacementMode.Items.AddRange(["Relative shift", "Exact color", "Preserve lightness"]);
            content.Controls.Add(Row("Replacement mode", replacementMode));
            replacementMode.SelectedIndexChanged += (_, _) =>
            {
                if (!syncing && replacementMode.SelectedIndex >= 0)
                    Set(settings with { ReplacementMode = (ReplacementMode)replacementMode.SelectedIndex });
            };
            replacementPicker.CheckedChanged += (_, _) =>
            {
                editingReplacement = replacementPicker.Checked;
                if (syncing) return;
                SyncTarget(updateWheel: true, updateHex: true);
                ValidateInput();
            };
            sourceSwatch.Click += (_, _) => sourcePicker.Checked = true;
            replacementSwatch.Click += (_, _) => replacementPicker.Checked = true;
        }
        mode.Items.AddRange(Enum.GetNames<MatchMode>());
        content.Controls.Add(Row("Match by", mode));

        tolerance = AddNumber(content, "Tolerance", 1000, 1000, ChangeDistances);
        softness = AddNumber(content, "Softness", 1000, 1000, ChangeDistances);
        strength = AddNumber(content, "Strength (%)", 100, 1, () => Change(settings.Match with { Strength = strength!.Value / 100 }));
        lightnessWeight = AddNumber(custom, "Lightness weight (%)", 200, 1, ChangeWeights);
        chromaWeight = AddNumber(custom, "Chroma weight (%)", 200, 1, ChangeWeights);
        hueWeight = AddNumber(custom, "Hue weight (%)", 200, 1, ChangeWeights);
        content.Controls.Add(custom);
        var checkboxes = Flow();
        checkboxes.Controls.AddRange([invert, preview]);
        content.Controls.Add(checkboxes);
        decontaminate.Dock = DockStyle.Top;
        advanced.Controls.Add(decontaminate);
        if (!canReplace) content.Controls.Add(advanced);
        content.Controls.Add(warning);
        tips.SetToolTip(decontaminate, "Use the target as a flat matte to reduce residual color on partially removed edges.");

        var reset = new FluentButton { Text = "Reset", AutoSize = true };
        var cancel = new FluentButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 82 };
        var actions = Flow();
        actions.FlowDirection = FlowDirection.RightToLeft;
        actions.Controls.AddRange([cancel, ok]);
        footer = Row(null, actions);
        footer.Controls.Add(reset, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        AcceptButton = ok;
        CancelButton = cancel;

        mode.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || mode.SelectedIndex < 0) return;
            var saved = distances[mode.SelectedIndex];
            Change(settings.Match with { Mode = (MatchMode)mode.SelectedIndex, Tolerance = saved.Tolerance, Softness = saved.Softness });
        };
        invert.CheckedChanged += (_, _) => Change(settings.Match with { Invert = invert.Checked });
        preview.CheckedChanged += (_, _) => { if (!syncing) Set(settings with { PreviewMask = preview.Checked }); };
        decontaminate.CheckedChanged += (_, _) => { if (!syncing) Set(settings with { Decontaminate = decontaminate.Checked }); };
        foreach (var hsvField in new[] { hsvHue, hsvSaturation, hsvValue })
            hsvField.ValueChanged += (_, _) => ChangeHsv();
        lchLightness.ValueChanged += (_, _) =>
        {
            if (!syncing) wheel.SetLightness((double)lchLightness.Value / 100);
        };
        lightnessSlider.ValueChanged += (_, _) =>
        {
            if (!syncing) wheel.SetLightness(lightnessSlider.Value / 1000d);
        };
        lchChroma.ValueChanged += (_, _) => ChangeChromaAndHue();
        lchHue.ValueChanged += (_, _) => ChangeChromaAndHue();
        wheel.ColorChanged += rgb =>
        {
            SetEditedColor(rgb);
            SyncTarget(updateWheel: false, updateHex: true);
            ValidateInput();
            QueuePreview();
        };
        hex.TextChanged += (_, _) =>
        {
            if (!syncing && TryHex(out int rgb))
            {
                SetEditedColor(rgb);
                SyncTarget(updateWheel: true, updateHex: false);
                QueuePreview();
            }
            if (!syncing) ValidateInput();
        };
        hex.Leave += (_, _) => { if (TryHex(out _)) SyncTarget(updateWheel: false, updateHex: true, updateHsv: false); };
        reset.Click += (_, _) =>
        {
            Array.Fill(distances, (.05f, .03f));
            Set(new MatchDialogState { TargetRgb = initialRgb, ReplacementRgb = initialRgb }, updateWheel: true);
            sourcePicker.Checked = true;
        };
        Array.Fill(distances, (.05f, .03f));
        timer.Tick += (_, _) => { timer.Stop(); UpdateTokenFromDialog(); };
        FormClosing += (_, e) =>
        {
            timer.Stop();
            if (DialogResult != DialogResult.OK) return;
            if (!ValidateInput())
            {
                e.Cancel = true;
                return;
            }
            settings = settings with { PreviewMask = false };
            UpdateTokenFromDialog();
        };
        FluentDesign.Apply(this);
        Sync();
    }

    private bool TryHex(out int rgb)
    {
        string value = hex.Text.Trim().TrimStart('#');
        rgb = 0;
        return value.Length == 6 && int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
    }

    private bool ValidateInput()
    {
        string? error = TryHex(out _) ? ColorMatchShader.Error(settings.Match, ColorMatchShader.TargetLab(ColorMatchShader.DecodeRgb(settings.TargetRgb ?? initialRgb))) : "Enter a six-digit sRGB hex color.";
        bool layoutChanged = warning.Text != (error ?? "");
        warning.Text = error ?? "";
        warning.Visible = error != null;
        ok.Enabled = error == null;
        if (loaded && layoutChanged && !syncing) FitContent();
        return error == null;
    }

    private void ChangeDistances()
    {
        if (syncing) return;
        float t = tolerance.Value, s = softness.Value;
        distances[(int)settings.Match.Mode] = (t, s);
        Change(settings.Match with { Tolerance = t, Softness = s });
    }

    private void ChangeWeights()
    {
        if (syncing) return;
        Change(settings.Match with
        {
            LightnessWeight = lightnessWeight.Value / 100,
            ChromaWeight = chromaWeight.Value / 100,
            HueWeight = hueWeight.Value / 100
        });
    }

    private void Change(MatchSettings match)
    {
        if (!syncing) Set(settings with { Match = match });
    }

    private void Set(MatchDialogState next, bool updateWheel = false)
    {
        settings = next;
        Sync(updateWheel);
        QueuePreview();
    }

    private void QueuePreview()
    {
        if (loaded && !timer.Enabled) timer.Start();
    }

    private void Sync(bool updateWheel = true)
    {
        syncing = true;
        try
        {
            var match = settings.Match;
            SyncTarget(updateWheel, updateHex: true, updateHsv: updateWheel);
            if (canReplace) replacementMode.SelectedIndex = (int)settings.ReplacementMode;
            mode.SelectedIndex = (int)match.Mode;
            tolerance.Value = match.Tolerance;
            softness.Value = match.Softness;
            strength.Value = match.Strength * 100;
            lightnessWeight.Value = match.LightnessWeight * 100;
            chromaWeight.Value = match.ChromaWeight * 100;
            hueWeight.Value = match.HueWeight * 100;
            custom.Visible = match.Mode == MatchMode.Custom;
            invert.Checked = match.Invert;
            preview.Checked = settings.PreviewMask;
            decontaminate.Checked = settings.Decontaminate && !match.Invert;
            decontaminate.Enabled = !match.Invert;
            string units = match.Mode == MatchMode.Hue ? "Fraction of 180° (0.100 = 18°)." : "Oklab-derived distance units.";
            tolerance.SetTip(tips, "Full match through this distance. " + units);
            softness.SetTip(tips, "Falloff beyond the tolerance. " + units);
            ValidateInput();
            if (loaded) FitContent();
        }
        finally { syncing = false; }
    }

    private void SetEditedColor(int rgb) => settings = editingReplacement
        ? settings with { ReplacementRgb = rgb }
        : settings with { TargetRgb = rgb };

    private void ChangeHsv()
    {
        if (syncing) return;
        int rgb = new TargetHsv((double)hsvHue.Value, (double)hsvSaturation.Value / 100, (double)hsvValue.Value / 100).ToRgb();
        SetEditedColor(rgb);
        SyncTarget(updateWheel: true, updateHex: true, updateHsv: false);
        ValidateInput();
        QueuePreview();
    }

    private void ChangeChromaAndHue()
    {
        if (!syncing) wheel.SetLch((double)lchChroma.Value, (double)lchHue.Value);
    }

    private void SyncTarget(bool updateWheel, bool updateHex, bool updateHsv = true)
    {
        bool wasSyncing = syncing;
        syncing = true;
        try
        {
            int source = settings.TargetRgb ?? initialRgb;
            int replacement = settings.ReplacementRgb ?? initialRgb;
            int rgb = editingReplacement ? replacement : source;
            sourceSwatch.BackColor = DisplayColor(source);
            replacementSwatch.BackColor = DisplayColor(replacement);
            if (updateWheel) wheel.SetRgb(rgb);
            if (updateHex) hex.Text = $"#{rgb:X6}";
            swatch.BackColor = DisplayColor(rgb);
            if (updateHsv)
            {
                var hsv = TargetHsv.FromRgb(rgb);
                hsvHue.Value = RoundColor(hsv.Hue, 1);
                hsvSaturation.Value = RoundColor(hsv.Saturation * 100, 1);
                hsvValue.Value = RoundColor(hsv.Value * 100, 1);
            }
            lchLightness.Value = RoundColor(wheel.Lightness * 100, 1);
            lchChroma.Value = RoundColor(wheel.Chroma, 3);
            lchHue.Value = RoundColor(wheel.Hue, 1);
            lightnessSlider.Value = (int)Math.Round(wheel.Lightness * 1000);
        }
        finally { syncing = wasSyncing; }
    }

    private static Color DisplayColor(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

    private void FitContent()
    {
        int width = ClientSize.Width - Padding.Horizontal;
        int height = content.GetPreferredSize(new Size(width, 0)).Height
            + footer.GetPreferredSize(new Size(width, 0)).Height
            + footer.Margin.Vertical + Padding.Vertical;
        int workingHeight = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height) - Padding.Vertical;
        int preferredHeight = Math.Min(height, workingHeight);
        if (ClientSize.Height != preferredHeight)
            ClientSize = new Size(ClientSize.Width, preferredHeight);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (loaded) FitContent();
    }

    protected abstract int GetPrimaryRgb();
    protected abstract MatchDialogState ReadSettings(TToken token);
    protected abstract void WriteSettings(TToken token, MatchDialogState state);

    protected override EffectConfigToken OnCreateInitialToken() => new TToken();
    protected override void OnUpdateTokenFromDialog(TToken token) => WriteSettings(token, settings);
    protected override void OnUpdateDialogFromToken(TToken token)
    {
        settings = ReadSettings(token) with { PreviewMask = false };
        distances[(int)settings.Match.Mode] = (settings.Match.Tolerance, settings.Match.Softness);
        Sync();
    }

    protected override void OnLoaded()
    {
        base.OnLoaded();
        if (loaded) return;
        try { initialRgb = GetPrimaryRgb(); }
        catch (PaintDotNet.NotInitializedException) { initialRgb = 0xffffff; }
        settings = settings with
        {
            TargetRgb = settings.TargetRgb ?? initialRgb,
            ReplacementRgb = settings.ReplacementRgb ?? initialRgb
        };
        loaded = true;
        Sync();
        UpdateTokenFromDialog();
    }

    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            if (!canReplace)
            {
                replacementPicker.Dispose();
                sourcePicker.Dispose();
                replacementSwatch.Dispose();
                sourceSwatch.Dispose();
                replacementMode.Dispose();
            }
            else
            {
                swatch.Dispose();
                advanced.Dispose();
            }
            timer.Dispose();
            tips.Dispose();
        }
        base.OnDispose(disposing);
    }

    private static decimal RoundColor(double value, int decimals) => decimal.Round((decimal)value, decimals);

    private static NumericUpDown ColorNumber(string name, decimal maximum, int decimals) => new FluentNumberBox
    {
        AccessibleName = name, Maximum = maximum, DecimalPlaces = decimals,
        Increment = decimals == 3 ? .001m : .1m, Dock = DockStyle.Fill, TextAlign = HorizontalAlignment.Right
    };

    private static TableLayoutPanel ColorValues(string label, params (string Caption, NumericUpDown Field)[] values)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0, 1, 0, 1) };
        row.ColumnStyles.Add(new(SizeType.Absolute, 48));
        row.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        for (int i = 0; i < values.Length; i++)
        {
            row.ColumnStyles.Add(new(SizeType.Percent, 100f / values.Length));
            row.Controls.Add(new Label { Text = values[i].Caption, AutoSize = true }, i + 1, 0);
            row.Controls.Add(values[i].Field, i + 1, 1);
        }
        return row;
    }

    private static TableLayoutPanel Stack() => new()
    {
        AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Margin = new(0),
        GrowStyle = TableLayoutPanelGrowStyle.AddRows
    };

    private static FlowLayoutPanel Flow() => new()
    {
        AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new(0)
    };

    private static TableLayoutPanel Row(string? label, Control control)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new(0, 2, 0, 2) };
        row.ColumnStyles.Add(new(SizeType.Absolute, 150));
        row.ColumnStyles.Add(new(SizeType.Percent, 100));
        if (label != null)
            row.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        row.Controls.Add(control, 1, 0);
        return row;
    }

    private static NumberRow AddNumber(TableLayoutPanel parent, string name, int max, int scale, Action changed)
    {
        var row = new NumberRow(name, max, scale, changed);
        parent.Controls.Add(Row(name, row));
        return row;
    }

    private sealed class NumberRow : TableLayoutPanel
    {
        private readonly BalanceSlider slider;
        private readonly NumericUpDown number;

        internal NumberRow(string name, int maximum, int scale, Action changed)
        {
            AutoSize = true;
            Dock = DockStyle.Fill;
            ColumnCount = 2;
            Margin = new(0);
            ColumnStyles.Add(new(SizeType.Percent, 100));
            ColumnStyles.Add(new(SizeType.AutoSize));
            slider = new BalanceSlider(0, maximum) { Dock = DockStyle.Fill, Height = 26, AccessibleName = name + " slider" };
            number = new FluentNumberBox
            {
                Maximum = (decimal)maximum / scale, DecimalPlaces = scale == 1000 ? 3 : 0,
                Increment = 1m / scale, Width = 75, AccessibleName = name, TextAlign = HorizontalAlignment.Right
            };
            Controls.Add(slider, 0, 0);
            Controls.Add(number, 1, 0);
            slider.ValueChanged += (_, _) => number.Value = (decimal)slider.Value / scale;
            number.ValueChanged += (_, _) =>
            {
                slider.Value = (int)(number.Value * scale);
                changed();
            };
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal float Value
        {
            get => (float)number.Value;
            set => number.Value = decimal.Round((decimal)value, number.DecimalPlaces);
        }

        internal void SetTip(ToolTip tips, string message)
        {
            tips.SetToolTip(slider, message);
            tips.SetToolTip(number, message);
        }
    }
}
