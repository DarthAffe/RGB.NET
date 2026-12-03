using System;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Rendering;

namespace RGB.NET.Benchmarks;

/// <summary>
/// Samples a <see cref="NoiseTexture"/> with 3 octaves for a grid of areas, one area at a time or all at once.
/// </summary>
[MemoryDiagnoser]
public class NoiseBenchmark
{
    #region Constants

    private const int COLUMNS = 50;
    private const int ROWS = 20;

    #endregion

    #region Properties & Fields

    private NoiseTexture _texture = null!;
    private Rectangle[] _areas = [];
    private Color[] _results = [];

    [Params("Value", "Perlin")]
    public string Noise { get; set; } = "";

    [Params("Linear", "Rainbow")]
    public string Gradient { get; set; } = "";

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        IGradient gradient = Gradient == "Linear"
                                 ? new LinearGradient(new GradientStop(0, Color.FromRgb(255, 0, 0)), new GradientStop(0.25f, Color.FromRgb(255, 255, 0)),
                                                      new GradientStop(0.5f, Color.FromRgb(0, 255, 0)), new GradientStop(0.75f, Color.FromRgb(0, 0, 255)),
                                                      new GradientStop(1, Color.FromRgb(255, 0, 255)))
                                 : new RainbowGradient();
        INoise noise = Noise == "Value" ? new ValueNoise() : new PerlinNoise();

        _texture = new NoiseTexture(gradient, noise) { Scale = new Scale(10, 4) };
        _texture.Advance(new FrameTime(1, TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(2.5)));

        _areas = new Rectangle[COLUMNS * ROWS];
        for (int y = 0; y < ROWS; y++)
            for (int x = 0; x < COLUMNS; x++)
                _areas[(y * COLUMNS) + x] = new Rectangle(x / (float)COLUMNS, y / (float)ROWS, 1.0f / COLUMNS, 1.0f / ROWS);

        _results = new Color[_areas.Length];

        // Both paths have to draw the same colors, or the comparison is meaningless
        Span();
        for (int i = 0; i < _areas.Length; i++)
            if (_texture.Sample(_areas[i]) != _results[i])
                throw new InvalidOperationException($"Single and span sampling differ at area {i}.");
    }

    [Benchmark(Baseline = true)]
    public void Single()
    {
        for (int i = 0; i < _areas.Length; i++)
            _results[i] = _texture.Sample(_areas[i]);
    }

    [Benchmark]
    public void Span() => ((ITexture)_texture).Sample(_areas, _results);

    #endregion
}
