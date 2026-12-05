using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace PerceptualColor.Controls;

// Angle selects hue. Each radius spans the in-gamut chroma at that hue.
internal sealed class TargetColorWheel : Control
{
    private const int HueSamples = 720;
    private readonly double[] limits = new double[HueSamples];
    private Bitmap? disk;
    private double cachedLightness = -1;
    private double lightness = 1, hue, radius;

    internal event Action<int>? ColorChanged;
    internal double Lightness => lightness;
    private bool IsEndpoint => lightness <= 0 || lightness >= 1;
    internal double Hue => (hue * 180 / Math.PI + 360) % 360;
    internal double Chroma => radius * MaxChroma(lightness, Math.Cos(hue), Math.Sin(hue));

    internal TargetColorWheel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = "Oklch target color wheel";
        AccessibleDescription = "Angle selects hue and distance from the center selects chroma. Arrow keys move the marker. Home selects neutral.";
    }

    internal void SetRgb(int rgb)
    {
        var lab = ColorMatchShader.TargetLab(ColorMatchShader.DecodeRgb(rgb));
        lightness = Math.Clamp(lab.X, 0, 1);
        hue = Math.Atan2(lab.Z, lab.Y);
        double limit = MaxChroma(lightness, Math.Cos(hue), Math.Sin(hue));
        radius = limit > 0 ? Math.Clamp(Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z) / limit, 0, 1) : 0;
        Invalidate();
    }

    internal void SetLightness(double value)
    {
        if (value == lightness) return;
        lightness = value;
        Publish();
    }

    internal void SetLch(double chroma, double hueDegrees)
    {
        hue = hueDegrees % 360 * Math.PI / 180;
        double limit = MaxChroma(lightness, Math.Cos(hue), Math.Sin(hue));
        radius = limit > 0 ? Math.Clamp(chroma / limit, 0, 1) : 0;
        Publish();
    }

    private void Publish()
    {
        double a = Math.Cos(hue), b = Math.Sin(hue);
        double c = radius * MaxChroma(lightness, a, b);
        var rgb = ToRgb(lightness, c * a, c * b);
        ColorChanged?.Invoke((Byte(Encode(rgb.X)) << 16) | (Byte(Encode(rgb.Y)) << 8) | Byte(Encode(rgb.Z)));
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    private RectangleF WheelBounds
    {
        get
        {
            float size = Math.Max(1, Math.Min(Width, Height) - 20 * DeviceDpi / 96f);
            return new((Width - size) / 2, (Height - size) / 2, size, size);
        }
    }

    private unsafe Bitmap RenderDisk(int size, double l)
    {
        if (cachedLightness != l)
        {
            for (int i = 0; i < HueSamples; i++)
            {
                double angle = i * Math.Tau / HueSamples;
                limits[i] = MaxChroma(l, Math.Cos(angle), Math.Sin(angle));
            }
        }

        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double a = (2 * x + 1d) / size - 1;
                double b = 1 - (2 * y + 1d) / size;
                byte* pixel = (byte*)data.Scan0 + y * data.Stride + x * 4;
                if (a * a + b * b > 1)
                {
                    pixel[0] = pixel[1] = pixel[2] = pixel[3] = 0;
                    continue;
                }

                double angle = Math.Atan2(b, a);
                double sample = (angle < 0 ? angle + Math.Tau : angle) * HueSamples / Math.Tau;
                int index = (int)sample;
                double first = limits[index % HueSamples], second = limits[(index + 1) % HueSamples];
                double limit = first + (second - first) * (sample - index);
                var rgb = ToRgb(l, a * limit, b * limit);
                pixel[0] = Byte(Encode(rgb.Z));
                pixel[1] = Byte(Encode(rgb.Y));
                pixel[2] = Byte(Encode(rgb.X));
                pixel[3] = 255;
            }
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var bounds = WheelBounds;
        float dpi = DeviceDpi / 96f;
        int size = Math.Clamp((int)bounds.Width, 2, 256);
        if (disk?.Width != size || cachedLightness != lightness)
        {
            var next = RenderDisk(size, lightness);
            disk?.Dispose();
            disk = next;
            cachedLightness = lightness;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(disk, bounds);
        using var border = new Pen(SystemColors.ControlDark, dpi);
        g.DrawEllipse(border, bounds);
        if (!IsEndpoint)
        {
            float x = bounds.Left + bounds.Width / 2 * (1 + (float)(radius * Math.Cos(hue)));
            float y = bounds.Top + bounds.Height / 2 * (1 - (float)(radius * Math.Sin(hue)));
            var marker = new RectangleF(x - 5 * dpi, y - 5 * dpi, 10 * dpi, 10 * dpi);
            using var outline = new Pen(Color.Black, 3 * dpi);
            using var ring = new Pen(Color.White, 1.5f * dpi);
            g.DrawEllipse(outline, marker);
            g.DrawEllipse(ring, marker);
        }
        if (Focused)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(Rectangle.Round(bounds), (int)(6 * dpi), (int)(6 * dpi)));
    }

    private void Choose(double x, double y)
    {
        if (IsEndpoint) return;
        radius = Math.Min(1, Math.Sqrt(x * x + y * y));
        if (radius > 0) hue = Math.Atan2(y, x);
        Publish();
    }

    private void Choose(Point point)
    {
        var bounds = WheelBounds;
        Choose(2 * (point.X - bounds.Left) / bounds.Width - 1, 1 - 2 * (point.Y - bounds.Top) / bounds.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        Choose(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) Choose(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Capture = false;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double x = IsEndpoint ? 0 : radius * Math.Cos(hue);
        double y = IsEndpoint ? 0 : radius * Math.Sin(hue);
        double step = e.Shift ? .1 : .02;
        switch (e.KeyCode)
        {
            case Keys.Left: Choose(x - step, y); break;
            case Keys.Right: Choose(x + step, y); break;
            case Keys.Up: Choose(x, y + step); break;
            case Keys.Down: Choose(x, y - step); break;
            case Keys.Home: Choose(0, 0); break;
            default: base.OnKeyDown(e); return;
        }
        e.SuppressKeyPress = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) disk?.Dispose();
        base.Dispose(disposing);
    }
}
