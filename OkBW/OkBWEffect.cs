using OkBW.Core;
using PerceptualColor;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("windows")]
[assembly: InternalsVisibleTo("OkBW.HostChecks")]

namespace OkBW;

public sealed class OkBWToken : EffectConfigToken
{
    public BwSettings Settings { get; set; } = new();
    public override object Clone() => new OkBWToken { Settings = Settings };
}

[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class OkBWEffect : BitmapEffect<OkBWToken>
{
    internal const string MenuText = "okB&&W";
    private BwKernel kernel = new(new());
    // The Adjustments menu interprets '&' as a mnemonic marker; double it to
    // display the literal ampersand. Dialog and plugin-browser names stay plain.
    public OkBWEffect() : base(MenuText, new System.Drawing.Bitmap(typeof(OkBWEffect), "OkBW.png"), null, BitmapEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new OkBWDialog();
    protected override void OnSetToken(OkBWToken? token)
    {
        var prepared = new BwKernel(token?.Settings ?? new());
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
