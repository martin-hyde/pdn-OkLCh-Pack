namespace OkBalance;

internal static class NumericValue
{
    internal static void Set(NumericUpDown control, double value) => Set(control, (decimal)value);
    internal static void Set(NumericUpDown control, decimal value)
    {
        // Clamp after conversion: a binary endpoint such as 0.1 may become a
        // decimal just outside the control's exact decimal limits. Keep all
        // precision for values inside the range, including wheel coordinates.
        decimal bounded = Math.Clamp(value, control.Minimum, control.Maximum);
        if (control.Value != bounded) control.Value = bounded;
    }
}
