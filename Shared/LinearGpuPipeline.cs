using PaintDotNet.ComponentModel;
using PaintDotNet.Direct2D1;
using PaintDotNet.Direct2D1.Effects;
using PaintDotNet.Effects;
using PaintDotNet.Effects.Gpu;
using PaintDotNet.Imaging;
using IDeviceContext = PaintDotNet.Direct2D1.IDeviceContext;

namespace PerceptualColor;

// Linked into each DLL. The normal 8-bit path delegates both profile conversions
// to paint.net. Higher precision/custom profiles retain the raw identity path.
internal sealed class LinearGpuPipeline : IDisposable
{
    private IDeviceEffect? shader;
    private bool rawWorkingSpace;
    internal int DisplayP3 { get; private set; }

    internal static bool UsesDisplayP3(IEffectEnvironment environment, IImagingFactory imaging)
    {
        using var p3 = imaging.CreateColorContext(KnownColorSpace.DisplayP3);
        return environment.Document.PixelFormat == PixelFormats.Bgra32 && environment.Document.ColorContext.Equals(p3);
    }

    internal IDeviceEffect Shader => shader ?? throw new InvalidOperationException("No active shader.");

    internal void Configure(IGpuImageEffectRenderInfo info, IEffectEnvironment environment, IImagingFactory imaging)
    {
        rawWorkingSpace = !UsesAutomaticScRgb(environment.Document.PixelFormat, environment.Document.ColorContext, imaging);
        DisplayP3 = UsesDisplayP3(environment, imaging) ? 1 : 0;
        info.ColorContext = rawWorkingSpace ? GpuEffectColorContext.WorkingSpace : GpuEffectColorContext.ScRgb;
        info.InputAlphaMode = info.OutputAlphaMode = GpuEffectAlphaMode.Straight;
    }

    internal static bool UsesAutomaticScRgb(PixelFormat format, IColorContext profile, IImagingFactory imaging)
    {
        using var srgb = imaging.CreateColorContext(KnownColorSpace.Srgb);
        using var p3 = imaging.CreateColorContext(KnownColorSpace.DisplayP3);
        using var linear = imaging.CreateColorContext(KnownColorSpace.ScRgb);
        return format == PixelFormats.Bgra32 && (profile.Equals(srgb) || profile.Equals(p3) || profile.Equals(linear));
    }

    internal IDeviceImage CreateOutput(IDeviceContext dc, IDeviceImage source, IEffectEnvironment environment,
        IImagingFactory imaging, Guid id, bool identity, Action<IDeviceEffect> prepare)
    {
        Dispose();
        if (identity) return source.CreateRef();
        try
        {
            shader = dc.CreateEffect(id);
            prepare(shader);
            if (!rawWorkingSpace)
            {
                shader.SetInput(0, source);
                return shader.CreateRef();
            }
            using var linear = imaging.CreateColorContext(KnownColorSpace.ScRgb);
            using var linearGpu = dc.CreateColorContext(linear);
            using var workingGpu = dc.CreateColorContext(environment.Document.ColorContext);
            using var input = new ColorManagementEffect(dc, source, workingGpu, linearGpu,
                ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
            input.Properties.Precision.SetValue(BufferPrecision.Float32);
            shader.SetInput(0, input);
            using var output = new ColorManagementEffect(dc, shader, linearGpu, workingGpu,
                ColorManagementAlphaMode.Straight, ColorManagementQuality.Best);
            output.Properties.Precision.SetValue(BufferPrecision.Float32);
            return output.CreateRef();
        }
        catch { Dispose(); throw; }
    }

    internal static InspectTokenAction Inspect(bool before, bool after) => before || after
        ? InspectTokenAction.RecreateOutput : InspectTokenAction.UpdateOutput;
    public void Dispose() { shader?.Dispose(); shader = null; }
}
