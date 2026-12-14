using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Rendering;

namespace RGB.NET.Benchmarks;

/// <summary>
/// Samples a linear gradient texture for a grid of areas, like a brush rendering the LEDs of a group.
/// </summary>
[MemoryDiagnoser]
public class GradientBenchmark
{
    #region Constants

    private const int COLUMNS = 50;
    private const int ROWS = 20;

    #endregion

    #region Properties & Fields

    private ITexture _texture = null!;
    private Rectangle[] _areas = [];
    private Color[] _results = [];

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

        _texture = new LinearGradientTexture(gradient);

        _areas = new Rectangle[COLUMNS * ROWS];
        for (int y = 0; y < ROWS; y++)
            for (int x = 0; x < COLUMNS; x++)
                _areas[(y * COLUMNS) + x] = new Rectangle(x / (float)COLUMNS, y / (float)ROWS, 1.0f / COLUMNS, 1.0f / ROWS);

        _results = new Color[_areas.Length];
    }

    [Benchmark]
    public void Sample() => _texture.Sample(_areas, _results);

    #endregion
}
