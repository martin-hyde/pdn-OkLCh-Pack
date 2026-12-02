using System.Drawing.Drawing2D;
using PerceptualColor.Controls;
using OkBalance.Core;

namespace OkBalance;

internal class WeightGraph : Control
{
    private BalanceSettings settings = new();
    private readonly NumericUpDown shadowBoundary = Number(10, 80, "Shadows / midtones boundary");
    private readonly NumericUpDown highlightBoundary = Number(20, 90, "Midtones / highlights boundary");
    private readonly ToolTip tips = new();
    private bool syncing;
    private int selected, dragging = -1;
    private float dragOffset;
    private int previousPointerX;
    private double originalShadow, originalHighlight;
    internal event Action<double, double>? BoundariesChanged;

    internal WeightGraph()
    {
        DoubleBuffered = true; ResizeRedraw = true; TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        AccessibleName = "Tonal weights from input lightness";
        AccessibleDescription = "Drag either intersection horizontally to move its boundary. Left and right arrows adjust the selected boundary; up and down select a boundary. Numeric fields below the points provide exact entry.";
        shadowBoundary.TabIndex = 0; highlightBoundary.TabIndex = 1;
        Controls.AddRange([shadowBoundary, highlightBoundary]);
        shadowBoundary.ValueChanged += (_, _) => { if (!syncing) ChangeBoundary(0, (double)shadowBoundary.Value / 100); };
        highlightBoundary.ValueChanged += (_, _) => { if (!syncing) ChangeBoundary(1, (double)highlightBoundary.Value / 100); };
        tips.SetToolTip(this, "Drag an intersection to move the boundary. Arrow keys adjust; Shift makes larger steps. Escape cancels a drag.");
        tips.SetToolTip(shadowBoundary, "Shadows / midtones boundary in input lightness. Stops ten units before the highlight boundary.");
        tips.SetToolTip(highlightBoundary, "Midtones / highlights boundary in input lightness. Stops ten units after the shadow boundary.");
        SyncEditors();
    }

    private static NumericUpDown Number(decimal minimum, decimal maximum, string name) => new FluentNumberBox()
    {
        Minimum = minimum, Maximum = maximum, DecimalPlaces = 1, Increment = .1m,
        Width = 56, TextAlign = HorizontalAlignment.Right, AccessibleName = name, Margin = new(0)
    };
    private float DpiScale => DeviceDpi / 96f;
    internal RectangleF Plot => new(24 * DpiScale, 8 * DpiScale,
        Math.Max(1, Width - 60 * DpiScale), Math.Max(1, Height - 70 * DpiScale));
    internal PointF BoundaryPoint(int index)
    {
        var plot = Plot;
        return new(plot.Left + (float)(index == 0 ? settings.ShadowBoundary : settings.HighlightBoundary) * plot.Width, plot.Top + plot.Height / 2);
    }

