using PerceptualColor.Controls;
using System.Drawing.Drawing2D;
using OkCurves.Core;
using PerceptualColor;

namespace OkCurves;

internal class CurveGraph : Control
{
    private CurvesSettings settings = new();
    private int selected = -1, handleSide;
    private bool dragging;
    private PointF previous;
    private readonly ToolTip tooltip = new();
    private readonly ToolStripMenuItem relativeChroma = new("Preserve gamut-relative chroma");
    internal bool PencilTool;
    internal bool EditFirst = true, EditSecond;
    internal bool ShowHistogram;
    internal InputHistogram? Histogram;
    internal InputHistogram? ResultHistogram;
    internal CurvesSettings? ResultHistogramSettings;
    internal bool ResultHistogramPending;
    internal event Action<Curve, Curve>? CurvesChanged;
    internal event Action? GestureStarted, UndoRequested, RedoRequested, ResetRequested, ResetAllRequested, RelativeChromaRequested;

    internal CurveGraph()
    {
        DoubleBuffered = true; ResizeRedraw = true; TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        AccessibleName = "Transfer curve graph";
        AccessibleDescription = "Click to add a point, drag to move, right-click to delete. Arrow keys move the selected point. Ctrl+Z undoes.";
        var menu = new ContextMenuStrip();
        menu.Items.Add("Edit selected point…", null, (_, _) => EditNumeric());
        menu.Items.Add("Automatic tangent", null, (_, _) => AutomaticTangent());
        relativeChroma.Click += (_, _) => RelativeChromaRequested?.Invoke(); menu.Items.Add(relativeChroma);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Reset current map", null, (_, _) => ResetRequested?.Invoke());
        menu.Items.Add("Reset all maps", null, (_, _) => ResetAllRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Undo", null, (_, _) => UndoRequested?.Invoke());
        menu.Items.Add("Redo", null, (_, _) => RedoRequested?.Invoke());
        ContextMenuStrip = menu;
    }

    internal void SetState(CurvesSettings value, bool clearSelection = false)
    {
        settings = value;
        relativeChroma.Checked = settings.GamutRelative;
        relativeChroma.Enabled = settings.Map is not (TransferMap.ChromaToChroma or TransferMap.HueToChroma or TransferMap.LightnessToChroma or TransferMap.OpponentChannels);
        if (clearSelection || selected >= Active.Points.Length) selected = -1;
        Invalidate();
    }
    private Curve Active => EditFirst ? settings.First : settings.Second;
    private bool CanEdit => EditFirst || (settings.Map == TransferMap.OpponentChannels && EditSecond);
    internal RectangleF Plot
    {
        get
        {
            float scale = DeviceDpi / 96f;
            float size = Math.Max(1, Math.Min(Width - 68 * scale, Height - 78 * scale));
            return new((Width - size) / 2 + 10 * scale, 24 * scale, size, size);
        }
    }
    private PointF ScreenPoint(double x, double y) { var r = Plot; return new(r.Left + (float)x * r.Width, r.Bottom - (float)y * r.Height); }
    private PointF Normalize(Point location) { var r = Plot; return new(Math.Clamp((location.X - r.Left) / r.Width, 0, 1), Math.Clamp((r.Bottom - location.Y) / r.Height, 0, 1)); }
    private float Radius => 5 * DeviceDpi / 96f;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; var r = Plot; var info = MapInfo.For(settings.Map);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var background = new SolidBrush(BackColor);
        g.FillRectangle(background, r);
        using var border = new Pen(SystemColors.ControlDark);
        using var grid = new Pen(Color.FromArgb(65, ForeColor)) { DashStyle = DashStyle.Dot };
        for (int i = 1; i < 4; i++)
        {
            float t = i / 4f;
            g.DrawLine(grid, r.Left + t * r.Width, r.Top, r.Left + t * r.Width, r.Bottom);
            g.DrawLine(grid, r.Left, r.Top + t * r.Height, r.Right, r.Top + t * r.Height);
        }
        using var neutral = new Pen(Color.FromArgb(95, ForeColor)) { DashStyle = DashStyle.Dash };
        g.DrawLine(neutral, ScreenPoint(0, info.Neutral(0)), ScreenPoint(1, info.Neutral(1)));
        if (ShowHistogram && Histogram is not null)
        {
            int channels = settings.Map == TransferMap.OpponentChannels ? 2 : 1;
            double max = 0;
            for (int channel = 0; channel < channels; channel++)
            {
                max = Math.Max(max, Histogram.For(settings.Map, channel).Max());
                if (ResultHistogram is not null) max = Math.Max(max, ResultHistogram.For(settings.Map, channel).Max());
            }
            for (int channel = 0; channel < channels; channel++)
            {
                DrawHistogram(g, Histogram.For(settings.Map, channel), ForeColor, max, false);
                if (ResultHistogram is not null)
                {
                    Color color = channels == 1 ? SystemColors.Highlight : channel == 0 ? Color.Coral : Color.DeepSkyBlue;
                    DrawHistogram(g, ResultHistogram.For(settings.Map, channel), color, max, true);
                }
            }
        }
        if (settings.Map == TransferMap.OpponentChannels)
        {
            DrawCurve(g, settings.Second, Color.DeepSkyBlue, EditSecond);
            DrawCurve(g, settings.First, Color.Coral, EditFirst);
        }
        else DrawCurve(g, settings.First, ForeColor, EditFirst);
        g.DrawRectangle(border, r.X, r.Y, r.Width, r.Height);
        using var text = new SolidBrush(ForeColor);
        using var format = new StringFormat { Alignment = StringAlignment.Center };
        float line = Font.Height;
        g.DrawString(info.OutputLabel, Font, text, r.Left, r.Top - line - 3);
        foreach (double x in new[] { 0d, .5, 1d })
        {
            float at = ScreenPoint(x, 0).X;
            g.DrawString(info.InputValue(x).ToString("0.##") + (info.Periodic ? "°" : ""), Font, text, at, r.Bottom + 3, format);
        }
        using var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        foreach (double y in new[] { 0d, .5, 1d })
            g.DrawString(info.OutputValue(y).ToString("0.##"), Font, text, r.Left - 5, ScreenPoint(0, y).Y, rightAlign);
        float labelY = r.Bottom + line + 5;
        if (info.Periodic)
        {
            for (int x = 0; x < (int)r.Width; x++)
            {
                double hue = x / (double)r.Width * Math.PI * 2;
                double ca = Math.Cos(hue), cb = Math.Sin(hue), c = Math.Min(.12, ColorConversion.MaxChroma(.7, ca, cb));
                var rgb = ColorConversion.ToRgb(.7, c * ca, c * cb);
                using var pen = new Pen(Color.FromArgb(ColorConversion.Byte(ColorConversion.Encode(rgb.X)),
                    ColorConversion.Byte(ColorConversion.Encode(rgb.Y)), ColorConversion.Byte(ColorConversion.Encode(rgb.Z))));
                g.DrawLine(pen, r.Left + x, labelY, r.Left + x, labelY + 8 * DeviceDpi / 96f);
            }
            labelY += 10 * DeviceDpi / 96f;
        }
        g.DrawString(info.InputLabel, Font, text, r.Left + r.Width / 2, labelY, format);
        if (Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(Rectangle.Round(r), 3, 3), ForeColor, BackColor);
    }

