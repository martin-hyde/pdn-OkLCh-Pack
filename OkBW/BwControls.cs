using System.Drawing.Drawing2D;
using OkBW.Core;
using PerceptualColor;

namespace OkBW;

internal static class BwSamples
{
    private static readonly Color[] colors = Enumerable.Range(0, 8).Select(i =>
    {
        double angle = HueAnchors.Angle(i) * Math.PI / 180;
        var rgb = ColorConversion.ToRgb(.65, .085 * Math.Cos(angle), .085 * Math.Sin(angle));
        return Color.FromArgb(ColorConversion.Byte(ColorConversion.Encode(rgb.X)), ColorConversion.Byte(ColorConversion.Encode(rgb.Y)), ColorConversion.Byte(ColorConversion.Encode(rgb.Z)));
    }).ToArray();
    internal static Color ColorAt(int index) => colors[index];
}

// Representative source hues and their actual output under the current settings.
internal sealed class BwColorStrip : Control
{
    private readonly bool monochrome;
    private readonly Color[] colors = Enumerable.Range(0, 8).Select(BwSamples.ColorAt).ToArray();
    internal BwColorStrip(bool monochrome)
    {
        this.monochrome = monochrome; TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    internal void SetSettings(BwSettings settings)
    {
        if (!monochrome) return;
        var kernel = new BwKernel(settings); Span<byte> pixel = stackalloc byte[4]; bool changed = false;
        for (int i = 0; i < 8; i++)
        {
            Color source = BwSamples.ColorAt(i); pixel[0] = source.B; pixel[1] = source.G; pixel[2] = source.R; pixel[3] = 255;
            kernel.TransformPixel(pixel, pixel); var color = Color.FromArgb(pixel[2], pixel[1], pixel[0]);
            if (colors[i] != color) { colors[i] = color; changed = true; }
        }
        if (changed) Invalidate();
    }
    internal Color ColorAt(int index) => colors[index];
    protected override void OnPaint(PaintEventArgs e)
    {
        for (int i = 0; i < 8; i++)
        {
            int left = i*Width/8, right = (i+1)*Width/8;
            using var brush = new SolidBrush(colors[i]); e.Graphics.FillRectangle(brush, left, 0, right-left, Height);
        }
    }
}

internal sealed class HueDot : Control
{
    private readonly int index;
    internal HueDot(int index)
    {
        this.index = index; TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(BwSamples.ColorAt(index));
        float diameter = Math.Min(Width, Height)-2; e.Graphics.FillEllipse(brush, (Width-diameter)/2, (Height-diameter)/2, diameter, diameter);
    }
}
