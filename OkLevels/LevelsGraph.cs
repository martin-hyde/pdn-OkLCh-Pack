using System.Drawing.Drawing2D;
using OkLevels.Core;

namespace OkLevels;

internal enum LevelHandle { InputBlack, InputWhite, OutputBlack, OutputWhite, Gamma }

// Histograms face the two center ramps, matching the built-in Levels convention.
internal sealed class LevelsGraph : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public LevelsSettings Settings { get; set; } = new();
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Histogram? InputHistogram { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Histogram? OutputHistogram { get; set; }
    public event Action<LevelHandle, double>? HandleChanged;
    private LevelHandle? dragging;
    private readonly ToolTip tips = new();
    public LevelsGraph()
    {
        DoubleBuffered = true; ResizeRedraw = true; TabStop = true;
        AccessibleName = "Levels histograms and draggable endpoints";
        tips.SetToolTip(this, "Drag the white and black triangles to set endpoints. Drag the middle output triangle for gamma. Numeric fields provide keyboard control.");
    }

    private float TopY => 12;
    private float BottomY => Height - 13;
    private float At(double v) => BottomY - (float)v * (BottomY - TopY);
    private float InputX => Width * .43f;
    private float OutputX => Width * .57f;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        float ix = InputX, ox = OutputX;
        DrawHistogram(g, InputHistogram, 0, ix - 94, true);
        DrawHistogram(g, OutputHistogram, ox + 100, Width - ox - 100, false);
        using var gradient = new LinearGradientBrush(new PointF(0, TopY), new PointF(0, BottomY), Color.White, Color.Black);
        g.FillRectangle(gradient, ix, TopY, 14, BottomY - TopY);
        g.FillRectangle(gradient, ox, TopY, 14, BottomY - TopY);
        using var border = new Pen(SystemColors.GrayText);
        g.DrawRectangle(border, ix, TopY, 14, BottomY - TopY);
        g.DrawRectangle(border, ox, TopY, 14, BottomY - TopY);
        DrawHandle(g, ix - 2, At(Settings.InputWhite), true, Color.White);
        DrawHandle(g, ix - 2, At(Settings.InputBlack), true, Color.Black);
        DrawHandle(g, ox + 16, At(Settings.OutputWhite), false, Color.White);
        DrawHandle(g, ox + 16, At(Settings.OutputBlack), false, Color.Black);
        if (!Settings.SplitGamma)
        {
            double middle = Settings.OutputBlack + Math.Pow(.5, 1 / Settings.Gamma) * (Settings.OutputWhite - Settings.OutputBlack);
            DrawHandle(g, ox + 16, At(middle), false, Color.Gray);
        }
    }

    private void DrawHistogram(Graphics g, Histogram? histogram, float x, float width, bool input)
    {
        using var grid = new Pen(Color.FromArgb(45, ForeColor));
        for (int i = 0; i <= 4; i++) g.DrawLine(grid, x, At(i / 4d), x + width, At(i / 4d));
        if (histogram is null || histogram.Weight == 0) return;
        Color[] colors = Settings.Mode == ColorMode.Oklab ? [Color.FromArgb(185, ForeColor)] :
            [Color.FromArgb(125, 244, 100, 100), Color.FromArgb(125, 100, 225, 135), Color.FromArgb(125, 110, 155, 255)];
        int rows = Math.Max(1, (int)(BottomY - TopY));
        var values = new double[colors.Length, rows + 1];
        double maximum = 1;
        for (int c = 0; c < colors.Length; c++)
        {
            for (int i = 0; i < Histogram.BinCount; i++)
            {
                int row = i * rows / Histogram.BinCount;
                values[c, row] += histogram.Channels[c][i];
            }
            for (int y = 0; y <= rows; y++) maximum = Math.Max(maximum, values[c, y]);
        }
        for (int c = 0; c < colors.Length; c++)
        {
            using var pen = new Pen(colors[c]);
            for (int y = 0; y <= rows; y++)
            {
                float length = (float)Math.Sqrt(values[c, y] / maximum) * (width - 2);
                float py = BottomY - y;
                g.DrawLine(pen, input ? x + width - length : x, py, input ? x + width : x + length, py);
            }
        }
    }

    private static void DrawHandle(Graphics g, float x, float y, bool pointsRight, Color fill)
    {
        float back = x + (pointsRight ? -9 : 9);
        PointF[] points = [new(x, y), new(back, y - 6), new(back, y + 6)];
        using var brush = new SolidBrush(fill);
        using var outline = new Pen(SystemColors.GrayText);
        g.FillPolygon(brush, points); g.DrawPolygon(outline, points);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        bool input = e.X < (InputX + OutputX) / 2;
        var handles = input ? new[] { LevelHandle.InputBlack, LevelHandle.InputWhite } :
            Settings.SplitGamma ? new[] { LevelHandle.OutputBlack, LevelHandle.OutputWhite } :
            new[] { LevelHandle.OutputBlack, LevelHandle.OutputWhite, LevelHandle.Gamma };
        double Value(LevelHandle h) => h switch
        {
            LevelHandle.InputBlack => Settings.InputBlack, LevelHandle.InputWhite => Settings.InputWhite,
            LevelHandle.OutputBlack => Settings.OutputBlack, LevelHandle.OutputWhite => Settings.OutputWhite,
            _ => Settings.OutputBlack + Math.Pow(.5, 1 / Settings.Gamma) * (Settings.OutputWhite - Settings.OutputBlack)
        };
        dragging = handles.MinBy(h => Math.Abs(e.Y - At(Value(h))));
        Capture = true; OnMouseMove(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging is not { } handle) return;
        double value = Math.Clamp((BottomY - e.Y) / (BottomY - TopY), 0, 1);
        if (handle == LevelHandle.Gamma)
        {
            if (Settings.OutputBlack == Settings.OutputWhite) return;
            value = Math.Log(.5) / Math.Log(Math.Clamp((value - Settings.OutputBlack) / (Settings.OutputWhite - Settings.OutputBlack), .001, .999));
            value = Math.Clamp(value, .1, 10);
        }
        HandleChanged?.Invoke(handle, value);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = null; Capture = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = null; }
    protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
}
