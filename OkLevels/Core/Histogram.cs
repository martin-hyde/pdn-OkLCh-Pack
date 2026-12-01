using PerceptualColor;
namespace OkLevels.Core;

public sealed class Histogram
{
    public const int BinCount = 4096;
    public double[][] Channels { get; } = [new double[BinCount], new double[BinCount], new double[BinCount]];
    public double Weight { get; private set; }
    public ColorMode Mode { get; }
    public Histogram(ColorMode mode) => Mode = mode;

    public void Add(double r, double g, double b, double weight)
    {
        if (weight <= 0) return;
        Weight += weight;
        if (Mode == ColorMode.Oklab) Channels[0][Bin(ColorConversion.ToLab(ColorConversion.Decode(r), ColorConversion.Decode(g), ColorConversion.Decode(b)).X)] += weight;
        else
        {
            if (Mode == ColorMode.LinearRgb) { r = ColorConversion.Decode(r); g = ColorConversion.Decode(g); b = ColorConversion.Decode(b); }
            Channels[0][Bin(r)] += weight; Channels[1][Bin(g)] += weight; Channels[2][Bin(b)] += weight;
        }
    }

    public void Merge(Histogram other)
    {
        Weight += other.Weight;
        for (int c = 0; c < 3; c++) for (int i = 0; i < BinCount; i++) Channels[c][i] += other.Channels[c][i];
    }

    public LevelsSettings Auto(LevelsSettings s, AutoOptions options)
    {
        if (Weight <= 0) return s with { InputBlack = 0, InputWhite = 1 };
        double[] distribution = new double[BinCount];
        if (Mode == ColorMode.Oklab) Array.Copy(Channels[0], distribution, BinCount);
        else
        {
            bool[] enabled = [s.Red, s.Green, s.Blue];
            if (!enabled.Any(x => x)) return s;
            for (int c = 0; c < 3; c++) if (enabled[c])
                for (int i = 0; i < BinCount; i++) distribution[i] += Channels[c][i];
        }
        double total = distribution.Sum();
        double Quantile(double fraction)
        {
            double target = Math.Clamp(fraction, 0, 1) * total, sum = 0;
            for (int i = 0; i < BinCount; i++)
            {
                sum += distribution[i];
                if (distribution[i] > 0 && sum >= target) return i / (double)(BinCount - 1);
            }
            return 1;
        }
        double black = Quantile(options.ShadowPercent / 100), white = Quantile(1 - options.HighlightPercent / 100);
        return white - black < 1d / (BinCount - 1) ? s with { InputBlack = 0, InputWhite = 1 } :
            s with { InputBlack = black, InputWhite = white };
    }

    private static int Bin(double value) => Math.Clamp((int)(value * (BinCount - 1) + .5), 0, BinCount - 1);
}
