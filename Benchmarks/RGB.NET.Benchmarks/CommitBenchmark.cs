using System;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class CommitBenchmark
{
    #region Properties & Fields

    private BenchmarkDevice _device = null!;

    private Color[] _colorsA = [];
    private Color[] _colorsB = [];
    private bool _toggle;

    [Params(100, 1000)]
    public int LedCount { get; set; }

    [Params(true, false)]
    public bool CompositeOverBlack { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _device = BenchmarkDevice.Create(LedCount, "commit");
        _colorsA = new Color[LedCount];
        _colorsB = new Color[LedCount];
        for (int i = 0; i < LedCount; i++)
        {
            _colorsA[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _colorsB[i] = Color.FromRgb((byte)(i * 3), (byte)i, (byte)(i * 2));
        }

        _device.Submit(_colorsA);
        _device.Commit(false, CompositeOverBlack);
    }

    [GlobalSetup(Target = nameof(AllChangeWithCorrection))]
    public void SetupWithCorrection()
    {
        Setup();
        _device.ColorCorrections.Add(new HalfBrightness());
    }

    [GlobalCleanup]
    public void Cleanup() => _device.Dispose();

    [Benchmark]
    public void Static() => _device.Commit(false, CompositeOverBlack);

    [Benchmark]
    public void AllChange()
    {
        _toggle = !_toggle;
        _device.Submit(_toggle ? _colorsB : _colorsA);
        _device.Commit(false, CompositeOverBlack);
    }

    [Benchmark]
    public void AllChangeWithCorrection() => AllChange();

    [Benchmark]
    public void Flush() => _device.Commit(true, CompositeOverBlack);

    #endregion

    private sealed class HalfBrightness : IColorCorrection
    {
        public void Apply(in ColorCorrectionContext context, Span<Color> colors) => colors.Multiply(0.5f);
    }
}
