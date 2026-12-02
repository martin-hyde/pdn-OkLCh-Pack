using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using OkBalance.Core;
using static PerceptualColor.ColorConversion;

namespace OkBalance;

// A reusable a/b vector control. The reference lightness affects only its display.
internal class ColorWheel : Control
{
    private readonly ToolTip tooltip = new();
    private Bitmap? background;
    private double a, b, referenceLightness = .5;
    private bool dragging, hasValue;
    internal event Action<double, double>? ValueChanged;
    internal double A => a;
    internal double B => b;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double ReferenceLightness
    {
        get => referenceLightness;
        set { if (referenceLightness == value) return; referenceLightness = value; ClearBackground(); }
    }

    internal ColorWheel()
    {
        DoubleBuffered = true; ResizeRedraw = true; TabStop = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, true);
        AccessibleRole = AccessibleRole.Slider;
        AccessibleDescription = "Colour offset: left green, right red, up yellow, down blue. Arrow keys adjust; Shift makes larger steps; Home resets.";
        SetValue(0, 0);
    }

    internal RectangleF WheelBounds
    {
        get
        {
            float margin = 12 * DeviceDpi / 96f;
            float size = Math.Max(1, Math.Min(Width, Height) - margin * 2);
            return new((Width - size) / 2, (Height - size) / 2, size, size);
        }
    }

    internal void SetValue(double x, double y)
    {
        var normalized = new BalanceOffset(x, y).Validated();
        if (hasValue && normalized.A == a && normalized.B == b) return;
        a = normalized.A; b = normalized.B; hasValue = true;
        double radius = Math.Sqrt(a * a + b * b) / BalanceOffset.MaxRadius;
        double angle = radius < 1e-12 ? 0 : (Math.Atan2(b, a) * 180 / Math.PI + 360) % 360;
        string text = $"a {a:+0.000;-0.000;0.000}, b {b:+0.000;-0.000;0.000} · {angle:0.0}° · strength {radius:P0}";
        tooltip.SetToolTip(this, text); AccessibleDescription = text + ". Arrow keys adjust; Shift makes larger steps; Home resets.";
        Invalidate();
    }

    private void Change(double x, double y)
    {
        double previousA = a, previousB = b;
        SetValue(x, y);
        if (a == previousA && b == previousB) return;
        ValueChanged?.Invoke(a, b);
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    private void ClearBackground() { background?.Dispose(); background = null; Invalidate(); }
    protected override void OnSizeChanged(EventArgs e) { ClearBackground(); base.OnSizeChanged(e); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { ClearBackground(); base.OnDpiChangedAfterParent(e); }

    private unsafe Bitmap RenderBackground(int size)
    {
        var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var data = result.LockBits(new(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                double nx = (x + .5 - size / 2d) / (size / 2d), ny = (size / 2d - y - .5) / (size / 2d);
                byte* p = (byte*)data.Scan0 + y * data.Stride + x * 4;
                if (nx * nx + ny * ny > 1) { p[0] = p[1] = p[2] = p[3] = 0; continue; }
                var rgb = BalanceKernel.EncodedRgb(new(referenceLightness, nx * BalanceOffset.MaxRadius, ny * BalanceOffset.MaxRadius));
                p[0] = Byte(rgb.Z); p[1] = Byte(rgb.Y); p[2] = Byte(rgb.X); p[3] = 255;
            }
        }
        finally { result.UnlockBits(data); }
        return result;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var r = WheelBounds; var g = e.Graphics; float dpi = DeviceDpi / 96f;
        if (r.Width < 2) return;
        background ??= RenderBackground(Math.Clamp((int)r.Width, 2, 256));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(background, r);
        using var border = new Pen(SystemColors.ControlDark, dpi);
        g.DrawEllipse(border, r);
        float cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
        using var dark = new Pen(Color.FromArgb(110, Color.Black), dpi);
        using var light = new Pen(Color.FromArgb(160, Color.White), dpi) { DashStyle = DashStyle.Dot };
        g.DrawLine(dark, r.Left + 3 * dpi, cy, r.Right - 3 * dpi, cy);
        g.DrawLine(dark, cx, r.Top + 3 * dpi, cx, r.Bottom - 3 * dpi);
        g.DrawLine(light, r.Left + 3 * dpi, cy, r.Right - 3 * dpi, cy);
        g.DrawLine(light, cx, r.Top + 3 * dpi, cx, r.Bottom - 3 * dpi);
        float px = cx + (float)(a / BalanceOffset.MaxRadius) * r.Width / 2;
        float py = cy - (float)(b / BalanceOffset.MaxRadius) * r.Height / 2;
        using var outline = new Pen(Color.Black, 3 * dpi);
        using var marker = new Pen(Color.White, 1.5f * dpi);
        g.DrawEllipse(outline, px - 4 * dpi, py - 4 * dpi, 8 * dpi, 8 * dpi);
        g.DrawEllipse(marker, px - 4 * dpi, py - 4 * dpi, 8 * dpi, 8 * dpi);
        if (Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(Rectangle.Round(r), (int)(5 * dpi), (int)(5 * dpi)));
    }

    private void MovePointer(Point p)
    {
        var r = WheelBounds;
        Change((p.X - r.Left - r.Width / 2) / (r.Width / 2) * BalanceOffset.MaxRadius,
            (r.Top + r.Height / 2 - p.Y) / (r.Height / 2) * BalanceOffset.MaxRadius);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus(); dragging = true; Capture = true; MovePointer(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) MovePointer(e.Location); }
    protected override void OnMouseUp(MouseEventArgs e)
    { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) { dragging = false; Capture = false; } }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; base.OnMouseCaptureChanged(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e); var r = WheelBounds;
        double x = (e.X - r.Left - r.Width / 2) / (r.Width / 2), y = (e.Y - r.Top - r.Height / 2) / (r.Height / 2);
        if (e.Button == MouseButtons.Left && x * x + y * y < .04) Change(0, 0);
    }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = e.Shift ? .005 : .001;
        switch (e.KeyCode)
        {
            case Keys.Left: Change(a - step, b); break; case Keys.Right: Change(a + step, b); break;
            case Keys.Up: Change(a, b + step); break; case Keys.Down: Change(a, b - step); break;
            case Keys.Home: Change(0, 0); break; default: base.OnKeyDown(e); return;
        }
        e.Handled = true; e.SuppressKeyPress = true;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing)
    { if (disposing) { background?.Dispose(); tooltip.Dispose(); } base.Dispose(disposing); }
}
