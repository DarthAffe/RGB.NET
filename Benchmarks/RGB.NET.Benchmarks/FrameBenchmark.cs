using System;
using System.Linq;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;
using RGB.NET.Layout;
using RGB.NET.Rendering;

namespace RGB.NET.Benchmarks;

/// <summary>
/// One <see cref="RGBSurface.Update"/> on Debug devices, with stub renderers or LED groups from RGB.NET.Rendering.
/// </summary>
/// <remarks>
/// The devices are written by their update loop like real ones, the benchmark measures the frame thread.
/// </remarks>
[MemoryDiagnoser]
public class FrameBenchmark
{
    #region Constants

    private const int LED_COUNT = 100;

    private static readonly DeviceLayout LAYOUT = new()
                                                  {
                                                      Leds = [.. Enumerable.Range(0, LED_COUNT).Select(i => new LedLayout { Id = $"Custom{i + 1}", X = i * 10, Width = 10, Height = 10 })]
                                                  };

    #endregion

    #region Properties & Fields

    private RGBSurface _surface = null!;

    [Params(1, 10, 50)]
    public int DeviceCount { get; set; }

    #endregion

    #region Methods

    private void Setup(Action<RGBSurface>? configure)
    {
        _surface = new RGBSurface();

        // recording allocates on every write
        DebugDeviceProvider provider = new(new DebugProviderOptions { RecordWrites = false });
        for (int i = 0; i < DeviceCount; i++)
            provider.SimulateArrive(LAYOUT, $"frame{i}");

        _surface.AddProviderAsync(provider, options => options.OwnsProvider = true).GetAwaiter().GetResult();

        _surface.AlignDevices();
        configure?.Invoke(_surface);

        // the first frame sends everything, the benchmark measures the steady state
        _surface.Update();
    }

    [GlobalSetup(Target = nameof(Static))]
    public void SetupStatic() => Setup(null);

    [GlobalSetup(Target = nameof(Solid))]
    public void SetupSolid() => Setup(surface => surface.AddRenderer(new SolidRenderer()));

    [GlobalSetup(Target = nameof(AllChange))]
    public void SetupAllChange() => Setup(surface => surface.AddRenderer(new AlternatingRenderer()));

    [GlobalSetup(Target = nameof(SolidGroup))]
    public void SetupSolidGroup() => Setup(surface =>
    {
        _ = new SurfaceLedGroup(surface) { Brush = new SolidColorBrush(Color.FromRgb(255, 0, 0)) };
    });

    [GlobalSetup(Target = nameof(Gradient))]
    public void SetupGradient() => Setup(surface =>
    {
        _ = new SurfaceLedGroup(surface) { Brush = new TextureBrush(CreateMovingGradient()) };
    });

    [GlobalSetup(Target = nameof(LayeredGroups))]
    public void SetupLayeredGroups() => Setup(surface =>
    {
        Rectangle boundary = surface.Boundary;

        _ = new SurfaceLedGroup(surface) { Brush = new SolidColorBrush(Color.FromRgb(0, 0, 255)), ZIndex = 0 };
        _ = new RectangleLedGroup(surface, new Rectangle(boundary.Location, new Size(boundary.Size.Width / 2, boundary.Size.Height))) { Brush = new TextureBrush(CreateMovingGradient()), ZIndex = 1 };
        _ = new RectangleLedGroup(surface, new Rectangle(new Point(boundary.Size.Width / 3, 0), new Size(boundary.Size.Width / 3, boundary.Size.Height))) { Brush = new SolidColorBrush(new Color(0.5f, 1, 1, 1)), ZIndex = 2 };
    });

    private static LinearGradientTexture CreateMovingGradient()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator());
        return new LinearGradientTexture(gradient);
    }

    [GlobalCleanup]
    public void Cleanup() => _surface.Dispose();

    [Benchmark]
    public void Static() => _surface.Update();

    [Benchmark]
    public void Solid() => _surface.Update();

    [Benchmark]
    public void AllChange() => _surface.Update();

    [Benchmark]
    public void SolidGroup() => _surface.Update();

    [Benchmark]
    public void Gradient() => _surface.Update();

    [Benchmark]
    public void LayeredGroups() => _surface.Update();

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
