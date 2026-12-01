using System.ComponentModel;
using System.Globalization;
using PerceptualColor;

namespace ChromaHue;

// A narrow color track and pointed thumb matching paint.net's adjustment dialog.
// Numeric inputs remain the precise, keyboard-friendly alternative.
internal sealed class AdjustmentSlider : Control
{
    private readonly int minimum, maximum, neutral, kind;
    private int value;
    private Bitmap? ramp;
    public AdjustmentSlider(int minimum, int maximum, int neutral, int kind)
    {
        this.minimum = minimum; this.maximum = maximum; this.neutral = neutral; this.kind = kind; value = neutral;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; AccessibleRole = AccessibleRole.Slider;
    }
    public int Minimum => minimum;
    public int Maximum => maximum;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => value;
        set
        {
            int next = Math.Clamp(value, minimum, maximum);
            if (Value == next) return;
            this.value = next; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    public event EventHandler? ValueChanged;

    private int Neutral => neutral;
    private float DpiScale => DeviceDpi / 96f;
    private int Edge => (int)Math.Round(6 * DpiScale);
    private int Travel => Math.Max(1, Width - 2 * Edge - 1);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 3 || Height < 3) return;
        if (ramp is null || ramp.Width != Travel + 1)
        {
            ramp?.Dispose(); ramp = new Bitmap(Travel + 1, 1);
            for (int x = 0; x <= Travel; x++) ramp.SetPixel(x, 0, RampColor(x / (double)Travel));
        }
        int cy = Height / 2, thickness = Math.Max(3, (int)Math.Round(4 * DpiScale));
        var drawingState = e.Graphics.Save();
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        e.Graphics.DrawImage(ramp, new Rectangle(Edge, cy - thickness / 2, Travel + 1, thickness), 0, 0, ramp.Width, 1, GraphicsUnit.Pixel);
        e.Graphics.Restore(drawingState);
        int cx = Edge + (int)Math.Round((Value - minimum) / (double)(maximum - minimum) * Travel);
        int half = (int)Math.Round(5 * DpiScale), top = cy - (int)Math.Round(8 * DpiScale), bottom = cy + (int)Math.Round(8 * DpiScale);
        Point[] thumb = [new(cx - half, top), new(cx + half, top), new(cx + half, bottom - half), new(cx, bottom), new(cx - half, bottom - half)];
        using var brush = new SolidBrush(Enabled ? SystemColors.Highlight : SystemColors.GrayText);
        e.Graphics.FillPolygon(brush, thumb);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1));
    }

    private Color RampColor(double position)
    {
        if (kind == 3)
        {
            int gray = ColorConversion.Byte(position); return Color.FromArgb(gray, gray, gray);
        }
        double hue = (position * 360 + 180) * Math.PI / 180;
        double chroma = kind == 0 ? .18 : kind == 1 ? .18 * position : .12 * (position * position + position) / 2;
        double ca = Math.Cos(hue), cb = Math.Sin(hue);
        chroma = Math.Min(chroma, ColorConversion.MaxChroma(.72, ca, cb));
        var rgb = ColorConversion.ToRgb(.72, chroma * ca, chroma * cb);
        return Color.FromArgb(ColorConversion.Byte(ColorConversion.Encode(rgb.X)), ColorConversion.Byte(ColorConversion.Encode(rgb.Y)), ColorConversion.Byte(ColorConversion.Encode(rgb.Z)));
    }
    private void DragTo(int x) => Value = minimum + (int)Math.Round(Math.Clamp((x - Edge) / (double)Travel, 0, 1) * (maximum - minimum));
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus(); Capture = true; DragTo(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture) DragTo(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value--; break;
            case Keys.Right: case Keys.Up: Value++; break;
            case Keys.PageDown: Value -= 10; break;
            case Keys.PageUp: Value += 10; break;
            case Keys.Home: Value = minimum; break;
            case Keys.End: Value = maximum; break;
            default: return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new SliderAccessibility(this);
    private sealed class SliderAccessibility(AdjustmentSlider slider) : ControlAccessibleObject(slider)
    {
        public override string? Value
        {
            get => slider.Value.ToString(CultureInfo.CurrentCulture);
            set { if (int.TryParse(value, out int number)) slider.Value = number; }
        }
        public override string? DefaultAction => "Reset";
        public override void DoDefaultAction() => slider.Value = slider.Neutral;
    }
    protected override void Dispose(bool disposing) { if (disposing) ramp?.Dispose(); base.Dispose(disposing); }
}
