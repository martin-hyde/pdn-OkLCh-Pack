using System.Runtime.InteropServices;

namespace PerceptualColor.Controls;

// Linked into the host harnesses, never into the distributed effects.
internal static class FluentUiChecks
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] state);

    internal static void Key(Control control, Keys key)
    {
        control.Focus();
        var savedState = new byte[256];
        if (!GetKeyboardState(savedState)) throw new InvalidOperationException("Cannot read the test thread's keyboard state.");
        var simulatedState = (byte[])savedState.Clone();
        // PreProcessMessage reads thread-local modifier state. A key held by
        // the test operator must not turn a synthetic Down into Ctrl+Down.
        foreach (int modifier in new[] { 0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 }) simulatedState[modifier] = 0;
        if ((key & Keys.Shift) != 0) simulatedState[0x10] = 0x80;
        if ((key & Keys.Control) != 0) simulatedState[0x11] = 0x80;
        if ((key & Keys.Alt) != 0) simulatedState[0x12] = 0x80;
        if (!SetKeyboardState(simulatedState)) throw new InvalidOperationException("Cannot set the test thread's keyboard state.");
        try
        {
            var message = Message.Create(control.Handle, 0x100, (nint)(key & Keys.KeyCode), 0);
            // Match message-loop preprocessing for the actual numeric edit child.
            if (!control.PreProcessMessage(ref message)) SendMessage(control.Handle, 0x100, (nint)(key & Keys.KeyCode), 0);
        }
        finally { SetKeyboardState(savedState); }
        Application.DoEvents();
    }

    internal static void CheckDialog(Form dialog)
    {
        Require(dialog.VisualStylesMode == VisualStylesMode.Net11, "Dialog did not opt into Fluent controls.");
        foreach (var numeric in Descendants(dialog).OfType<NumericUpDown>())
            Require(numeric is FluentNumberBox, "A numeric field is missing keyboard wrapping.");
    }

    internal static void Run()
    {
        using var form = new Form { ShowInTaskbar = false, Opacity = 0 };
        FluentDesign.Initialize(form);
        using var number = new FluentNumberBox { Minimum = -180, Maximum = 180, Value = -180, Width = 160 };
        form.Controls.Add(number); form.Show(); Application.DoEvents();
        var edit = number.Controls.OfType<TextBox>().Single();
        var operatorState = new byte[256];
        if (!GetKeyboardState(operatorState)) throw new InvalidOperationException("Cannot read the test thread's keyboard state.");
        var heldControl = (byte[])operatorState.Clone(); heldControl[(int)Keys.ControlKey] = 0x80;
        SetKeyboardState(heldControl);
        try
        {
            Key(edit, Keys.Down); Require(number.Value == 180, $"Numeric minimum did not wrap to maximum: value={number.Value}, modifiers={Control.ModifierKeys}.");
        }
        finally { SetKeyboardState(operatorState); }
        Key(edit, Keys.Up); Require(number.Value == -180, "Numeric maximum did not wrap to minimum.");
        Key(edit, Keys.Up); Require(number.Value == -179, "Numeric increment after wrapping failed.");
        number.Value = 180; number.UpButton(); Require(number.Value == 180, "Spinner no longer clamps at maximum.");
        number.Value = -180; number.DownButton(); Require(number.Value == -180, "Spinner no longer clamps at minimum.");
        edit.Text = "-15"; Key(edit, Keys.Up); Require(number.Value == -14, "Arrow lost an uncommitted numeric edit.");
        number.Value = 0; number.Minimum = -.1m; number.Maximum = .1m;
        number.DecimalPlaces = 3; number.Increment = .001m;
        number.Value = -.1m; Key(edit, Keys.Down); Require(number.Value == .1m, "Fractional minimum wrap failed.");
        Key(edit, Keys.Down); Require(number.Value == .099m, "Fractional increment failed.");
        number.Value = .1m; Key(edit, Keys.Up); Require(number.Value == -.1m, "Fractional maximum wrap failed.");
        number.Maximum = 2m / 3;
        number.Value = number.Maximum - .00000000000001m;
        Key(edit, Keys.Up); Require(number.Value == number.Minimum, "Displayed fractional graph limit did not wrap.");
        number.Minimum = number.Maximum = 0; Key(edit, Keys.Up); Key(edit, Keys.Down);
        Require(number.Value == 0, "Collapsed numeric range failed.");
        Require(KeyboardValue.Step(9, -10, 10, 10) == 10 && KeyboardValue.Step(10, -10, 10, 10) == -10,
            "Page steps must reach an endpoint before wrapping.");
        Console.WriteLine("PASS: Fluent dialog styles and numeric keyboard wrapping, edited text, fractional steps and spinner clamping.");
        form.Close();
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
