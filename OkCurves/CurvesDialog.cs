using PerceptualColor.Controls;
using OkCurves.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;

namespace OkCurves;

internal sealed class CurvesDialog : EffectConfigForm<CurvesEffect, CurvesToken>
{
    private readonly CurvesSettings[] drafts = Enum.GetValues<TransferMap>().Select(CurvesSettings.Identity).ToArray();
    private CurvesSettings settings = new();
    private readonly ComboBox map = Choice(Enum.GetValues<TransferMap>().Select(m => MapInfo.For(m).Name).ToArray());
    private readonly ComboBox interpolation = Choice("Bézier", "Linear");
    private readonly ComboBox tool = Choice("Points", "Pencil");
    private readonly ComboBox presets = Choice();
    private readonly CheckBox first = new() { Text = "Lightness", Checked = true, AutoSize = true };
    private readonly CheckBox second = new() { Text = "b", AutoSize = true, Visible = false };
    private readonly CheckBox histogram = new() { Text = "Histogram", AutoSize = true };
    private readonly CurveGraph graph = new() { Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Label tip = new() { AutoSize = true, Text = "Click to add; drag to move; right-click to remove." };
    private readonly Label status = new() { AutoSize = true };
    private readonly Label histogramLegend = new() { AutoSize = true, Visible = false };
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 60 };
    private readonly System.Windows.Forms.Timer histogramTimer = new() { Interval = 150 };
    private readonly Stack<CurvesSettings> undo = new(), redo = new();
    private readonly string presetDirectory;
    private readonly List<(string Name, string File)> savedPresets = new();
    private ContextMenuStrip? presetMenu;
    private ImageAnalysis? image;
    private CancellationTokenSource? analysisCancellation;
    private int histogramVersion;
    private bool syncing, loaded, disposed;

