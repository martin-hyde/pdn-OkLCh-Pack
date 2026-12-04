using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using OkBW.Core;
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
[assembly: InternalsVisibleTo("OkBW.HostChecks")]
namespace OkBW;
public sealed class OkBWToken : EffectConfigToken
{
    public BwSettings Settings { get; set; } = new();
    public override object Clone() => new OkBWToken { Settings = Settings };
}
[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class OkBWEffect : GpuImageEffect<OkBWToken>
{
    internal const string MenuText = "okB&&W";
    private readonly LinearGpuPipeline pipeline = new();
    private Guid shaderId;
    public OkBWEffect() : base(MenuText, new System.Drawing.Bitmap(typeof(OkBWEffect), "OkBW.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new OkBWDialog();
    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    { base.OnInitializeRenderInfo(info); pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory); }
    protected override void OnSetDeviceContext(IDeviceContext dc)
    { dc.EffectBufferPrecision = BufferPrecision.Float32; shaderId = OkBWGpu.Register(dc); base.OnSetDeviceContext(dc); }
    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings = settings.Validated();
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment, Environment.ImagingFactory,
            shaderId, false, shader => OkBWGpu.SetSettings(shader, settings));
    }
    protected override InspectTokenAction OnInspectTokenChanges(OkBWToken before, OkBWToken after) =>
        InspectTokenAction.UpdateOutput;
    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings = settings.Validated();
        if (!(false)) OkBWGpu.SetSettings(pipeline.Shader, settings);
        base.OnUpdateOutput(dc);
    }
    protected override void OnInvalidateDeviceResources() { pipeline.Dispose(); base.OnInvalidateDeviceResources(); }
}
internal static class OkBWGpu
{
    internal static Guid Register(IDeviceContext dc)
    { dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<BwShader>(out Guid id)); return id; }
    internal static void SetSettings(IDeviceEffect effect, BwSettings settings) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new BwShader(settings)));
}
