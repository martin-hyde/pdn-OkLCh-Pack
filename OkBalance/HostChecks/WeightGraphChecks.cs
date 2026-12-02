using System.Diagnostics;
using System.Runtime.InteropServices;
using OkBalance.Core;

namespace OkBalance;

internal static partial class HostChecks
{
    private static void CheckWeightGraph(string output)
    {
        using var form = new Form { ClientSize = new(760, 150), Opacity = 0, ShowInTaskbar = false };
        using var graph = new GraphProbe { Dock = DockStyle.Fill };
        form.Controls.Add(graph); form.Show(); Application.DoEvents();
        BalanceSettings draft = new(); int changes = 0;
        graph.BoundariesChanged += (p, q) => { draft = draft with { ShadowBoundary = p, HighlightBoundary = q }; draft.Validated(); changes++; };
        var fields = graph.Controls.OfType<NumericUpDown>().OrderBy(n => n.TabIndex).ToArray();
        Check(fields.Length == 2, "Boundary fields must belong to the graph.");
        void Aligned()
        {
            for (int i = 0; i < 2; i++)
            {
                Check(Math.Abs(fields[i].Left + fields[i].Width / 2f - graph.BoundaryPoint(i).X) <= 1, "Boundary field did not follow its point.");
                Check(fields[i].Top > graph.Plot.Bottom + 20 * graph.DeviceDpi / 96f && fields[i].Bottom <= graph.ClientSize.Height,
                    "Boundary field overlaps the axis labels or is clipped.");
            }
        }
        Aligned();
        graph.Down(0); graph.Up();
        Check(changes == 0 && draft.ShadowBoundary == 1d / 3, "Clicking a point moved the boundary without a drag.");
        Check(graph.Focused, "Clicking a graph point did not retain keyboard focus.");
        graph.Down(0); graph.Up(.37);
        Check(Math.Abs(draft.ShadowBoundary - .37) <= .001, "Mouse release lost the final pointer position.");
        graph.Down(0); graph.MoveTo(.4); graph.Up();
        Check(Math.Abs(draft.ShadowBoundary - .4) <= .001 && draft.HighlightBoundary == 2d / 3, "Dragging the shadow boundary changed the wrong value.");
        Check(Math.Abs((double)fields[0].Value / 100 - draft.ShadowBoundary) < 1e-12, "Drag did not update the moving field."); Aligned();
        var kernel = new BalanceKernel(draft);
        Check(Math.Abs(kernel.Weights(draft.ShadowBoundary).X - .5) < 1e-12, "Shadow handle is not on the curve intersection.");
        graph.Down(1); graph.MoveTo(.75, -1); graph.Up();
        Check(Math.Abs(draft.HighlightBoundary - .75) <= .001 && !graph.Capture, "Captured drag outside graph did not update or release."); Aligned();
        fields[0].Value = 25.4m; fields[1].Value = 70.2m;
        Check(Math.Abs(draft.ShadowBoundary - .254) < 1e-12 && Math.Abs(draft.HighlightBoundary - .702) < 1e-12, "Numeric boundary entry did not move the handles."); Aligned();
        graph.Down(0); graph.MoveTo(1.5); graph.Up();
        Check(Math.Abs(draft.HighlightBoundary - .702) < 1e-12 && Math.Abs(draft.HighlightBoundary - draft.ShadowBoundary - .1) < 1e-12, "Shadow drag crossed or moved the highlight boundary.");
        graph.Down(1); graph.MoveTo(-1); graph.Up();
        Check(Math.Abs(draft.HighlightBoundary - draft.ShadowBoundary - .1) < 1e-12, "Highlight drag crossed the shadow boundary.");
        graph.Down(0); graph.MoveTo(-1); graph.Up();
        Check(draft.ShadowBoundary == .1, "Shadow lower limit failed.");
        graph.Down(1); graph.MoveTo(2); graph.Up();
        Check(draft.HighlightBoundary == .9, "Highlight upper limit failed.");
        graph.Key(Keys.Up); graph.Key(Keys.Right);
        Check(Math.Abs(draft.ShadowBoundary - .101) < 1e-12, "Graph arrow key step failed.");
        graph.Key(Keys.Down); graph.Key(Keys.Left | Keys.Shift);
        Check(Math.Abs(draft.HighlightBoundary - .89) < 1e-12, "Graph Shift-arrow step failed.");
        var beforeEscape = draft; graph.Down(1); graph.MoveTo(.65); graph.Key(Keys.Escape); graph.Up();
        Check(draft == beforeEscape && !graph.Capture, "Escape did not restore both original boundaries.");
        graph.Down(0); graph.MoveTo(.2); graph.Capture = false; var afterCaptureLoss = draft;
        graph.MoveTo(.5); graph.Up(); Check(draft == afterCaptureLoss, "Capture loss left a stuck boundary drag.");
        int beforeSync = changes, redraws = 0; graph.Invalidated += (_, _) => redraws++;
        graph.SetState(draft with { Shadow = new(.02, -.03), Strength = .5 });
        Check(changes == beforeSync && redraws == 0, "Unrelated color changes redrew the graph or fed back a boundary edit.");
        graph.SetState(draft = new()); Check(changes == beforeSync, "Restoring a token emitted an edit."); Aligned();
        Save(form, Path.Combine(output, "okBalance-weighting.png"));
        graph.Down(0); graph.MoveTo(.42); graph.Up(); graph.Down(1); graph.MoveTo(.72); graph.Up();
        Save(form, Path.Combine(output, "okBalance-weighting-moved.png"));
        form.ClientSize = new(640, 150); Application.DoEvents(); Aligned();
        form.Scale(new SizeF(1.5f, 1.5f)); Application.DoEvents(); Aligned();
        Save(form, Path.Combine(output, "okBalance-weighting-scaled.png"));
        graph.SetState(draft with { ShadowBoundary = .8, HighlightBoundary = .9 });
        form.ClientSize = new(280, 150); Application.DoEvents();
        Check(fields[0].Right + 3 <= fields[1].Left && fields[0].Left >= 0 && fields[1].Right <= graph.ClientSize.Width,
            "Boundary fields overlapped or left a narrow graph.");
        form.Close();
    }

