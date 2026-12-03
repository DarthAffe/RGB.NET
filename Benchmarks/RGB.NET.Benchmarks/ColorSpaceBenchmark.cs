using System;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class ColorSpaceBenchmark
{
    #region Constants

    private const int COUNT = 1000;

    #endregion

    #region Properties & Fields

    private readonly Color[] _colors = new Color[COUNT];
    private readonly (float, float, float)[] _hsv = new (float, float, float)[COUNT];
    private readonly (float, float, float)[] _xyz = new (float, float, float)[COUNT];
    private readonly (float, float, float)[] _lab = new (float, float, float)[COUNT];
    private readonly (float, float, float)[] _hcl = new (float, float, float)[COUNT];
    private readonly (float, float, float)[] _components = new (float, float, float)[COUNT];
    private readonly Color[] _results = new Color[COUNT];
    private readonly double[] _distances = new double[COUNT];

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        Random random = new(42);
        for (int i = 0; i < COUNT; i++)
        {
            Color color = new(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());
            _colors[i] = color;
            _hsv[i] = color.Hsv;
            _xyz[i] = color.Xyz;
            _lab[i] = color.Lab;
            _hcl[i] = color.Hcl;
        }
    }

    [Benchmark]
    public void Hsv()
    {
        for (int i = 0; i < COUNT; i++)
            _components[i] = _colors[i].Hsv;
    }

    [Benchmark]
    public void Xyz()
    {
        for (int i = 0; i < COUNT; i++)
            _components[i] = _colors[i].Xyz;
    }

    [Benchmark]
    public void FromXyz()
    {
        for (int i = 0; i < COUNT; i++)
        {
            (float x, float y, float z) = _xyz[i];
            _results[i] = Color.FromXyz(x, y, z);
        }
    }

    [Benchmark]
    public void Lab()
    {
        for (int i = 0; i < COUNT; i++)
            _components[i] = _colors[i].Lab;
    }

    [Benchmark]
    public void FromLab()
    {
        for (int i = 0; i < COUNT; i++)
        {
            (float l, float a, float b) = _lab[i];
            _results[i] = Color.FromLab(l, a, b);
        }
    }

    [Benchmark]
    public void Hcl()
    {
        for (int i = 0; i < COUNT; i++)
            _components[i] = _colors[i].Hcl;
    }

    [Benchmark]
    public void FromHcl()
    {
        for (int i = 0; i < COUNT; i++)
        {
            (float h, float c, float l) = _hcl[i];
            _results[i] = Color.FromHcl(h, c, l);
        }
    }

    // Round trip through HSV, as every HSV manipulation does
    [Benchmark]
    public void WithHue()
    {
        for (int i = 0; i < COUNT; i++)
            _results[i] = _colors[i].WithHue(_hsv[i].Item1 + 90);
    }

    [Benchmark]
    public void DistanceTo()
    {
        for (int i = 1; i < COUNT; i++)
            _distances[i] = _colors[i].DistanceTo(_colors[i - 1]);
    }

    [Benchmark]
    public void AddRgb()
    {
        for (int i = 0; i < COUNT; i++)
            _results[i] = _colors[i].AddRgb(0.1f, -0.2f, 0.3f);
    }

    [Benchmark]
    public void WithAlpha()
    {
        for (int i = 0; i < COUNT; i++)
            _results[i] = _colors[i].WithAlpha(0.5f);
    }

    #endregion
}
