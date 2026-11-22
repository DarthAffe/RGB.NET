using System;
using BenchmarkDotNet.Attributes;
using HPPH;
using RGB.NET.Core;
using RGB.NET.Presets.Textures;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class SamplerBenchmark
{
    #region Constants

    private const int WIDTH = 1920;
    private const int HEIGHT = 1080;
    private const int REGIONS_PER_AXIS = 10;

    #endregion

    #region Properties & Fields

    private BytePixelTexture _byteTexture = null!;
    private ImageTexture _imageTexture = null!;
    private Rectangle[] _regions = [];

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        Random random = new(42);

        byte[] rgb = new byte[WIDTH * HEIGHT * 3];
        random.NextBytes(rgb);
        _byteTexture = new BytePixelTexture(WIDTH, HEIGHT, rgb);

        byte[] bgra = new byte[WIDTH * HEIGHT * 4];
        random.NextBytes(bgra);
        _imageTexture = new ImageTexture(Image<ColorBGRA>.Create(bgra, WIDTH, HEIGHT, WIDTH * 4));

        _regions = new Rectangle[REGIONS_PER_AXIS * REGIONS_PER_AXIS];
        for (int y = 0; y < REGIONS_PER_AXIS; y++)
            for (int x = 0; x < REGIONS_PER_AXIS; x++)
                _regions[(y * REGIONS_PER_AXIS) + x] = new Rectangle(x / (float)REGIONS_PER_AXIS, y / (float)REGIONS_PER_AXIS, 1f / REGIONS_PER_AXIS, 1f / REGIONS_PER_AXIS);
    }

    [Benchmark]
    public Color SampleByteTexture()
    {
        Color last = default;
        foreach (Rectangle region in _regions)
            last = _byteTexture[region];
        return last;
    }

    [Benchmark]
    public Color SampleImageTexture()
    {
        Color last = default;
        foreach (Rectangle region in _regions)
            last = _imageTexture[region];
        return last;
    }

    #endregion
}
