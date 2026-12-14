using System;
using BenchmarkDotNet.Attributes;
using HPPH;
using RGB.NET.Core;
using RGB.NET.Rendering;

namespace RGB.NET.Benchmarks;

/// <summary>
/// Samples a full HD image texture for a grid of areas, like a brush drawing a screen capture on the LEDs of a group.
/// </summary>
[MemoryDiagnoser]
public class ImageTextureBenchmark
{
    #region Constants

    private const int WIDTH = 1920;
    private const int HEIGHT = 1080;
    private const int COLUMNS = 50;
    private const int ROWS = 20;

    #endregion

    #region Properties & Fields

    private ITexture _texture = null!;
    private Rectangle[] _areas = [];
    private Color[] _results = [];

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        Random random = new(1872);
        byte[] data = new byte[WIDTH * HEIGHT * 4];
        random.NextBytes(data);

        _texture = new ImageTexture(Image<ColorBGRA>.Wrap(data, WIDTH, HEIGHT, WIDTH * 4));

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
