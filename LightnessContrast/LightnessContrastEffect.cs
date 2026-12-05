using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using LightnessContrast.Core;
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
[assembly: InternalsVisibleTo("LightnessContrast.HostChecks")]
namespace LightnessContrast;
public sealed class LightnessContrastToken : EffectConfigToken
{
    public ToneSettings Settings { get; set; } = new();
    public override object Clone() => new LightnessContrastToken { Settings = Settings };
}
[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class LightnessContrastEffect : GpuImageEffect<LightnessContrastToken>
{
    internal const string MenuText = "Lightness / Contrast";
    private readonly LinearGpuPipeline pipeline = new();
    private Guid shaderId;
    public LightnessContrastEffect() : base(MenuText, new System.Drawing.Bitmap(typeof(LightnessContrastEffect), "LightnessContrast.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new LightnessContrastDialog();
    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    { base.OnInitializeRenderInfo(info); pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory); }
    protected override void OnSetDeviceContext(IDeviceContext dc)
    { dc.EffectBufferPrecision = BufferPrecision.Float32; shaderId = LightnessContrastGpu.Register(dc); base.OnSetDeviceContext(dc); }
    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings = settings.Validated();
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment, Environment.ImagingFactory,
            shaderId, settings.IsIdentity, shader => LightnessContrastGpu.SetSettings(shader, settings, pipeline.DisplayP3));
    }
    protected override InspectTokenAction OnInspectTokenChanges(LightnessContrastToken before, LightnessContrastToken after) =>
        LinearGpuPipeline.Inspect(before.Settings.IsIdentity, after.Settings.IsIdentity);
    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings = settings.Validated();
        if (!(settings.IsIdentity)) LightnessContrastGpu.SetSettings(pipeline.Shader, settings, pipeline.DisplayP3);
        base.OnUpdateOutput(dc);
    }
    protected override void OnInvalidateDeviceResources() { pipeline.Dispose(); base.OnInvalidateDeviceResources(); }
}
internal static class LightnessContrastGpu
{
    internal static Guid Register(IDeviceContext dc)
    { dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<ToneShader>(out Guid id)); return id; }
    internal static void SetSettings(IDeviceEffect effect, ToneSettings settings, int displayP3 = 0) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new ToneShader(settings, displayP3)));
}
