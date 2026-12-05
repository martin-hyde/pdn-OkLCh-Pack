using PerceptualColor;
using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using OkLevels.Core;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Effects;
using PaintDotNet.Effects.Gpu;
using PaintDotNet.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using IDeviceContext = PaintDotNet.Direct2D1.IDeviceContext;

[assembly: SupportedOSPlatform("windows")]
[assembly: InternalsVisibleTo("OkLevels.HostChecks")]

namespace OkLevels;

public sealed class LevelsToken : EffectConfigToken
{
    public LevelsSettings Settings { get; set; } = new();
    public AutoOptions AutoOptions { get; set; } = new();
    public override object Clone() => new LevelsToken { Settings = Settings, AutoOptions = AutoOptions };
}

[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class OkLevelsEffect : GpuImageEffect<LevelsToken>
{
    private Guid shaderId;
    private readonly LinearGpuPipeline pipeline = new();
    public OkLevelsEffect() : base("okLevels", new System.Drawing.Bitmap(typeof(OkLevelsEffect), "okLevels.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }

    protected override IEffectConfigForm OnCreateConfigForm() => new LevelsDialog();

    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    {
        base.OnInitializeRenderInfo(info);
        pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory);
    }

    protected override void OnSetDeviceContext(IDeviceContext dc)
    {
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        shaderId = LevelsGpu.Register(dc);
        base.OnSetDeviceContext(dc);
    }

    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = Token?.Settings ?? new(); settings.Validate();
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment,
            Environment.ImagingFactory, shaderId, settings.IsIdentity, shader => LevelsGpu.SetSettings(shader, settings, pipeline.DisplayP3));
    }

    protected override InspectTokenAction OnInspectTokenChanges(LevelsToken oldToken, LevelsToken newToken) =>
        oldToken.Settings.IsIdentity || newToken.Settings.IsIdentity ? InspectTokenAction.RecreateOutput : InspectTokenAction.UpdateOutput;

    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        LevelsSettings settings = Token?.Settings ?? new();
        settings.Validate();
        if (!settings.IsIdentity)
            LevelsGpu.SetSettings(pipeline.Shader, settings, pipeline.DisplayP3);
        base.OnUpdateOutput(dc);
    }

    protected override void OnInvalidateDeviceResources()
    {
        pipeline.Dispose();
        base.OnInvalidateDeviceResources();
    }
}

// Keeps shader implementation types behind Paint.NET interfaces. The same entry
// points let the regression harness exercise the final, trimmed assembly.
internal static class LevelsGpu
{
    internal static Guid Register(IDeviceContext dc)
    {
        dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<LevelsShader>(out Guid id));
        return id;
    }

    internal static void SetSettings(IDeviceEffect effect, LevelsSettings settings, int displayP3 = 0) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new LevelsShader(settings, displayP3)));
}
