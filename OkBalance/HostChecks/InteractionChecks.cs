using System.Diagnostics;
using PerceptualColor.Controls;

namespace OkBalance;

internal static partial class HostChecks
{
    private static void CheckSlider()
    {
        using var form = new Form { ClientSize = new(300, 60), Opacity = 0, ShowInTaskbar = false };
        using var slider = new SliderProbe { Dock = DockStyle.Fill };
        form.Controls.Add(slider); form.Show(); Application.DoEvents();
        Check(slider.Buffered, "Slider must paint its track, thumb and background in one buffer.");
        int changes = 0; slider.ValueChanged += (_, _) => changes++;
        slider.Down(0); slider.MoveTo(slider.Width * 2); slider.Up();
        Check(slider.Value == 250 && !slider.Capture, "Slider drag was not clamped or lost capture release.");
        slider.Key(Keys.Home); Check(slider.Value == -250, "Slider Home failed.");
        slider.Key(Keys.PageUp); slider.Key(Keys.Right); Check(slider.Value == -239, "Slider keyboard steps failed.");
        slider.Key(Keys.End); slider.Key(Keys.Left); Check(slider.Value == 249, "Slider End/Left failed.");
        slider.Key(Keys.End); slider.Key(Keys.Up); Check(slider.Value == -250, "Slider maximum did not wrap.");
        slider.Key(Keys.Down); Check(slider.Value == 250, "Slider minimum did not wrap.");
        slider.AccessibilityObject.Value = "37"; Check(slider.Value == 37, "Accessible slider value cannot be edited.");
        slider.AccessibilityObject.DoDefaultAction(); Check(slider.Value == 0, "Accessible reset failed.");
        int previousChanges = changes, redraws = 0; slider.Invalidated += (_, _) => redraws++;
        slider.Value = 0; slider.Value = 0;
        Check(changes == previousChanges && redraws == 0, "Unchanged slider values must not trigger events or redraws.");
        form.Close();
    }

    private static void CheckDragRedraws()
    {
        using var dialog = new BalanceDialog { Opacity = 0 };
        dialog.Show(); Wait();
        var all = Descendants(dialog).ToArray();
        Control? active = null;
        var monitored = all.Where(c => c is ColorWheel || c.AccessibleName?.EndsWith(" slider") == true).ToArray();
        Check(all.OfType<BalanceSlider>().Count() == 5 && !all.OfType<TrackBar>().Any(), "Unbuffered native sliders remain in the dialog.");
        int unrelatedInvalidations = 0;
        bool measuring = false;
        foreach (var control in monitored) control.Invalidated += (_, _) => { if (measuring && control != active) unrelatedInvalidations++; };
        foreach (var slider in all.OfType<BalanceSlider>())
        {
            all.OfType<Button>().Single(c => c.Text == "Reset All").PerformClick(); Wait();
            slider.Focus(); Wait();
            var baseline = dialog.Token.Settings;
            active = slider; unrelatedInvalidations = 0; measuring = true;
            bool previewDuringDrag = false;
            var watch = Stopwatch.StartNew();
            for (int i = 1; i <= 100; i++)
            {
                slider.Value = slider.AccessibleName == "Strength slider" ? 100 - i : i;
                Application.DoEvents();
                previewDuringDrag |= dialog.Token.Settings != baseline;
                Thread.Sleep(2);
            }
            watch.Stop(); Wait(); measuring = false;
            Console.WriteLine($"{slider.AccessibleName}: {watch.Elapsed.TotalMilliseconds:F0} ms for 100 edits; {unrelatedInvalidations} unrelated control invalidations.");
            Check(unrelatedInvalidations == 0, "Dragging one slider invalidated untouched sliders or colour wheels.");
            Check(previewDuringDrag, "Continuous dragging starved the live preview.");
            double result = slider.AccessibleName switch
            {
                "Shadows lightness slider" => dialog.Token.Settings.Shadow.Lightness,
                "Midtones lightness slider" => dialog.Token.Settings.Midtone.Lightness,
                "Highlights lightness slider" => dialog.Token.Settings.Highlight.Lightness,
                "Tonal range overlap slider" => dialog.Token.Settings.Overlap,
                _ => dialog.Token.Settings.Strength
            };
            double expected = slider.AccessibleName == "Strength slider" ? 0 : slider.AccessibleName == "Tonal range overlap slider" ? 1 : .1;
            Check(Math.Abs(result - expected) < 1e-12, "Rapid edits lost the final slider value.");
        }
        dialog.Close();
    }

    private sealed class SliderProbe() : BalanceSlider(-250, 250)
    {
        internal bool Buffered => GetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer);
        internal void Down(int x) => OnMouseDown(new(MouseButtons.Left, 1, x, Height / 2, 0));
        internal void MoveTo(int x) => OnMouseMove(new(MouseButtons.Left, 0, x, Height / 2, 0));
        internal void Up() => OnMouseUp(new(MouseButtons.Left, 1, Width * 2, Height / 2, 0));
        internal void Key(Keys keys) => OnKeyDown(new(keys));
    }
}