    internal CurvesDialog(ImageAnalysis? analysis = null, string? presetDirectory = null)
    {
        image = analysis;
        this.presetDirectory = presetDirectory ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "okCurves", "Presets");
        Text = "okCurves"; FluentDesign.Initialize(this);
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(500, 730); MinimumSize = new(450, 630);
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        Padding = new(16);
        BuildLayout();
        FluentDesign.Apply(this);
        map.AccessibleName = "Transfer map"; interpolation.AccessibleName = "Interpolation";
        tool.AccessibleName = "Drawing tool"; presets.AccessibleName = "Preset";
        map.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || map.SelectedIndex < 0) return;
            drafts[(int)settings.Map] = settings;
            settings = drafts[map.SelectedIndex]; undo.Clear(); redo.Clear();
            first.Checked = true; second.Checked = false;
            Sync(true); QueuePreview(); ClearPresetSelection();
        };
        interpolation.SelectedIndexChanged += (_, _) => Change(() => settings = settings with
        {
            First = settings.First.WithInterpolation((CurveInterpolation)interpolation.SelectedIndex),
            Second = settings.Second.WithInterpolation((CurveInterpolation)interpolation.SelectedIndex)
        });
        tool.SelectedIndexChanged += (_, _) =>
        {
            graph.PencilTool = tool.SelectedIndex == 1;
            tip.Text = graph.PencilTool ? "Draw across the graph. Ctrl+Z undoes a stroke." : "Click to add; drag points or handles; right-click to remove.";
            graph.Invalidate();
        };
        first.CheckedChanged += (_, _) => SyncEditing(); second.CheckedChanged += (_, _) => SyncEditing();
        histogram.CheckedChanged += (_, _) =>
        {
            graph.ShowHistogram = histogram.Checked; histogramLegend.Visible = histogram.Checked;
            QueueHistogram();
        };
        graph.RelativeChromaRequested += () => Change(() => settings = settings with { GamutRelative = !settings.GamutRelative });
        presets.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || presets.SelectedIndex <= 0) return;
            RunPresetAction(() => LoadPreset(Presets.Read(savedPresets[presets.SelectedIndex - 1].File)));
        };
        graph.GestureStarted += Remember;
        graph.CurvesChanged += (a, b) =>
        {
            settings = settings with { First = a, Second = b }; drafts[(int)settings.Map] = settings; QueuePreview();
            ClearPresetSelection();
        };
        graph.ResetRequested += Reset; graph.ResetAllRequested += ResetAll;
        graph.UndoRequested += () => History(undo, redo); graph.RedoRequested += () => History(redo, undo);
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdateTokenFromDialog(); };
        histogramTimer.Tick += (_, _) => { histogramTimer.Stop(); StartHistogram(); };
        FormClosing += (_, e) =>
        {
            previewTimer.Stop();
            if (DialogResult == DialogResult.OK) UpdateTokenFromDialog();
        };
        RefreshPresets(); Sync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Margin = new(0) };
        for (int i = 0; i < root.RowCount; i++) root.RowStyles.Add(new(i == 4 ? SizeType.Percent : SizeType.AutoSize, i == 4 ? 100 : 0));
        root.Controls.Add(new Label { Text = "Transfer Map", AutoSize = true, Margin = new(0, 0, 0, 5) }, 0, 0);
        map.Dock = DockStyle.Fill; map.Margin = new(0, 0, 0, 10); root.Controls.Add(map, 0, 1);
        var presetRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0) };
        presetRow.ColumnStyles.Add(new(SizeType.AutoSize)); presetRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        presetRow.ColumnStyles.Add(new(SizeType.AutoSize)); presetRow.ColumnStyles.Add(new(SizeType.AutoSize));
        presetRow.Controls.Add(new Label { Text = "Preset", AutoSize = true, Margin = new(0, 6, 8, 0) }, 0, 0);
        presets.Dock = DockStyle.Fill; presetRow.Controls.Add(presets, 1, 0);
        var save = new FluentButton { Text = "Save…", AutoSize = true }; save.Click += (_, _) => SavePreset();
        var manage = new FluentButton { Text = "⋯", Width = 32, AccessibleName = "Preset options" };
        manage.Click += (_, _) => ShowPresetMenu(manage);
        presetRow.Controls.Add(save, 2, 0); presetRow.Controls.Add(manage, 3, 0); root.Controls.Add(presetRow, 0, 2);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new(0, 4, 0, 3) };
        interpolation.Width = 96; tool.Width = 96;
        tools.Controls.AddRange([new Label { Text = "Curve", AutoSize = true, Margin = new(0, 6, 6, 0) }, interpolation,
            new Label { Text = "Tool", AutoSize = true, Margin = new(12, 6, 6, 0) }, tool]);
        root.Controls.Add(tools, 0, 3); root.Controls.Add(graph, 0, 4);
        var channels = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new(0) };
        channels.Controls.AddRange([first, second, histogram]); root.Controls.Add(channels, 0, 5);
        var notes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new(0) };
        notes.Controls.Add(histogramLegend); notes.Controls.Add(tip); notes.Controls.Add(status); root.Controls.Add(notes, 0, 6);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var reset = new FluentButton { Text = "Reset", Width = 78 }; reset.Click += (_, _) => Reset();
        var ok = new FluentButton { Text = "OK", Width = 86, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Text = "Cancel", Width = 86, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(reset, 0, 0); footer.Controls.Add(ok, 2, 0); footer.Controls.Add(cancel, 3, 0);
        root.Controls.Add(footer, 0, 7); AcceptButton = ok; CancelButton = cancel; Controls.Add(root);
    }

    private static ComboBox Choice(params string[] items)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(items); if (items.Length > 0) combo.SelectedIndex = 0; return combo;
    }
    private void Remember() { if (syncing) return; undo.Push(settings); redo.Clear(); }
    private void Change(Action action)
    {
        if (syncing) return;
        Remember(); action(); settings.Validate(); drafts[(int)settings.Map] = settings;
        Sync(); QueuePreview(); ClearPresetSelection();
    }
    private void History(Stack<CurvesSettings> from, Stack<CurvesSettings> to)
    {
        if (!from.TryPop(out var previous)) return;
        to.Push(settings); settings = previous; drafts[(int)settings.Map] = settings;
        Sync(true); QueuePreview(); ClearPresetSelection();
    }
    private void Reset() => Change(() => settings = CurvesSettings.Identity(settings.Map) with
    { First = Curve.Identity(settings.Map, settings.First.Interpolation), Second = Curve.Identity(TransferMap.OpponentChannels, settings.Second.Interpolation) });
    private void ResetAll()
    {
        for (int i = 0; i < drafts.Length; i++) drafts[i] = CurvesSettings.Identity((TransferMap)i);
        settings = drafts[(int)settings.Map]; undo.Clear(); redo.Clear(); Sync(true); QueuePreview(); ClearPresetSelection();
    }
    private void Sync(bool clearSelection = false)
    {
        syncing = true;
        try
        {
            map.SelectedIndex = (int)settings.Map; interpolation.SelectedIndex = (int)settings.First.Interpolation;
            var info = MapInfo.For(settings.Map);
            first.Text = info.Channel; second.Visible = settings.Map == TransferMap.OpponentChannels;
            first.Enabled = second.Visible;
            histogramLegend.Text = "Source: fill · Result: outline · " + (info.Input == InputComponent.Opponent ? "a / b" : info.Input.ToString().ToLowerInvariant());
            if (!second.Visible) { first.Checked = true; second.Checked = false; }
            SyncEditing(); graph.SetState(settings, clearSelection);
        }
        finally { syncing = false; }
    }
    private void SyncEditing()
    {
        bool changed = graph.EditFirst != first.Checked || graph.EditSecond != (second.Checked && settings.Map == TransferMap.OpponentChannels);
        graph.EditFirst = first.Checked; graph.EditSecond = second.Checked && settings.Map == TransferMap.OpponentChannels;
        if (changed) graph.SetState(settings, true);
        graph.Invalidate();
    }
    private void QueuePreview()
    {
        if (!loaded) return;
        // Start only once so continuous dragging still produces periodic previews.
        if (!previewTimer.Enabled) previewTimer.Start();
        QueueHistogram();
    }
    protected override EffectConfigToken OnCreateInitialToken() => new CurvesToken();
    protected override void OnUpdateTokenFromDialog(CurvesToken token) => token.Settings = settings;
    protected override void OnUpdateDialogFromToken(CurvesToken token)
    {
        token.Settings.Validate(); settings = token.Settings; drafts[(int)settings.Map] = settings;
        undo.Clear(); redo.Clear(); Sync(true);
        if (loaded) QueueHistogram();
    }
    protected override void OnLoaded() { base.OnLoaded(); loaded = true; if (histogram.Checked) QueueHistogram(); }
    private void QueueHistogram()
    {
        histogramVersion++;
        analysisCancellation?.Cancel();
        if (graph.ResultHistogramSettings?.Map != settings.Map || !histogram.Checked)
        { graph.ResultHistogram = null; graph.ResultHistogramSettings = null; }
        graph.ResultHistogramPending = true; graph.Invalidate();
        if (!loaded || disposed || !histogram.Checked)
        {
            histogramTimer.Stop(); graph.ResultHistogramPending = false; status.Text = string.Empty; return;
        }
        if (settings.IsIdentity && graph.Histogram is not null)
        {
            histogramTimer.Stop(); graph.ResultHistogram = graph.Histogram; graph.ResultHistogramSettings = settings; graph.ResultHistogramPending = false;
            status.Text = graph.Histogram.Weight == 0 ? "No eligible pixels in histogram." : image?.Sampled == true ? "Sampled histograms" : string.Empty;
            return;
        }
        status.Text = "Updating result histogram…";
        if (!histogramTimer.Enabled) histogramTimer.Start();
    }
    private async void StartHistogram()
    {
        if (disposed || !histogram.Checked) return;
        int version = histogramVersion;
        var snapshot = settings;
        var cachedInput = graph.Histogram;
        analysisCancellation?.Cancel();
        var cancellation = analysisCancellation = new();
        try
        {
            image ??= ImageAnalysis.Capture(Environment, Services.GetService<IImagingFactory>()!);
            var source = image;
            var result = await Task.Run(() =>
            {
                var input = cachedInput ?? source.Calculate(cancellation.Token);
                var output = snapshot.IsIdentity ? input : source.CalculateResult(snapshot, cancellation.Token);
                return (Input: input, Output: output);
            }, cancellation.Token);
            if (disposed || cancellation.IsCancellationRequested || version != histogramVersion || !histogram.Checked) return;
            graph.Histogram = result.Input; graph.ResultHistogram = result.Output; graph.ResultHistogramSettings = snapshot; graph.ResultHistogramPending = false;
            graph.Invalidate(); status.Text = result.Input.Weight == 0 ? "No eligible pixels in histogram." : source.Sampled ? "Sampled histograms" : string.Empty;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!disposed && version == histogramVersion) status.Text = "Histogram unavailable: " + ex.Message; }
        finally
        {
            if (ReferenceEquals(analysisCancellation, cancellation)) analysisCancellation = null;
            cancellation.Dispose();
        }
    }

    private void ClearPresetSelection()
    {
        bool previous = syncing; syncing = true; presets.SelectedIndex = 0; syncing = previous;
    }
    private void RefreshPresets(string? selectFile = null)
    {
        syncing = true;
        try
        {
            savedPresets.Clear(); presets.Items.Clear(); presets.Items.Add("Custom");
            int skipped = 0;
            if (Directory.Exists(presetDirectory)) foreach (var file in Directory.EnumerateFiles(presetDirectory, "*.okcurves.json").OrderBy(Path.GetFileName))
            {
                try { var preset = Presets.Read(file); savedPresets.Add((preset.Name, file)); presets.Items.Add(preset.Name); }
                catch (Exception ex) when (ex is IOException or ArgumentException or System.Text.Json.JsonException) { skipped++; }
            }
            presets.SelectedIndex = selectFile is null ? 0 : savedPresets.FindIndex(p => p.File == selectFile) + 1;
            if (skipped > 0) status.Text = $"Skipped {skipped} invalid preset(s).";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Presets unavailable: " + ex.Message; }
        finally { syncing = false; }
    }
    private void SavePreset()
    {
        using var dialog = new Form { Text = "Save curve preset", ClientSize = new(330, 108), Font = Font,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false };
        var name = new TextBox { Left = 16, Top = 16, Width = 298, MaxLength = 100, PlaceholderText = "Preset name", AccessibleName = "Preset name" };
        var save = new FluentButton { Text = "Save", Left = 152, Top = 62, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Text = "Cancel", Left = 238, Top = 62, DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([name, save, cancel]); dialog.AcceptButton = save; dialog.CancelButton = cancel;
        FluentDesign.Initialize(dialog); FluentDesign.Apply(dialog);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        RunPresetAction(() =>
        {
            // Validate before creating the directory or replacing an existing preset.
            Presets.Serialize(name.Text, settings);
            string? existing = savedPresets.FirstOrDefault(p => p.Name.Equals(name.Text.Trim(), StringComparison.OrdinalIgnoreCase)).File;
            if (existing is not null && MessageBox.Show(this, "Replace this preset?", "okCurves", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Directory.CreateDirectory(presetDirectory);
            string file = existing ?? Path.Combine(presetDirectory, Guid.NewGuid().ToString("N") + ".okcurves.json");
            Presets.Save(file, name.Text, settings); RefreshPresets(file);
        });
    }
    private void LoadPreset(CurvePreset preset)
    {
        drafts[(int)settings.Map] = settings; settings = preset.Settings; drafts[(int)settings.Map] = settings;
        undo.Clear(); redo.Clear(); first.Checked = true; second.Checked = false; Sync(true); QueuePreview();
    }
    internal ContextMenuStrip ShowPresetMenu(Control anchor)
    {
        presetMenu ??= CreatePresetMenu();
        presetMenu.Items["DeletePreset"]!.Enabled = presets.SelectedIndex > 0;
        presetMenu.Show(anchor, new Point(0, anchor.Height));
        return presetMenu;
    }
    private ContextMenuStrip CreatePresetMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Import…", null, (_, _) => RunPresetAction(() =>
        {
            using var file = new OpenFileDialog { Filter = "okCurves presets|*.okcurves.json|JSON files|*.json", Title = "Import curve preset" };
            if (file.ShowDialog(this) != DialogResult.OK) return;
            var preset = Presets.Read(file.FileName); Directory.CreateDirectory(presetDirectory);
            string destination = Path.Combine(presetDirectory, Guid.NewGuid().ToString("N") + ".okcurves.json");
            Presets.Save(destination, preset.Name, preset.Settings); RefreshPresets(destination); LoadPreset(preset);
        }));
        menu.Items.Add("Export current curve…", null, (_, _) => RunPresetAction(() =>
        {
            using var file = new SaveFileDialog { Filter = "okCurves presets|*.okcurves.json", DefaultExt = "okcurves.json", FileName = "Curve.okcurves.json", Title = "Export curve preset" };
            if (file.ShowDialog(this) == DialogResult.OK) Presets.Save(file.FileName, Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(file.FileName)), settings);
        }));
        var delete = menu.Items.Add("Delete selected preset", null, (_, _) => RunPresetAction(() =>
        {
            int index = presets.SelectedIndex - 1; if (index < 0) return;
            var preset = savedPresets[index];
            if (MessageBox.Show(this, $"Delete “{preset.Name}”?", "okCurves", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            File.Delete(preset.File); RefreshPresets();
        }));
        delete.Name = "DeletePreset";
        // Closed is raised before WinForms finishes reparenting the dropdown.
        // Keep the menu for the dialog lifetime; disposing in Closed can crash.
        return menu;
    }
    private void RunPresetAction(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        { MessageBox.Show(this, ex.Message, "Curve preset", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            disposed = true; previewTimer.Dispose(); histogramTimer.Dispose(); analysisCancellation?.Cancel(); analysisCancellation = null; image = null;
            presetMenu?.Dispose(); presetMenu = null;
        }
        base.OnDispose(disposing);
    }
}
