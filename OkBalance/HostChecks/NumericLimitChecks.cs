using OkBalance.Core;
using PerceptualColor.Controls;

namespace OkBalance;

internal static partial class HostChecks
{
    private static void CheckNumericLimits()
    {
        using var number = new NumericUpDown { Minimum = -.1m, Maximum = .1m, DecimalPlaces = 3, Increment = .001m };
        // Exact decimal from the user's crash report. The corresponding binary
        // double denotes the endpoint, but this decimal exceeds the UI limit.
        NumericValue.Set(number, .1000000000000000055511151231m);
        Check(number.Value == .1m, "Positive floating-point endpoint escaped the numeric control limit.");
        NumericValue.Set(number, -.1000000000000000055511151231m);
        Check(number.Value == -.1m, "Negative floating-point endpoint escaped the numeric control limit.");
        NumericValue.Set(number, Math.BitIncrement(.1));
        Check(number.Value == .1m, "Adjacent positive double escaped the numeric control limit.");
        NumericValue.Set(number, Math.BitDecrement(-.1));
        Check(number.Value == -.1m, "Adjacent negative double escaped the numeric control limit.");
        NumericValue.Set(number, .012345678901234m);
        Check(number.Value == .012345678901234m, "Numeric synchronization rounded an in-range value.");
        int edits = 0; number.ValueChanged += (_, _) => edits++;
        NumericValue.Set(number, number.Value); Check(edits == 0, "Unchanged numeric values emitted an edit.");

        using var dialog = new BalanceDialog { Opacity = 0 };
        dialog.Show(); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        all.OfType<Button>().Single(c => c.AccessibleName == "Advanced adjustments").PerformClick(); Wait();
        var reset = all.OfType<Button>().Single(c => c.Text == "Reset All");
        var signed = all.OfType<NumericUpDown>().Where(c => c.AccessibleName?.EndsWith(" offset") == true).ToArray();
        Check(signed.Length == 6, "Missing signed colour fields.");
        foreach (var field in signed)
        {
            reset.PerformClick(); field.Value = .099m; field.UpButton(); Wait();
            Check(field.Value == .1m, "Stepping onto the positive offset limit failed.");
            for (int i = 0; i < 20; i++) field.UpButton();
            Check(field.Value == .1m, "Repeated positive stepping escaped the limit.");
            field.Value = -.099m; field.DownButton(); Wait();
            Check(field.Value == -.1m, "Stepping onto the negative offset limit failed.");
            for (int i = 0; i < 20; i++) field.DownButton();
            Check(field.Value == -.1m, "Repeated negative stepping escaped the limit.");
            dialog.Token.Settings.Validated();
        }
        // All other bounded fields use the same assignment path. Exercise every
        // physical endpoint, including the movable tonal boundary controls.
        foreach (var field in all.OfType<NumericUpDown>())
        {
            reset.PerformClick();
            NumericValue.Set(field, (double)field.Maximum); field.UpButton();
            Check(field.Value >= field.Minimum && field.Value <= field.Maximum, "Numeric upper limit was not respected.");
            reset.PerformClick();
            NumericValue.Set(field, (double)field.Minimum); field.DownButton();
            Check(field.Value >= field.Minimum && field.Value <= field.Maximum, "Numeric lower limit was not respected.");
        }
        for (int range = 0; range < 3; range++)
        foreach (var offset in new[] { new BalanceOffset(.1, 0), new BalanceOffset(-.1, 0), new BalanceOffset(0, .1), new BalanceOffset(0, -.1) })
        {
            var settings = new BalanceSettings().WithRange(range, offset);
            dialog.Token = new BalanceToken { Settings = settings };
            Check(dialog.Token.Settings == settings, "Restoring an endpoint token changed its colour offsets.");
        }
        foreach (var field in all.OfType<NumericUpDown>().Where(n => n.AccessibleName?.Contains("boundary") == true))
        {
            reset.PerformClick(); field.Value = field.Maximum;
            FluentUiChecks.Key(field.Controls.OfType<TextBox>().Single(), Keys.Up); Wait();
            Check(decimal.Round(field.Value, field.DecimalPlaces) == decimal.Round(field.Minimum, field.DecimalPlaces), "Linked tonal boundary did not wrap to its usable minimum.");
            field.Value = field.Minimum;
            FluentUiChecks.Key(field.Controls.OfType<TextBox>().Single(), Keys.Down); Wait();
            Check(decimal.Round(field.Value, field.DecimalPlaces) == decimal.Round(field.Maximum, field.DecimalPlaces), "Linked tonal boundary did not wrap to its usable maximum.");
            dialog.Token.Settings.Validated();
        }
        dialog.Close();
    }
}