    private void DrawHistogram(Graphics g, double[] bins, Color color, double max, bool result)
    {
        if (max <= 0) return;
        var p = new List<PointF> { ScreenPoint(0, 0) };
        for (int i = 0; i < bins.Length; i++) p.Add(ScreenPoint(i / (double)(bins.Length - 1), Math.Log(1 + bins[i]) / Math.Log(1 + max) * .85));
        p.Add(ScreenPoint(1, 0));
        if (result)
        {
            using var pen = new Pen(Color.FromArgb(ResultHistogramPending ? 100 : 190, color), 1.25f * DeviceDpi / 96f);
            g.DrawLines(pen, p.ToArray());
        }
        else { using var brush = new SolidBrush(Color.FromArgb(35, color)); g.FillPolygon(brush, p.ToArray()); }
    }
    private void DrawCurve(Graphics g, Curve curve, Color color, bool editing)
    {
        var evaluator = new CurveEvaluator(curve, MapInfo.For(settings.Map).Periodic);
        int count = Math.Max(2, (int)Plot.Width);
        var points = Enumerable.Range(0, count + 1).Select(i => ScreenPoint(i / (double)count, evaluator.Evaluate(i / (double)count))).ToArray();
        using var pen = new Pen(Color.FromArgb(editing ? 255 : 135, color), (editing ? 2 : 1.5f) * DeviceDpi / 96f);
        g.DrawLines(pen, points);
        if (!editing || PencilTool) return;
        bool active = ReferenceEquals(curve, Active);
        if (active && selected >= 0 && curve.Interpolation == CurveInterpolation.Bezier)
        {
            using var handlePen = new Pen(Color.FromArgb(140, color));
            foreach (int side in new[] { -1, 1 })
            {
                if (!TryHandle(side, out PointF position, out _)) continue;
                var p = curve.Points[selected];
                g.DrawLine(handlePen, ScreenPoint(p.X, p.Y), position);
                g.DrawRectangle(handlePen, position.X - Radius / 2, position.Y - Radius / 2, Radius, Radius);
            }
        }
        using var fill = new SolidBrush(color); using var inner = new SolidBrush(BackColor);
        for (int i = 0; i < curve.Points.Length; i++)
        {
            var p = ScreenPoint(curve.Points[i].X, curve.Points[i].Y);
            float radius = curve.Points.Length > 64 ? Radius * .45f : Radius;
            if (active && i == selected) radius += 1;
            g.FillEllipse(fill, p.X - radius, p.Y - radius, radius * 2, radius * 2);
            if (!(active && i == selected)) g.FillEllipse(inner, p.X - radius / 2, p.Y - radius / 2, radius, radius);
        }
    }

