using PerceptualColor.Controls;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace OkBalance;

// Draw the background, track, and thumb in one buffered paint. Native TrackBar
// background erasure can show a white rectangle in paint.net's dark dialog.
internal class BalanceSlider : Control
{
    private readonly int minimum, maximum, neutral;
    private int value;
    internal BalanceSlider(int minimum, int maximum, int neutral = 0)
    {
        if (maximum <= minimum || neutral < minimum || neutral > maximum) throw new ArgumentOutOfRangeException(nameof(maximum));
        this.minimum = minimum; this.maximum = maximum; this.neutral = neutral; value = neutral;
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
            if (this.value == next) return;
            this.value = next; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    internal event EventHandler? ValueChanged;
    private float DpiScale => DeviceDpi / 96f;
    private int Edge => Math.Max(1, (int)Math.Round(10 * DpiScale));
    private int Travel => Math.Max(1, Width - 2 * Edge - 1);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width <= Edge * 2 || Height < 3) return;
        int cy = Height / 2, thickness = Math.Max(2, (int)Math.Round(3 * DpiScale));
        var track = new Rectangle(Edge, cy - thickness / 2, Travel + 1, thickness);
        if (minimum < 0)
        {
            using var gradient = new LinearGradientBrush(track, Color.FromArgb(35, 35, 35), Color.FromArgb(235, 235, 235), LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(gradient, track);
        }
        else
        {
            using var rail = new SolidBrush(SystemColors.ControlDark);
            e.Graphics.FillRectangle(rail, track);
        }
        int cx = Edge + (int)Math.Round((value - minimum) / (double)(maximum - minimum) * Travel);
        FluentDesign.DrawThumb(this, e.Graphics, cx, cy);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, new(0, 0, Width - 1, Height - 1));
    }

    private void DragTo(int x) => Value = minimum + (int)Math.Round(Math.Clamp((x - Edge) / (double)Travel, 0, 1) * (maximum - minimum));
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return;
        Focus(); Capture = true; DragTo(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture) DragTo(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value = KeyboardValue.Step(Value, minimum, maximum, -1); break; case Keys.Right: case Keys.Up: Value = KeyboardValue.Step(Value, minimum, maximum, 1); break;
            case Keys.PageDown: Value = KeyboardValue.Step(Value, minimum, maximum, -10); break; case Keys.PageUp: Value = KeyboardValue.Step(Value, minimum, maximum, 10); break;
            case Keys.Home: Value = minimum; break; case Keys.End: Value = maximum; break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new SliderAccessibility(this);
    private sealed class SliderAccessibility(BalanceSlider slider) : ControlAccessibleObject(slider)
    {
        public override string? Value
        {
            get => slider.Value.ToString(CultureInfo.CurrentCulture);
            set { if (int.TryParse(value, out int number)) slider.Value = number; }
        }
        public override string? DefaultAction => "Reset";
        public override void DoDefaultAction() => slider.Value = slider.neutral;
    }
}
