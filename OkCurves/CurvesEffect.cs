using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using OkCurves.Core;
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
[assembly: InternalsVisibleTo("OkCurves.HostChecks")]
namespace OkCurves;
public sealed class CurvesToken : EffectConfigToken
{
    public CurvesSettings Settings { get; set; } = new();
    public override object Clone() => new CurvesToken { Settings = Settings };
}
[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class CurvesEffect : GpuImageEffect<CurvesToken>
{
    internal const string MenuText = "okCurves";
    private readonly LinearGpuPipeline pipeline = new();
    private Guid shaderId;
    private CurveTexture? texture;
    public CurvesEffect() : base(MenuText, new System.Drawing.Bitmap(typeof(CurvesEffect), "okCurves.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }
    protected override IEffectConfigForm OnCreateConfigForm() => new CurvesDialog();
    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    { base.OnInitializeRenderInfo(info); pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory); }
    protected override void OnSetDeviceContext(IDeviceContext dc)
    { dc.EffectBufferPrecision = BufferPrecision.Float32; shaderId = OkCurvesGpu.Register(dc); base.OnSetDeviceContext(dc); }
    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings.Validate();
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment, Environment.ImagingFactory,
            shaderId, settings.IsIdentity, shader => Prepare(shader, settings));
    }
    protected override InspectTokenAction OnInspectTokenChanges(CurvesToken before, CurvesToken after) =>
        LinearGpuPipeline.Inspect(before.Settings.IsIdentity, after.Settings.IsIdentity);
    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings.Validate();
        if (!(settings.IsIdentity)) Prepare(pipeline.Shader, settings);
        base.OnUpdateOutput(dc);
    }
    private void Prepare(IDeviceEffect effect, CurvesSettings settings)
    {
        if (texture is null || !texture.Matches(settings))
        {
            var next = new CurveTexture(settings);
            try { next.Attach(effect); }
            catch { next.Dispose(); throw; }
            texture?.Dispose(); texture = next;
        }
        else texture.Attach(effect);
        OkCurvesGpu.SetSettings(effect, settings, pipeline.DisplayP3);
    }
    protected override void OnInvalidateDeviceResources() { pipeline.Dispose(); texture?.Dispose(); texture = null; base.OnInvalidateDeviceResources(); }
}
internal static class OkCurvesGpu
{
    internal static Guid Register(IDeviceContext dc)
    { dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<CurvesShader>(out Guid id)); return id; }
    internal static void SetSettings(IDeviceEffect effect, CurvesSettings settings, int displayP3 = 0) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new CurvesShader(settings, displayP3)));
}
