using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkCurves.Core;

public sealed class InputHistogram
{
    public const int Bins = 256;
    public double[][] Channels { get; } = Enumerable.Range(0, 5).Select(_ => new double[Bins]).ToArray();
    public double Weight { get; private set; }

    public static InputHistogram Calculate(byte[] pixels, byte[] selection, CancellationToken cancellation, CurvesKernel? transform = null)
    {
        if (pixels.Length != checked(selection.Length * 4)) throw new ArgumentException("Selection dimensions do not match.");
        var result = new InputHistogram(); object sync = new();
        Parallel.For(0, (selection.Length + 4095) / 4096, new ParallelOptions { CancellationToken = cancellation },
            () => new InputHistogram(), (chunk, _, local) =>
            {
                Span<byte> transformed = stackalloc byte[4];
                for (int p = chunk * 4096; p < Math.Min(selection.Length, (chunk + 1) * 4096); p++)
                {
                    if ((p & 255) == 0) cancellation.ThrowIfCancellationRequested();
                    int i = p * 4;
                    double weight = selection[p] / 255d * pixels[i + 3] / 255d;
                    if (weight == 0) continue;
                    scoped ReadOnlySpan<byte> pixel = pixels.AsSpan(i, 4);
                    if (transform is not null && !transform.IsIdentity)
                    {
                        transform.TransformPixel(pixel, transformed);
                        pixel = transformed;
                    }
                    var lab = ToLab(Linear[pixel[2]], Linear[pixel[1]], Linear[pixel[0]]);
                    double c = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
                    local.Add(0, lab.X, weight); local.Add(1, c / .4, weight);
                    local.Add(2, (lab.Y + .4) / .8, weight); local.Add(3, (lab.Z + .4) / .8, weight);
                    double hue = CurvesKernel.Wrap(Math.Atan2(lab.Z, lab.Y) * 180 / Math.PI) / 360;
                    local.Add(4, hue, weight * CurvesKernel.NeutralGate(c));
                    local.Weight += weight;
                }
                return local;
            }, local =>
            {
                lock (sync)
                {
                    result.Weight += local.Weight;
                    for (int c = 0; c < 5; c++) for (int i = 0; i < Bins; i++) result.Channels[c][i] += local.Channels[c][i];
                }
            });
        return result;
    }
    public static InputHistogram CalculateEncoded(float[] pixels, byte[] selection, CancellationToken cancellation, CurvesKernel? transform = null)
        => CalculateFloat(pixels, selection, cancellation, transform, false);
    public static InputHistogram CalculateLinear(float[] pixels, byte[] selection, CancellationToken cancellation, CurvesKernel? transform = null)
        => CalculateFloat(pixels, selection, cancellation, transform, true);
    private static InputHistogram CalculateFloat(float[] pixels, byte[] selection, CancellationToken cancellation, CurvesKernel? transform, bool linear)
    {
        if (pixels.Length != checked(selection.Length * 4)) throw new ArgumentException("Selection dimensions do not match.");
        cancellation.ThrowIfCancellationRequested();
        var result = new InputHistogram(); object sync = new();
        Parallel.For(0, (selection.Length + 4095) / 4096, new ParallelOptions { CancellationToken = cancellation },
            () => new InputHistogram(), (chunk, _, local) =>
            {
                for (int p = chunk * 4096; p < Math.Min(selection.Length, (chunk + 1) * 4096); p++)
                {
                    if ((p & 255) == 0) cancellation.ThrowIfCancellationRequested();
                    int i = p * 4; double weight = selection[p] / 255d * pixels[i + 3];
                    if (weight <= 0) continue;
                    double r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
                    if (linear) { r = Encode(r); g = Encode(g); b = Encode(b); }
                    if (transform is not null && !transform.IsIdentity)
                    { var rgb = transform.Transform(r, g, b); r = rgb.X; g = rgb.Y; b = rgb.Z; }
                    var lab = r == g && g == b ? new Triple(Math.Cbrt(Decode(r)), 0, 0) : ToLab(Decode(r), Decode(g), Decode(b));
                    double chroma = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
                    local.Add(0, lab.X, weight); local.Add(1, chroma / .4, weight);
                    local.Add(2, (lab.Y + .4) / .8, weight); local.Add(3, (lab.Z + .4) / .8, weight);
                    local.Add(4, CurvesKernel.Wrap(Math.Atan2(lab.Z, lab.Y) * 180 / Math.PI) / 360, weight * CurvesKernel.NeutralGate(chroma));
                    local.Weight += weight;
                }
                return local;
            }, local =>
            {
                lock (sync)
                {
                    result.Weight += local.Weight;
                    for (int c = 0; c < 5; c++) for (int i = 0; i < Bins; i++) result.Channels[c][i] += local.Channels[c][i];
                }
            });
        return result;
    }
    private void Add(int channel, double x, double weight) => Channels[channel][Math.Clamp((int)(x * Bins), 0, Bins - 1)] += weight;
    public double[] For(TransferMap map, int channel) => Channels[MapInfo.For(map).Input switch
    { InputComponent.Lightness => 0, InputComponent.Chroma => 1, InputComponent.Opponent => 2 + channel, _ => 4 }];
}
