using PerceptualColor;
using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using ChromaHue.Core;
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
[assembly: InternalsVisibleTo("ChromaHue.HostChecks")]

namespace ChromaHue;

public sealed class ChromaToken : EffectConfigToken
{
    public ChromaSettings Settings { get; set; } = new();
    public bool ShowGamutWarning { get; set; }
    public override object Clone() => new ChromaToken { Settings = Settings, ShowGamutWarning = ShowGamutWarning };
}

[PluginSupportInfo(typeof(PluginSupportInfo))]
[EffectCategory(EffectCategory.Adjustment)]
public sealed class ChromaHueEffect : GpuImageEffect<ChromaToken>
{
    private Guid shaderId;
    private readonly LinearGpuPipeline pipeline = new();
    public ChromaHueEffect() : base("Chroma / Hue", new System.Drawing.Bitmap(typeof(ChromaHueEffect), "ChromaHue.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }

    protected override IEffectConfigForm OnCreateConfigForm() => new ChromaDialog();

    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    {
        base.OnInitializeRenderInfo(info);
        pipeline.Configure(info, (IEffectEnvironment)Environment, Environment.ImagingFactory);
    }

    protected override void OnSetDeviceContext(IDeviceContext dc)
    {
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        shaderId = ChromaGpu.Register(dc);
        base.OnSetDeviceContext(dc);
    }

    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        var settings = (Token?.Settings ?? new()).Validated();
        return pipeline.CreateOutput(dc, Environment.SourceImage, (IEffectEnvironment)Environment,
            Environment.ImagingFactory, shaderId, settings.IsIdentity, shader => ChromaGpu.SetSettings(shader, settings, pipeline.DisplayP3));
    }

    protected override InspectTokenAction OnInspectTokenChanges(ChromaToken oldToken, ChromaToken newToken) =>
        oldToken.Settings.Validated().IsIdentity || newToken.Settings.Validated().IsIdentity ? InspectTokenAction.RecreateOutput : InspectTokenAction.UpdateOutput;

    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        ChromaSettings settings = Token?.Settings ?? new();
        settings = settings.Validated();
        if (!settings.IsIdentity)
            ChromaGpu.SetSettings(pipeline.Shader, settings, pipeline.DisplayP3);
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
internal static class ChromaGpu
{
    internal static Guid Register(IDeviceContext dc)
    {
        dc.Factory.RegisterEffectFromBlob(D2D1PixelShaderEffect.GetRegistrationBlob<ChromaShader>(out Guid id));
        return id;
    }

    internal static void SetSettings(IDeviceEffect effect, ChromaSettings settings, int displayP3 = 0) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new ChromaShader(settings, displayP3)));
}
