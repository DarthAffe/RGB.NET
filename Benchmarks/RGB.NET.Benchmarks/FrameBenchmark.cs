using BenchmarkDotNet.Attributes;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

/// <summary>
/// One <see cref="RGBSurface.Update"/> with stub renderers. Gradients and layered groups follow with RGB.NET.Rendering.
/// </summary>
[MemoryDiagnoser]
public class FrameBenchmark
{
    #region Constants

    private const int LED_COUNT = 100;

    #endregion

    #region Properties & Fields

    private RGBSurface _surface = null!;
    private BenchmarkDevice[] _devices = [];

    [Params(1, 10, 50)]
    public int DeviceCount { get; set; }

    #endregion

    #region Methods

    private void Setup(ISurfaceRenderer? renderer)
    {
        _surface = new RGBSurface();
        _devices = new BenchmarkDevice[DeviceCount];
        for (int i = 0; i < DeviceCount; i++)
        {
            _devices[i] = BenchmarkDevice.Create(LED_COUNT, $"frame{i}");
            _surface.Attach(_devices[i]);
        }

        if (renderer != null)
            _surface.AddRenderer(renderer);

        // the first frame sends everything, the benchmark measures the steady state
        _surface.Update();
    }

    [GlobalSetup(Target = nameof(Static))]
    public void SetupStatic() => Setup(null);

    [GlobalSetup(Target = nameof(Solid))]
    public void SetupSolid() => Setup(new SolidRenderer());

    [GlobalSetup(Target = nameof(AllChange))]
    public void SetupAllChange() => Setup(new AlternatingRenderer());

    [GlobalCleanup]
    public void Cleanup()
    {
        _surface.Dispose();
        foreach (BenchmarkDevice device in _devices)
            device.Dispose();
    }

    [Benchmark]
    public void Static() => _surface.Update();

    [Benchmark]
    public void Solid() => _surface.Update();

    [Benchmark]
    public void AllChange() => _surface.Update();

    #endregion

    #region Types

    private sealed class SolidRenderer : ISurfaceRenderer
    {
        private static readonly Color COLOR = Color.FromRgb(255, 0, 0);

        public int Order => 0;

        public void Render(in FrameContext context)
        {
            foreach (IRGBDevice device in context.Devices)
                context.GetColors(device).Fill(COLOR);
        }
    }

    private sealed class AlternatingRenderer : ISurfaceRenderer
    {
        private static readonly Color COLOR_A = Color.FromRgb(255, 0, 0);
        private static readonly Color COLOR_B = Color.FromRgb(0, 0, 255);

        public int Order => 0;

        public void Render(in FrameContext context)
        {
            Color color = (context.Time.FrameNumber % 2) == 0 ? COLOR_A : COLOR_B;
            foreach (IRGBDevice device in context.Devices)
                context.GetColors(device).Fill(color);
        }
    }

    #endregion
}