    internal void SetState(BalanceSettings value)
    {
        bool changed = settings.ShadowBoundary != value.ShadowBoundary || settings.HighlightBoundary != value.HighlightBoundary || settings.Overlap != value.Overlap;
        settings = value;
        SyncEditors();
        if (changed) Invalidate();
    }
    private void SyncEditors()
    {
        syncing = true;
        try
        {
            shadowBoundary.Maximum = Math.Max(shadowBoundary.Maximum, (decimal)settings.ShadowBoundary * 100);
            highlightBoundary.Minimum = Math.Min(highlightBoundary.Minimum, (decimal)settings.HighlightBoundary * 100);
            NumericValue.Set(shadowBoundary, settings.ShadowBoundary * 100);
            NumericValue.Set(highlightBoundary, settings.HighlightBoundary * 100);
            shadowBoundary.Maximum = highlightBoundary.Value - 10;
            highlightBoundary.Minimum = shadowBoundary.Value + 10;
            PositionEditors();
        }
        finally { syncing = false; }
    }
    private void PositionEditors()
    {
        if (shadowBoundary is null || highlightBoundary is null) return;
        int width = Math.Max(1, (int)Math.Round(64 * DpiScale)), gap = (int)Math.Ceiling(4 * DpiScale);
        int top = (int)Math.Round(Plot.Bottom + 32 * DpiScale), available = Math.Max(0, ClientSize.Width - width);
        int first = Math.Clamp((int)Math.Round(BoundaryPoint(0).X - width / 2f), 0, available);
        int second = Math.Clamp((int)Math.Round(BoundaryPoint(1).X - width / 2f), 0, available);
        // Keep both fields usable in a narrow layout while preserving their
        // centered positions whenever the graph has enough room.
        if (second < first + width + gap)
        {
            int middle = (first + second + width) / 2;
            first = Math.Max(0, middle - width - (gap + 1) / 2);
            second = Math.Min(available, first + width + gap);
            first = Math.Max(0, second - width - gap);
        }
        Place(shadowBoundary, first); Place(highlightBoundary, second);
        void Place(NumericUpDown editor, int left)
        {
            var bounds = new Rectangle(left, top, width, editor.PreferredHeight);
            if (editor.Bounds != bounds) editor.Bounds = bounds;
        }
    }
    private void ChangeBoundary(int index, double value)
    {
        double p = settings.ShadowBoundary, q = settings.HighlightBoundary;
        if (index == 0) p = Math.Clamp(value, .1, q - .1);
        else q = Math.Clamp(value, p + .1, .9);
        bool changed = p != settings.ShadowBoundary || q != settings.HighlightBoundary;
        SetState(settings with { ShadowBoundary = p, HighlightBoundary = q });
        if (changed) BoundariesChanged?.Invoke(p, q);
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); PositionEditors(); }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); PositionEditors(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PositionEditors(); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); PositionEditors(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); float dpi = DpiScale; var g = e.Graphics; var plot = Plot;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var grid = new Pen(SystemColors.ControlDark, dpi);
        g.DrawRectangle(grid, plot.X, plot.Y, plot.Width, plot.Height);
        using var text = new SolidBrush(ForeColor);
        g.DrawString("1", Font, text, 4 * dpi, plot.Top - 4 * dpi);
        g.DrawString("0", Font, text, 4 * dpi, plot.Bottom - 10 * dpi);
        foreach (int label in new[] { 0, 50, 100 })
        {
            string caption = label.ToString(); float width = g.MeasureString(caption, Font).Width;
            g.DrawString(caption, Font, text, plot.Left + plot.Width * label / 100 - width / 2, plot.Bottom + 3 * dpi);
        }
        g.DrawString("L", Font, text, plot.Right + 17 * dpi, plot.Bottom + 3 * dpi);
        var kernel = new BalanceKernel(settings);
        Color[] colors = [Color.FromArgb(65, 126, 220), Color.FromArgb(45, 163, 111), Color.FromArgb(208, 136, 40)];
        for (int range = 0; range < 3; range++)
        {
            var points = new PointF[257];
            for (int i = 0; i < points.Length; i++)
            {
                var w = kernel.Weights(i / 256d); double value = range == 0 ? w.X : range == 1 ? w.Y : w.Z;
                points[i] = new(plot.Left + plot.Width * i / 256, plot.Bottom - (float)value * plot.Height);
            }
            using var pen = new Pen(colors[range], 2 * dpi); g.DrawLines(pen, points);
        }
        using var guide = new Pen(Color.FromArgb(150, ForeColor), dpi) { DashStyle = DashStyle.Dot };
        using var outline = new Pen(Color.FromArgb(45, 45, 45), dpi);
        using var focus = new Pen(SystemColors.Highlight, 2 * dpi);
        for (int i = 0; i < 2; i++)
        {
            var point = BoundaryPoint(i); var editor = i == 0 ? shadowBoundary : highlightBoundary;
            g.DrawLine(guide, point.X, point.Y + 4 * dpi, editor.Left + editor.Width / 2f, editor.Top - 3 * dpi);
            var marker = new RectangleF(point.X - 4 * dpi, point.Y - 4 * dpi, 8 * dpi, 8 * dpi);
            g.FillEllipse(Brushes.White, marker); g.DrawEllipse(outline, marker);
            if ((Focused || dragging >= 0) && selected == i)
                g.DrawEllipse(focus, RectangleF.Inflate(marker, 3 * dpi, 3 * dpi));
        }
    }

    private int HitTest(Point location)
    {
        float radius = 10 * DpiScale;
        for (int i = 0; i < 2; i++)
        {
            var p = BoundaryPoint(i); float x = location.X - p.X, y = location.Y - p.Y;
            if (x * x + y * y <= radius * radius) return i;
        }
        return -1;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int index = HitTest(e.Location); if (index < 0) return;
        Focus(); selected = dragging = index;
        originalShadow = settings.ShadowBoundary; originalHighlight = settings.HighlightBoundary;
        dragOffset = e.X - BoundaryPoint(index).X; previousPointerX = e.X;
        Capture = true; Cursor = Cursors.SizeWE; Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging < 0) { Cursor = HitTest(e.Location) < 0 ? Cursors.Default : Cursors.SizeWE; return; }
        if (previousPointerX == e.X) return;
        previousPointerX = e.X;
        double value = (e.X - dragOffset - Plot.Left) / Plot.Width;
        ChangeBoundary(dragging, Math.Round(value * 1000, MidpointRounding.AwayFromZero) / 1000);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragging < 0) return;
        if (previousPointerX != e.X) OnMouseMove(e);
        dragging = -1; Capture = false; Cursor = HitTest(e.Location) < 0 ? Cursors.Default : Cursors.SizeWE; Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { if (!Capture) { dragging = -1; Cursor = Cursors.Default; Invalidate(); } base.OnMouseCaptureChanged(e); }
    protected override void OnMouseLeave(EventArgs e) { if (dragging < 0) Cursor = Cursors.Default; base.OnMouseLeave(e); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End ||
        ((keyData & Keys.KeyCode) == Keys.Escape && dragging >= 0) || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double value = selected == 0 ? settings.ShadowBoundary : settings.HighlightBoundary, step = e.Shift ? .01 : .001;
        switch (e.KeyCode)
        {
            case Keys.Left: ChangeBoundary(selected, value - step); break;
            case Keys.Right: ChangeBoundary(selected, value + step); break;
            case Keys.Up: selected = 0; Invalidate(); break;
            case Keys.Down: selected = 1; Invalidate(); break;
            case Keys.Home: ChangeBoundary(selected, selected == 0 ? .1 : settings.ShadowBoundary + .1); break;
            case Keys.End: ChangeBoundary(selected, selected == 0 ? settings.HighlightBoundary - .1 : .9); break;
            case Keys.Escape when dragging >= 0:
                bool changed = settings.ShadowBoundary != originalShadow || settings.HighlightBoundary != originalHighlight;
                SetState(settings with { ShadowBoundary = originalShadow, HighlightBoundary = originalHighlight });
                dragging = -1; Capture = false;
                if (changed) BoundariesChanged?.Invoke(originalShadow, originalHighlight);
                break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
}
