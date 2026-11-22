using BenchmarkDotNet.Attributes;
using RGB.NET.Benchmarks.Devices;
using RGB.NET.Core;
using RGB.NET.Presets.Decorators;
using RGB.NET.Presets.Groups;
using RGB.NET.Presets.Textures;
using RGB.NET.Presets.Textures.Gradients;

namespace RGB.NET.Benchmarks;

public enum FrameScenario
{
    Static,
    Solid,
    Gradient,
    LayeredGroups,
    AllChange
}

[MemoryDiagnoser]
public class FrameBenchmark
{
    #region Constants

    private const int LEDS_PER_DEVICE = 100;

    #endregion

    #region Properties & Fields

    private RGBSurface _surface = null!;
    private SolidColorBrush? _solidBrush;
    private Led[] _leds = [];
    private int _frame;

    [Params(1, 10, 50)]
    public int Devices { get; set; }

    [ParamsAllValues]
    public FrameScenario Scenario { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _surface = new RGBSurface();
        for (int i = 0; i < Devices; i++)
            _surface.Attach(new BenchmarkDevice($"Benchmark {i}", LEDS_PER_DEVICE));
        _surface.AlignDevices();

        _leds = [.. _surface.Leds];
        Rectangle boundary = _surface.Boundary;

        switch (Scenario)
        {
            case FrameScenario.Static:
            case FrameScenario.Solid:
                _solidBrush = new SolidColorBrush(new Color(255, 0, 0));
                _ = new ListLedGroup(_surface, _leds) { Brush = _solidBrush };
                break;

            case FrameScenario.Gradient:
                _ = new ListLedGroup(_surface, _leds) { Brush = new TextureBrush(CreateMovingGradient()) };
                break;

            case FrameScenario.LayeredGroups:
                _ = new ListLedGroup(_surface, _leds) { Brush = new SolidColorBrush(new Color(0, 0, 255)), ZIndex = 0 };
                _ = new RectangleLedGroup(_surface, new Rectangle(boundary.Location, new Size(boundary.Size.Width / 2, boundary.Size.Height))) { Brush = new TextureBrush(CreateMovingGradient()), ZIndex = 1 };
                _ = new RectangleLedGroup(_surface, new Rectangle(new Point(boundary.Size.Width / 3, 0), new Size(boundary.Size.Width / 3, boundary.Size.Height))) { Brush = new SolidColorBrush(new Color(0.5f, 1f, 1f, 1f)), ZIndex = 2 };
                break;
        }

        _surface.Update(true);
    }

    private ITexture CreateMovingGradient()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(_surface));
        return new LinearGradientTexture(new Size(100, 100), gradient);
    }

    [GlobalCleanup]
    public void Cleanup() => _surface.Dispose();

    [Benchmark]
    public void Frame()
    {
        _frame++;

        switch (Scenario)
        {
            case FrameScenario.Solid:
                _solidBrush!.Color = ((_frame & 1) == 0) ?new Color(255, 0, 0) : new Color(0, 255, 0);
                break;

            case FrameScenario.AllChange:
                for (int i = 0; i < _leds.Length; i++)
                    _leds[i].Color = new Color((byte)(i + _frame), (byte)(i * 3), (byte)_frame);
                break;
        }

        _surface.Update();
    }

    #endregion
}
