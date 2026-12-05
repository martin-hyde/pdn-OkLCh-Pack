using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using PerceptualColor;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Effects;
using PaintDotNet.Effects.Gpu;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using IDeviceContext = PaintDotNet.Direct2D1.IDeviceContext;
[assembly: SupportedOSPlatform("windows")]
[assembly: InternalsVisibleTo("OkReplace.HostChecks")]
namespace OkReplace;
public sealed class ReplaceToken : EffectConfigToken
{
    public ReplaceSettings Settings { get; set; } = new();
    public override object Clone() => new ReplaceToken { Settings = Settings };
}
[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class ReplaceEffect : GpuImageEffect<ReplaceToken>
{
    internal const string MenuText = "okReplace";
    private readonly LinearGpuPipeline pipeline = new();
    private Guid shaderId;
    public ReplaceEffect() : base(MenuText, new System.Drawing.Bitmap(typeof(ReplaceEffect), "okReplace.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }
    internal int PrimaryRgb
    {
        get
        {
            using var environment = Environment.CreateRef<IEffectEnvironment2>();
            using var srgb = Environment.ImagingFactory.CreateColorContext(KnownColorSpace.Srgb);
            var color = environment.PrimaryColor.GetBgra32(srgb);
            return (color.R << 16) | (color.G << 8) | color.B;
        }
    }

    protected override IEffectConfigForm OnCreateConfigForm() => new ReplaceDialog();
    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    { base.OnInitializeRenderInfo(info); pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory); }
    protected override void OnSetDeviceContext(IDeviceContext dc)
    { dc.EffectBufferPrecision = BufferPrecision.Float32; shaderId = OkReplaceGpu.Register(dc); base.OnSetDeviceContext(dc); }
    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = Resolve(Token?.Settings ?? new());
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment, Environment.ImagingFactory,
            shaderId, settings.IsIdentity, shader => OkReplaceGpu.SetSettings(shader, settings, pipeline.DisplayP3));
    }
    protected override InspectTokenAction OnInspectTokenChanges(ReplaceToken before, ReplaceToken after) =>
        LinearGpuPipeline.Inspect(Resolve(before.Settings).IsIdentity, Resolve(after.Settings).IsIdentity);
    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        var settings = Resolve(Token?.Settings ?? new());
        if (!settings.IsIdentity) OkReplaceGpu.SetSettings(pipeline.Shader, settings, pipeline.DisplayP3);
        base.OnUpdateOutput(dc);
    }
    private ReplaceSettings Resolve(ReplaceSettings settings) =>
        settings.SourceRgb.HasValue ? settings : settings with { SourceRgb = PrimaryRgb };
    protected override void OnInvalidateDeviceResources() { pipeline.Dispose(); base.OnInvalidateDeviceResources(); }
}
internal static class OkReplaceGpu
{
    internal static Guid Register(IDeviceContext dc)
    { dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<ReplaceShader>(out Guid id)); return id; }
    internal static void SetSettings(IDeviceEffect effect, ReplaceSettings settings, int displayP3 = 0) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new ReplaceShader(settings, displayP3)));
}
