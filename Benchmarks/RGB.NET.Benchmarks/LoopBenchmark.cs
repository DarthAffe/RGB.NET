using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Benchmarks;

/// <summary>
/// One frame of commits to devices sharing a running update loop, so every commit signals the loop.
/// </summary>
/// <remarks>
/// The loop writes on its own thread, the benchmark measures the committing thread.
/// </remarks>
[MemoryDiagnoser]
public class LoopBenchmark
{
    #region Constants

    private const int DEVICE_COUNT = 50;
    private const int LED_COUNT = 10;

    #endregion

    #region Properties & Fields

    private DeviceUpdateLoop _loop = null!;
    private BenchmarkDevice[] _devices = [];

    private Color[] _colorsA = [];
    private Color[] _colorsB = [];
    private bool _toggle;

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _loop = new DeviceUpdateLoop("Benchmark");

        _devices = new BenchmarkDevice[DEVICE_COUNT];
        for (int i = 0; i < _devices.Length; i++)
            _devices[i] = BenchmarkDevice.Create(LED_COUNT, $"loop{i}", _loop);

        _colorsA = new Color[LED_COUNT];
        _colorsB = new Color[LED_COUNT];
        for (int i = 0; i < LED_COUNT; i++)
        {
            _colorsA[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _colorsB[i] = Color.FromRgb((byte)(i * 3), (byte)i, (byte)(i * 2));
        }

        Frame();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (BenchmarkDevice device in _devices)
            device.Dispose();

        _loop.Dispose();
    }

    [Benchmark]
    public void Frame()
    {
        _toggle = !_toggle;
        Color[] colors = _toggle ? _colorsB : _colorsA;

        foreach (BenchmarkDevice device in _devices)
        {
            device.Submit(colors);
            device.Commit(false);
        }
    }

    #endregion
}
