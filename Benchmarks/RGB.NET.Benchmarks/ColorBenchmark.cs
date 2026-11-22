using BenchmarkDotNet.Attributes;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class ColorBenchmark
{
    #region Constants

    private const int COUNT = 1000;

    #endregion

    #region Properties & Fields

    private readonly Color[] _background = new Color[COUNT];
    private readonly Color[] _foreground = new Color[COUNT];
    private readonly Color[] _result = new Color[COUNT];
    private readonly uint[] _packed = new uint[COUNT];

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        for (int i = 0; i < COUNT; i++)
        {
            _background[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _foreground[i] = new Color((i % 100) / 100f, (i % 7) / 7f, (i % 11) / 11f, (i % 13) / 13f);
        }
    }

    [Benchmark]
    public void Blend()
    {
        for (int i = 0; i < COUNT; i++)
            _result[i] = Color.Blend(_background[i], _foreground[i]);
    }

    [Benchmark]
    public void ToBytes()
    {
        for (int i = 0; i < COUNT; i++)
        {
            Color color = _background[i];
            _packed[i] = ((uint)color.GetA() << 24) | ((uint)color.GetR() << 16) | ((uint)color.GetG() << 8) | color.GetB();
        }
    }

    #endregion
}