    private bool TryHandle(int side, out PointF position, out double dx)
    {
        position = default; dx = 0;
        if (selected < 0 || selected >= Active.Points.Length || selected + side < 0 || selected + side >= Active.Points.Length) return false;
        if (settings.Map == TransferMap.ChromaToChroma && selected == 0) return false;
        var p = Active.Points[selected];
        dx = (Active.Points[selected + side].X - p.X) / 3;
        var evaluator = new CurveEvaluator(Active, MapInfo.For(settings.Map).Periodic);
        position = ScreenPoint(p.X + dx, p.Y + evaluator.Tangent(selected) * dx);
        return true;
    }
    private int Hit(Point location)
    {
        int nearest = -1; double best = Radius * 2;
        for (int i = 0; i < Active.Points.Length; i++)
        {
            var p = ScreenPoint(Active.Points[i].X, Active.Points[i].Y);
            double distance = Distance(location, p);
            if (distance <= best) { best = distance; nearest = i; }
        }
        return nearest;
    }
    private static double Distance(Point a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        var hitArea = Plot; hitArea.Inflate(Radius * 2, Radius * 2);
        if (!hitArea.Contains(e.Location) || !CanEdit) return;
        if (e.Button == MouseButtons.Right)
        {
            int hit = Hit(e.Location);
            if (hit > 0 && hit < Active.Points.Length - 1)
            {
                // Suppress the menu for the documented right-click delete gesture.
                ContextMenuStrip?.Close(); GestureStarted?.Invoke(); selected = hit;
                DeleteSelected(); suppressMenu = true;
            }
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        GestureStarted?.Invoke(); dragging = true; Capture = true; handleSide = 0;
        previous = Normalize(e.Location);
        if (PencilTool) { Apply(c => c.Pencil(previous.X, previous.Y, previous.X, previous.Y, settings.Map)); return; }
        if (Active.Interpolation == CurveInterpolation.Bezier)
            foreach (int side in new[] { -1, 1 })
                if (TryHandle(side, out PointF handle, out _) && Distance(e.Location, handle) <= Radius * 2) { handleSide = side; return; }
        selected = Hit(e.Location);
        if (selected < 0)
        {
            int inserted = -1;
            var original = Active;
            Apply(c =>
            {
                var updated = c.Insert(previous.X, previous.Y, out int index);
                if (ReferenceEquals(c, original)) inserted = index;
                return updated;
            });
            selected = inserted;
        }
        Invalidate();
    }
    private bool suppressMenu;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x007B && suppressMenu) { suppressMenu = false; return; }
        base.WndProc(ref m);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = Normalize(e.Location);
        if (dragging && CanEdit)
        {
            if (PencilTool) Apply(c => c.Pencil(previous.X, previous.Y, p.X, p.Y, settings.Map));
            else if (selected >= 0)
            {
                if (handleSide != 0 && TryHandle(handleSide, out _, out double dx))
                {
                    var knot = Active.Points[selected]; double slope = Math.Clamp((p.Y - knot.Y) / dx, -16384, 16384);
                    ApplySelected((c, i) => c.Move(i, c.Points[i].X, c.Points[i].Y, settings.Map, slope));
                }
                else ApplySelected((c, i) => c.Move(i, p.X, p.Y, settings.Map, c.Points[i].Slope));
            }
            previous = p;
        }
        var info = MapInfo.For(settings.Map);
        string value = $"{info.InputValue(p.X):0.###} → {info.OutputValue(p.Y):0.###}";
        if (tooltip.GetToolTip(this) != value) tooltip.SetToolTip(this, value);
        Cursor = PencilTool ? Cursors.Cross : Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = false; }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control && e.KeyCode == Keys.Z) { if (e.Shift) RedoRequested?.Invoke(); else UndoRequested?.Invoke(); e.SuppressKeyPress = true; return; }
        if (e.Control && e.KeyCode == Keys.Y) { RedoRequested?.Invoke(); e.SuppressKeyPress = true; return; }
        if (selected < 0 || selected >= Active.Points.Length || !CanEdit) return;
        if (e.KeyCode == Keys.Delete) { GestureStarted?.Invoke(); DeleteSelected(); e.Handled = true; return; }
        if (e.KeyCode == Keys.Enter) { EditNumeric(); e.Handled = true; return; }
        if (e.KeyCode is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down)) return;
        GestureStarted?.Invoke(); var p = Active.Points[selected]; double step = e.Shift ? .01 : .001;
        ApplySelected((c, i) => c.Move(i, p.X + (e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0),
            p.Y + (e.KeyCode == Keys.Down ? -step : e.KeyCode == Keys.Up ? step : 0), settings.Map, p.Slope));
        e.Handled = true;
    }
    private void DeleteSelected() { ApplySelected((c, i) => c.Delete(i), false); selected = -1; Invalidate(); }
    private void AutomaticTangent()
    {
        if (selected < 0 || selected >= Active.Points.Length || !CanEdit) return;
        GestureStarted?.Invoke(); var p = Active.Points[selected];
        ApplySelected((c, i) => c.Move(i, c.Points[i].X, c.Points[i].Y, settings.Map));
    }
    private void ApplySelected(Func<Curve, int, Curve> operation, bool insertMissing = true)
    {
        if (selected < 0 || selected >= Active.Points.Length) return;
        double x = Active.Points[selected].X;
        var originalActive = Active;
        Curve Edit(Curve curve)
        {
            if (ReferenceEquals(curve, originalActive)) return operation(curve, selected);
            int index = -1;
            for (int i = 0; i < curve.Points.Length; i++) if (Math.Abs(curve.Points[i].X - x) < Curve.MinimumGap / 2) { index = i; break; }
            if (index < 0 && insertMissing) curve = curve.Insert(x, new CurveEvaluator(curve, false).Evaluate(x), out index);
            return index < 0 ? curve : operation(curve, index);
        }
        Apply(Edit);
    }
    private void Apply(Func<Curve, Curve> edit)
    {
        Curve first = EditFirst ? edit(settings.First) : settings.First;
        Curve second = settings.Map == TransferMap.OpponentChannels && EditSecond ? edit(settings.Second) : settings.Second;
        settings = settings with { First = first, Second = second };
        CurvesChanged?.Invoke(first, second); Invalidate();
    }
    private void EditNumeric()
    {
        if (selected < 0 || selected >= Active.Points.Length || !CanEdit) return;
        var info = MapInfo.For(settings.Map); var p = Active.Points[selected];
        using var dialog = new Form { Text = "Edit control point", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new(300, 140), MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, Font = Font };
        var x = new FluentNumberBox { DecimalPlaces = 3, Minimum = (decimal)info.InputMin, Maximum = (decimal)info.InputMax,
            Value = (decimal)info.InputValue(p.X), Left = 100, Top = 16, Width = 170, Enabled = selected > 0 && selected < Active.Points.Length - 1 };
        var y = new FluentNumberBox { DecimalPlaces = 3, Minimum = (decimal)info.OutputMin, Maximum = (decimal)info.OutputMax,
            Value = (decimal)info.OutputValue(p.Y), Left = 100, Top = 52, Width = 170, Enabled = !(settings.Map == TransferMap.ChromaToChroma && selected == 0) };
        var ok = new FluentButton { Text = "OK", Left = 106, Top = 98, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Text = "Cancel", Left = 192, Top = 98, DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([new Label { Text = "Input", Left = 16, Top = 19 }, new Label { Text = "Output", Left = 16, Top = 55 }, x, y, ok, cancel]);
        dialog.AcceptButton = ok; dialog.CancelButton = cancel;
        FluentDesign.Initialize(dialog); FluentDesign.Apply(dialog);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        GestureStarted?.Invoke();
        ApplySelected((c, i) => c.Move(i, ((double)x.Value - info.InputMin) / (info.InputMax - info.InputMin),
            ((double)y.Value - info.OutputMin) / (info.OutputMax - info.OutputMin), settings.Map, p.Slope));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { tooltip.Dispose(); ContextMenuStrip?.Dispose(); }
        base.Dispose(disposing);
    }
}
