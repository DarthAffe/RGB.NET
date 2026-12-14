using BenchmarkDotNet.Attributes;
using HPPH;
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

    private readonly ColorBGRA[] _bgra = new ColorBGRA[COUNT];
    private readonly ColorRGB[] _rgb = new ColorRGB[COUNT];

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
    public void Constructor()
    {
        for (int i = 0; i < COUNT; i++)
            _result[i] = new Color(_foreground[i].A, _foreground[i].R, _foreground[i].G, _foreground[i].B);
    }

    [Benchmark]
    public void FromRgb()
    {
        for (int i = 0; i < COUNT; i++)
            _result[i] = Color.FromRgb((byte)i, (byte)(i * 3), (byte)(i * 7));
    }

    // A moved rainbow, partly outside of [0..360)
    [Benchmark]
    public void FromHsv()
    {
        for (int i = 0; i < COUNT; i++)
            _result[i] = Color.FromHsv(-180 + (i * 0.9f), 1, 1);
    }

    [Benchmark]
    public void Blend()
    {
        for (int i = 0; i < COUNT; i++)
            _result[i] = Color.Blend(_background[i], _foreground[i]);
    }

    [Benchmark]
    public void ToColorBGRA()
    {
        for (int i = 0; i < COUNT; i++)
            _bgra[i] = _background[i].ToColorBGRA();
    }

    [Benchmark]
    public void ColorSpanToColorBGRA() => _background.ToColorBGRA(_bgra);

    [Benchmark]
    public void ColorSpanToColorRGB() => _background.ToColor(_rgb);

    [Benchmark]
    public void ColorSpanMultiply()
    {
        _background.CopyTo(_result, 0);
        _result.Multiply(0.5f);
    }

    #endregion
}
