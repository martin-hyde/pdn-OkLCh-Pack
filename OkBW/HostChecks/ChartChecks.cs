using System.Drawing.Imaging;
using OkBW.Core;
using PerceptualColor;
using static PerceptualColor.ColorConversion;

namespace OkBW;
internal static partial class HostChecks
{
    private static void CreateCharts(string output)
    {
        const int width = 720, chartHeight = 126, labelHeight = 27, margin = 14;
        var examples = new (string Label, BwSettings? Settings)[]
        {
            ("Source: Oklab L = 0.65; hue left to right; chroma 0.00 to 0.10 top to bottom", null),
            ("Default: all controls 0", new()),
            ("Red filter: R +45, O +25, Y +5, G -30, C -60, B -65, P -35, M +15", new BwSettings().WithFilter(FilterPreset.Red)),
            ("Chroma weighting +100; hue weights, lightness and contrast 0", new() { Chroma = 100 }),
            ("Chroma weighting -100; hue weights, lightness and contrast 0", new() { Chroma = -100 })
        };
        using var bitmap = new Bitmap(width+2*margin, margin+examples.Length*(chartHeight+labelHeight+margin));
        using var g = Graphics.FromImage(bitmap); g.Clear(Color.FromArgb(25,39,53));
        using var font = new Font("Segoe UI",9); using var text = new SolidBrush(Color.FromArgb(241,246,250));
        byte[] input = new byte[4], result = new byte[4]; input[3] = 255;
        int top = margin;
        foreach (var example in examples)
        {
            g.DrawString(example.Label,font,text,margin,top); top += labelHeight;
            var kernel = example.Settings is null ? null : new BwKernel(example.Settings);
            for (int x = 0; x < width; x++) for (int y = 0; y < chartHeight; y++)
            {
                double hue = x * 2 * Math.PI / width, chroma = (y/18)/6d*.10;
                var rgb = ToRgb(.65,chroma*Math.Cos(hue),chroma*Math.Sin(hue));
                Check(InGamut(rgb), "Chart source is not in gamut");
                input[0] = Byte(Encode(rgb.Z)); input[1] = Byte(Encode(rgb.Y)); input[2] = Byte(Encode(rgb.X));
                if (kernel is null) input.CopyTo(result,0); else kernel.TransformPixel(input,result);
                bitmap.SetPixel(margin+x,top+y,Color.FromArgb(result[2],result[1],result[0]));
            }
            top += chartHeight+margin;
        }
        bitmap.Save(Path.Combine(output,"OkBW-hue-chroma-matrix.png"),ImageFormat.Png);
    }
}
