using ComputeSharp;
using ComputeSharp.D2D1;
using ComputeSharp.D2D1.Interop;
using OkCurves.Core;
using PaintDotNet.Direct2D1;
using PaintDotNet.ComponentModel;
using PaintDotNet.Interop;
using System.Runtime.InteropServices;

namespace OkCurves;

// Native resource manager is explicitly released with the device resource graph.
// Exact piecewise coefficients retain narrow segments that a plain LUT loses.
internal sealed unsafe class CurveTexture : IDisposable
{
    private nint manager;
    private IObjectRef? reference;
    private readonly CurvesSettings settings;
    internal bool Matches(CurvesSettings value) => settings.Map == value.Map && settings.First == value.First && settings.Second == value.Second;
    internal CurveTexture(CurvesSettings settings)
    {
        settings.Validate(); this.settings = settings;
        var data = new List<float4>();
        Add(settings.First, MapInfo.For(settings.Map).Periodic); Add(settings.Second, false);
        void Add(Curve curve, bool periodic)
        {
            var evaluator = new CurveEvaluator(curve, periodic);
            for (int i = 0; i + 1 < curve.Points.Length; i++)
            {
                var a = curve.Points[i]; var b = curve.Points[i + 1]; double h = b.X - a.X;
                double m0 = evaluator.Tangent(i) * h, m1 = evaluator.Tangent(i + 1) * h;
                bool linear = curve.Interpolation == CurveInterpolation.Linear;
                data.Add(new((float)a.X, (float)(1 / h), linear ? 0 : (float)(2 * (a.Y - b.Y) + m0 + m1), linear ? 0 : (float)(3 * (b.Y - a.Y) - 2 * m0 - m1)));
                data.Add(new(linear ? (float)(b.Y - a.Y) : (float)m0, (float)a.Y, 0, 0));
            }
        }
        void* pointer = null;
        D2D1ResourceTextureManager.Create(&pointer); manager = (nint)pointer;
        try
        {
            var array = data.ToArray();
            D2D1ResourceTextureManager.Initialize(pointer, Guid.NewGuid(), [(uint)array.Length],
                D2D1BufferPrecision.Float32, D2D1ChannelDepth.Four, D2D1Filter.MinMagMipPoint,
                [D2D1ExtendMode.Clamp], MemoryMarshal.AsBytes(array.AsSpan()), []);
            reference = new ResourceQuery(manager).CreateObjectRef();
        }
        catch { Dispose(); throw; }
    }
    internal void Attach(IDeviceEffect effect) => effect.SetValueRef((int)D2D1PixelShaderEffectProperty.ResourceTextureManager0, DeviceEffectPropertyType.IObjectRef, reference!);
    public void Dispose()
    {
        reference?.Dispose(); reference = null;
        if (manager != 0) { Marshal.Release(manager); manager = 0; }
    }
    private sealed class ResourceQuery(nint manager) : ICustomQueryInterface
    {
        public CustomQueryInterfaceResult GetInterface(ref Guid iid, out nint pointer) =>
            Marshal.QueryInterface(manager, in iid, out pointer) >= 0 ? CustomQueryInterfaceResult.Handled : CustomQueryInterfaceResult.Failed;
    }
}
