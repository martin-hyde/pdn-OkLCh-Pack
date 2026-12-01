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
    private IDeviceEffect? shaderEffect;
    public ChromaHueEffect() : base("Chroma / Hue", new System.Drawing.Bitmap(typeof(ChromaHueEffect), "ChromaHue.png"), null, GpuImageEffectOptions.Create() with { IsConfigurable = true }) { }

    protected override IEffectConfigForm OnCreateConfigForm() => new ChromaDialog();

    protected override void OnInitializeRenderInfo(IGpuImageEffectRenderInfo info)
    {
        base.OnInitializeRenderInfo(info);
        // Keep the original working-space source available for an exact identity graph.
        info.ColorContext = GpuEffectColorContext.WorkingSpace;
        info.InputAlphaMode = info.OutputAlphaMode = GpuEffectAlphaMode.Straight;
    }

    protected override void OnSetDeviceContext(IDeviceContext dc)
    {
        dc.EffectBufferPrecision = BufferPrecision.Float32;
        shaderId = ChromaGpu.Register(dc);
        base.OnSetDeviceContext(dc);
    }

    protected override IDeviceImage OnCreateOutput(IDeviceContext dc)
    {
        shaderEffect?.Dispose(); shaderEffect = null;
        ChromaSettings settings = Token?.Settings ?? new();
        settings = settings.Validated();
        if (settings.IsIdentity) return Environment.SourceImage.CreateRef();
        using IColorContext srgb = Environment.ImagingFactory.CreateColorContext(KnownColorSpace.Srgb);
        IColorContext working = ((IEffectEnvironment)Environment).Document.ColorContext;
        using IDeviceColorContext srgbGpu = dc.CreateColorContext(srgb);
        using IDeviceColorContext workingGpu = dc.CreateColorContext(working);
        var shader = shaderEffect = dc.CreateEffect(shaderId);
        ChromaGpu.SetSettings(shader, settings);
        if (working.Equals(srgb))
        {
            shader.SetInput(0, Environment.SourceImage);
            return shader.CreateRef();
        }
        using var toSrgb = new ColorManagementEffect(dc, Environment.SourceImage, workingGpu, srgbGpu,
            ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
        toSrgb.Properties.Precision.SetValue(BufferPrecision.Float32);
        shader.SetInput(0, toSrgb);
        using var fromSrgb = new ColorManagementEffect(dc, shader, srgbGpu, workingGpu,
            ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
        fromSrgb.Properties.Precision.SetValue(BufferPrecision.Float32);
        return fromSrgb.CreateRef();
    }

    protected override InspectTokenAction OnInspectTokenChanges(ChromaToken oldToken, ChromaToken newToken) =>
        oldToken.Settings.Validated().IsIdentity || newToken.Settings.Validated().IsIdentity ? InspectTokenAction.RecreateOutput : InspectTokenAction.UpdateOutput;

    protected override void OnUpdateOutput(IDeviceContext dc)
    {
        ChromaSettings settings = Token?.Settings ?? new();
        settings = settings.Validated();
        if (!settings.IsIdentity)
            ChromaGpu.SetSettings(shaderEffect!, settings);
        base.OnUpdateOutput(dc);
    }

    protected override void OnInvalidateDeviceResources()
    {
        shaderEffect?.Dispose(); shaderEffect = null;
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

    internal static void SetSettings(IDeviceEffect effect, ChromaSettings settings) =>
        effect.SetValue(D2D1PixelShaderEffectProperty.ConstantBuffer, D2D1PixelShader.GetConstantBuffer(new ChromaShader(settings)));
}
