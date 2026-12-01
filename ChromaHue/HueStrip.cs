using System.ComponentModel;
using ChromaHue.Core;
using PerceptualColor;

namespace ChromaHue;

internal sealed class HueStrip : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ChromaSettings Settings { get; set; } = new();

    public HueStrip()
    {
        DoubleBuffered = true; ResizeRedraw = true; TabStop = false;
        Height = 23; MinimumSize = new(240, 23); Dock = DockStyle.Fill;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 3 || Height < 3) return;
        var kernel = new ChromaKernel(Settings);
        for (int x = 1; x < Width - 1; x++)
        {
            double hue = (x - 1d) / Math.Max(1, Width - 3) * 2 * Math.PI;
            var rgb = ColorConversion.ToRgb(.7, .1 * Math.Cos(hue), .1 * Math.Sin(hue));
            rgb = kernel.Transform(ColorConversion.Encode(rgb.X), ColorConversion.Encode(rgb.Y), ColorConversion.Encode(rgb.Z), out _);
            using var pen = new Pen(Color.FromArgb(ColorConversion.Byte(rgb.X), ColorConversion.Byte(rgb.Y), ColorConversion.Byte(rgb.Z)));
            e.Graphics.DrawLine(pen, x, 1, x, Height - 2);
        }
        using var border = new Pen(SystemColors.ControlDark);
        e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }
}
