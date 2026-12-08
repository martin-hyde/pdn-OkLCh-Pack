using System.Drawing.Drawing2D;

namespace PerceptualColor.Controls;

// Keep theming local to our dialogs: paint.net owns the application's color mode.
internal static class FluentDesign
{
    internal static void Initialize(Form dialog)
    {
        dialog.VisualStylesMode = VisualStylesMode.Net11;
        dialog.Font = new Font("Segoe UI Variable Text", 10f);
    }

    internal static void Apply(Form dialog)
    {
        dialog.SuspendLayout();
        foreach (Control control in Descendants(dialog))
        {
            if (control is Button button)
            {
                // Compact icon buttons retain their column width.
                button.MinimumSize = new(0, button.Width <= 34 ? 26 : 30);
                button.UseVisualStyleBackColor = true;
                if (button == dialog.AcceptButton || button == dialog.CancelButton)
                {
                    button.AutoSize = true;
                    button.AutoSizeMode = AutoSizeMode.GrowOnly;
                }
            }
            else if (control is ComboBox combo)
            {
                // paint.net themes the native edit/list surfaces itself. The
                // process-wide WinForms color mode need not match its theme.
                combo.VisualStylesMode = VisualStylesMode.Classic;
                combo.FlatStyle = FlatStyle.Standard;
            }
            else if (control is FluentNumberBox number)
                number.SizeToRange();
        }
        // All dialog dimensions are authored at 96 DPI. Establish the baseline
        // after the layout tree exists so WinForms scales the form and its
        // table rows/columns together, including on a high-DPI first launch.
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.AutoScaleDimensions = new SizeF(96, 96);
        dialog.ResumeLayout(true);
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    internal static void DrawThumb(Control control, Graphics graphics, int x, int y)
    {
        float scale = control.DeviceDpi / 96f;
        float radius = 8 * scale;
        var previous = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        bool dark = control.BackColor.GetBrightness() < .5f;
        using var surface = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window :
            dark ? Color.FromArgb(65, 65, 65) : Color.White);
        using var border = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText :
            Color.FromArgb(dark ? 110 : 170, dark ? 110 : 170, dark ? 110 : 170), scale);
        var bounds = new RectangleF(x - radius, y - radius, radius * 2, radius * 2);
        graphics.FillEllipse(surface, bounds);
        graphics.DrawEllipse(border, bounds);
        float dot = (control.Capture ? 6 : control.Focused ? 5 : 4) * scale;
        using var accent = new SolidBrush(control.Enabled ? SystemColors.Highlight : SystemColors.GrayText);
        graphics.FillEllipse(accent, x - dot, y - dot, dot * 2, dot * 2);
        graphics.SmoothingMode = previous;
    }
}

internal static class KeyboardValue
{
    // Wrap only a step starting at an endpoint. A step reaching an endpoint lands
    // there first, so every endpoint remains reachable with Page Up/Down as well.
    internal static int Step(int value, int minimum, int maximum, int delta) =>
        value <= minimum && delta < 0 ? maximum : value >= maximum && delta > 0 ? minimum :
        (int)Math.Clamp((long)value + delta, minimum, maximum);

    internal static decimal Step(decimal value, decimal minimum, decimal maximum, decimal delta) =>
        value <= minimum && delta < 0 ? maximum : value >= maximum && delta > 0 ? minimum :
        Math.Clamp(value + delta, minimum, maximum);
}

// NumericUpDown routes arrows from its edit child to UpButton/DownButton. Handle
// keyboard messages here so spinner clicks, mouse wheels and typed values retain
// the host's normal clamping behavior.
internal class FluentNumberBox : NumericUpDown
{
    public FluentNumberBox() => VisualStylesMode = VisualStylesMode.Classic;

    internal void SizeToRange()
    {
        string format = "F" + DecimalPlaces;
        int textWidth = Math.Max(TextRenderer.MeasureText(Minimum.ToString(format), Font).Width,
            TextRenderer.MeasureText(Maximum.ToString(format), Font).Width);
        // Apply runs before the layout's 96-DPI bounds are scaled.
        int logicalTextWidth = (int)Math.Ceiling(textWidth * 96d / DeviceDpi);
        Width = Math.Max(60, logicalTextWidth + 22);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Up or Keys.Down)
        {
            ValidateEditText();
            // Linked graph limits can contain more precision than the editor
            // displays. Compare the visible endpoints to avoid sticking one
            // floating-point rounding error short of a boundary.
            decimal shown = decimal.Round(Value, DecimalPlaces);
            Value = keyData == Keys.Up && shown >= decimal.Round(Maximum, DecimalPlaces) ? Minimum :
                keyData == Keys.Down && shown <= decimal.Round(Minimum, DecimalPlaces) ? Maximum :
                KeyboardValue.Step(Value, Minimum, Maximum, keyData == Keys.Up ? Increment : -Increment);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

internal class FluentButton : Button
{
    private bool hovered, pressed;
    public FluentButton() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
        ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        // A plugin cannot change Application.ColorMode: it belongs to the host.
        // Paint the Fluent surface from the dialog's actual colors instead.
        Color background = Parent?.BackColor ?? BackColor;
        e.Graphics.Clear(background);
        bool dark = background.GetBrightness() < .5f;
        bool accent = Enabled && FindForm()?.AcceptButton == this;
        bool quiet = FlatStyle == FlatStyle.Flat && FlatAppearance.BorderSize == 0;
        Color fill = accent ? SystemColors.Highlight : quiet && !hovered ? background :
            SystemInformation.HighContrast ? SystemColors.Control : dark ? Color.FromArgb(55, 55, 55) : Color.White;
        if (hovered || pressed) fill = ControlPaint.Light(fill, pressed ? .03f : .08f);
        Color ink = !Enabled ? SystemColors.GrayText : accent ? SystemColors.HighlightText :
            SystemInformation.HighContrast ? SystemColors.ControlText : dark ? Color.WhiteSmoke : Color.FromArgb(30, 30, 30);
        float scale = DeviceDpi / 96f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        float diameter = 8 * scale;
        var bounds = new RectangleF(.5f * scale, .5f * scale, Width - scale - 1, Height - scale - 1);
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure();
        using var brush = new SolidBrush(fill); e.Graphics.FillPath(brush, path);
        if (!quiet && !accent)
        {
            using var pen = new Pen(SystemInformation.HighContrast ? SystemColors.ControlText :
                dark ? Color.FromArgb(90, 90, 90) : Color.FromArgb(195, 195, 195), scale);
            e.Graphics.DrawPath(pen, path);
        }
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            (TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.TopLeft or ContentAlignment.BottomLeft ?
                TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
        if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink, flags);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -(int)(3 * scale), -(int)(3 * scale)), ink, fill);
    }
}
