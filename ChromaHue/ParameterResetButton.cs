using PerceptualColor.Controls;
namespace ChromaHue;

internal sealed class ParameterResetButton : FluentButton
{
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        float scale = DeviceDpi / 96f, x = ClientSize.Width / 2f, y = ClientSize.Height / 2f;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(SystemColors.Highlight, 1.8f * scale);
        e.Graphics.DrawArc(pen, x - 4 * scale, y - 4 * scale, 8 * scale, 8 * scale, -90, 285);
        using var brush = new SolidBrush(SystemColors.Highlight);
        e.Graphics.FillPolygon(brush, [new PointF(x - 6 * scale, y - 3 * scale),
            new PointF(x - 1 * scale, y - 3 * scale), new PointF(x - 5 * scale, y + 2 * scale)]);
    }
}
