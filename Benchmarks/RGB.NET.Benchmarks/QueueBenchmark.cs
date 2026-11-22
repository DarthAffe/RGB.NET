using BenchmarkDotNet.Attributes;
using RGB.NET.Benchmarks.Devices;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class QueueBenchmark
{
    #region Constants

    private const int SLOTS = 1000;

    #endregion

    #region Properties & Fields

    private BenchmarkUpdateQueue _queue = null!;
    private (object key, Color color)[] _data = [];
    private int _frame;

    [Params(1, 10, 100)]
    public int DirtyPercent { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _queue = new BenchmarkUpdateQueue();
        _data = new (object, Color)[(SLOTS * DirtyPercent) / 100];
    }

    [GlobalCleanup]
    public void Cleanup() => _queue.Dispose();

    [Benchmark]
    public void StageAndTake()
    {
        _frame++;

        // the key is boxed here, like AbstractRGBDevice.GetUpdateData does it every frame
        for (int i = 0; i < _data.Length; i++)
            _data[i] = (LedId.Custom1 + i, new Color((byte)_frame, (byte)0, (byte)0));

        _queue.SetData(_data);
        _queue.Take();
    }

    #endregion
}
