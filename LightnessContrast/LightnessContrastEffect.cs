using LightnessContrast.Core;
using PerceptualColor;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("windows")]
[assembly: InternalsVisibleTo("LightnessContrast.HostChecks")]

namespace LightnessContrast;

public sealed class LightnessContrastToken : EffectConfigToken
{
    public ToneSettings Settings { get; set; } = new();
    public override object Clone() => new LightnessContrastToken { Settings = Settings };
}

[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class LightnessContrastEffect : BitmapEffect<LightnessContrastToken>
{
    private ToneKernel kernel = new(new());
    public LightnessContrastEffect() : base("Lightness / Contrast", new System.Drawing.Bitmap(typeof(LightnessContrastEffect), "LightnessContrast.png"), null, BitmapEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new LightnessContrastDialog();
    protected override void OnSetToken(LightnessContrastToken? token)
    {
        var prepared = new ToneKernel(token?.Settings ?? new());
        base.OnSetToken(token);
        Volatile.Write(ref kernel, prepared);
    }
    protected override void OnRender(IBitmapEffectOutput output)
    {
        var snapshot = Volatile.Read(ref kernel);
        var cancellation = CancellationToken;
        if (cancellation.IsCancellationRequested) return;
        using var source = Environment.GetSourceBitmapBgra32();
        using var destination = output.LockBgra32();
        try
        {
            using var factory = Services.GetService<IImagingFactory>()!.CreateRef();
            using var srgb = factory.CreateColorContext(KnownColorSpace.Srgb);
            TileRenderer.Render(source, source.ColorContext ?? Environment.Document.ColorContext, srgb,
                output.Bounds, destination.AsRegionPtr(), snapshot, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }
}
