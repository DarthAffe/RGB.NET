using BenchmarkDotNet.Attributes;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

/// <summary>
/// The write pass of the update loop for one device, run on the benchmark thread. The device just drops the colors.
/// </summary>
[MemoryDiagnoser]
public class ProcessBenchmark
{
    #region Properties & Fields

    private BenchmarkDevice _device = null!;

    private Color[] _colorsA = [];
    private Color[] _colorsB = [];
    private Color[] _colorsOneChanged = [];
    private bool _toggle;

    [Params(100, 1000)]
    public int LedCount { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _device = BenchmarkDevice.Create(LedCount, "process");
        _colorsA = new Color[LedCount];
        _colorsB = new Color[LedCount];
        for (int i = 0; i < LedCount; i++)
        {
            _colorsA[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _colorsB[i] = Color.FromRgb((byte)(i * 3), (byte)i, (byte)(i * 2));
        }

        _colorsOneChanged = [.. _colorsA];
        _colorsOneChanged[LedCount / 2] = _colorsB[LedCount / 2];

        _device.Submit(_colorsA);
        _device.Commit(false);
        _device.UpdateQueue.Process(false);
    }

    [GlobalCleanup]
    public void Cleanup() => _device.Dispose();

    // Only the write pass, every LED is pending
    [Benchmark]
    public void Flush()
    {
        _device.UpdateQueue.RequestFlush();
        _device.UpdateQueue.Process(false);
    }

    [Benchmark]
    public void AllChange()
    {
        _toggle = !_toggle;
        _device.Submit(_toggle ? _colorsB : _colorsA);
        _device.Commit(false);
        _device.UpdateQueue.Process(false);
    }

    [Benchmark]
    public void OneChange()
    {
        _toggle = !_toggle;
        _device.Submit(_toggle ? _colorsOneChanged : _colorsA);
        _device.Commit(false);
        _device.UpdateQueue.Process(false);
    }

    #endregion
}