    private static void CheckGraphPreview()
    {
        using var dialog = new BalanceDialog { Opacity = 0 };
        dialog.Show(); Application.DoEvents();
        var all = Descendants(dialog).ToArray();
        all.OfType<Button>().Single(c => c.AccessibleName == "Advanced adjustments").PerformClick(); Wait();
        var graph = all.OfType<WeightGraph>().Single();
        graph.Focus(); Wait();
        var point = graph.BoundaryPoint(0);
        void Mouse(uint message, float x, float y)
        {
            int px = (int)Math.Round(x), py = (int)Math.Round(y);
            GraphSendMessage(graph.Handle, message, message == 0x202 ? 0 : 1, (nint)((py << 16) | (px & 0xFFFF)));
        }
        Mouse(0x201, point.X, point.Y);
        bool previewDuringDrag = false; var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 200)
        {
            double value = .35 + .1 * Math.Min(1, watch.ElapsedMilliseconds / 200d);
            Mouse(0x200, graph.Plot.Left + (float)value * graph.Plot.Width, point.Y);
            Application.DoEvents(); previewDuringDrag |= dialog.Token.Settings.ShadowBoundary > .34; Thread.Sleep(2);
        }
        Check(previewDuringDrag, "Boundary drag starved the live preview.");
        float finalX = graph.Plot.Left + .46f * graph.Plot.Width;
        Mouse(0x200, finalX, point.Y); Mouse(0x202, finalX, point.Y);
        all.OfType<Button>().Single(c => c.Text == "OK").PerformClick();
        Check(Math.Abs(dialog.Token.Settings.ShadowBoundary - .46) <= .002, "OK lost the final boundary drag value.");
        Check(dialog.Token.Settings.HighlightBoundary == 2d / 3, "Boundary gesture changed the other boundary in the token.");
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint GraphSendMessage(nint window, uint message, nint wParam, nint lParam);

    private sealed class GraphProbe : WeightGraph
    {
        private Point pointer;
        internal void Down(int index)
        { pointer = Point.Round(BoundaryPoint(index)); OnMouseDown(new(MouseButtons.Left, 1, pointer.X, pointer.Y, 0)); }
        internal void MoveTo(double value, double height = .5)
        {
            pointer = new((int)Math.Round(Plot.Left + value * Plot.Width), (int)Math.Round(Plot.Top + height * Plot.Height));
            OnMouseMove(new(MouseButtons.Left, 0, pointer.X, pointer.Y, 0));
        }
        internal void Up() => OnMouseUp(new(MouseButtons.Left, 1, pointer.X, pointer.Y, 0));
        internal void Up(double value)
        { pointer = new((int)Math.Round(Plot.Left + value * Plot.Width), (int)Math.Round(Plot.Top + Plot.Height / 2)); Up(); }
        internal void Key(Keys key) => OnKeyDown(new(key));
    }
}
