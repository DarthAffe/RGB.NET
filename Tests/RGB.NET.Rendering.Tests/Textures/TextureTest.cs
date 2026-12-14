using System;
using System.Collections.Generic;
using HPPH;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class TextureTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color GREEN = new(1f, 0, 1, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);
    private static readonly Color WHITE = new(1f, 1, 1, 1);

    // 2x2: red, green / blue, white
    private static PixelTexture CreateColorTexture() => new(2, 2, [RED, GREEN, BLUE, WHITE]);

    [TestMethod]
    public void AreasCoveringMorePixelsAreAveraged()
    {
        PixelTexture texture = CreateColorTexture();

        ColorAssert.AreClose(new Color(1, 0.5f, 0.5f, 0.5f), texture.Sample(new Rectangle(0, 0, 1, 1)));
        ColorAssert.AreClose(new Color(1, 0.5f, 0.5f, 0), texture.Sample(new Rectangle(0, 0, 1, 0.5f)));
    }

    [TestMethod]
    public void SinglePixelIsReadDirectly()
    {
        PixelTexture texture = CreateColorTexture();

        Assert.AreEqual(GREEN, texture.Sample(new Rectangle(0.5f, 0, 0.5f, 0.5f)));
        Assert.AreEqual(BLUE, texture.Sample(new Rectangle(0, 0.5f, 0.5f, 0.5f)));
    }

    [TestMethod]
    public void AreasAreClampedToTheTexture()
    {
        PixelTexture texture = CreateColorTexture();

        Assert.AreEqual(WHITE, texture.Sample(new Rectangle(0.75f, 0.75f, 1, 1)));
        Assert.AreEqual(RED, texture.Sample(new Rectangle(-1, -1, 1.25f, 1.25f)));
    }

    [TestMethod]
    public void EmptyAreaSamplesOnePixel()
        => Assert.AreEqual(BLUE, CreateColorTexture().Sample(new Rectangle(0.25f, 0.75f, 0, 0)));

    [TestMethod]
    public void StrideSkipsPadding()
    {
        StridedTexture texture = new(2, 2, 3, [RED, GREEN, Color.Transparent, BLUE, WHITE]);

        Assert.AreEqual(BLUE, texture.Sample(new Rectangle(0, 0.5f, 0.5f, 0.5f)));
        ColorAssert.AreClose(new Color(1, 0.5f, 0.5f, 0.5f), texture.Sample(new Rectangle(0, 0, 1, 1)));
    }

    [TestMethod]
    public void SpanSampleMatchesSingleSamples()
    {
        PixelTexture texture = CreateColorTexture();
        Rectangle[] areas = [new(0, 0, 0.5f, 0.5f), new(0, 0, 1, 1), new(0.5f, 0.5f, 0.5f, 0.5f)];
        Color[] results = new Color[4];

        texture.Sample(areas, results);

        for (int i = 0; i < areas.Length; i++)
            Assert.AreEqual(texture.Sample(areas[i]), results[i]);
        Assert.AreEqual(default, results[3]);
        Assert.ThrowsExactly<ArgumentException>(() => texture.Sample(areas, new Color[2]));
    }

    [TestMethod]
    public void EmptyTextureIsTransparent()
    {
        PixelTexture texture = new(0, 0, []);
        Color[] results = [RED];

        texture.Sample([new Rectangle(0, 0, 1, 1)], results);

        Assert.AreEqual(Color.Transparent, texture.Sample(new Rectangle(0, 0, 1, 1)));
        Assert.AreEqual(Color.Transparent, results[0]);
    }

    [TestMethod]
    public void InvalidDataThrows()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PixelTexture(2, 2, new Color[3]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PixelTexture(-1, 1, []));
    }

    [TestMethod]
    public void ImageTextureReadsEveryColorFormat()
    {
        Color expected = Color.FromArgb(128, 10, 20, 30);

        Assert.AreEqual(Color.FromRgb(10, 20, 30), Sample(Image<ColorRGB>.Create([new ColorRGB(10, 20, 30)], 1, 1)));
        Assert.AreEqual(Color.FromRgb(10, 20, 30), Sample(Image<ColorBGR>.Create([new ColorBGR(30, 20, 10)], 1, 1)));
        Assert.AreEqual(expected, Sample(Image<ColorBGRA>.Create([new ColorBGRA(30, 20, 10, 128)], 1, 1)));
        Assert.AreEqual(expected, Sample(Image<ColorARGB>.Create([new ColorARGB(128, 10, 20, 30)], 1, 1)));

        static Color Sample(IImage image) => new ImageTexture(image).Sample(new Rectangle(0, 0, 1, 1));
    }

    [TestMethod]
    public void ImageTextureReadsWrappedBytesWithStride()
    {
        // 2x2 BGRA with 4 bytes of padding per row
        byte[] data = [30, 20, 10, 255, 0, 0, 255, 255, 9, 9, 9, 9,
                       255, 0, 0, 255, 255, 255, 255, 128, 9, 9, 9, 9];
        ImageTexture texture = new(Image<ColorBGRA>.Wrap(data, 2, 2, 12));

        Assert.AreEqual(Color.FromRgb(10, 20, 30), texture.Sample(new Rectangle(0, 0, 0.5f, 0.5f)));
        Assert.AreEqual(Color.FromArgb(255, 255, 0, 0), texture.Sample(new Rectangle(0.5f, 0, 0.5f, 0.5f)));
        Assert.AreEqual(Color.FromArgb(128, 255, 255, 255), texture.Sample(new Rectangle(0.5f, 0.5f, 0.5f, 0.5f)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(11)]
    [DataRow(33)]
    public void ImageTextureAveragesRegions(int width)
    {
        Random random = new(1872);
        ColorRGB[] pixels = new ColorRGB[width * 3];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new ColorRGB((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));

        ImageTexture texture = new(Image<ColorRGB>.Create(pixels, width, 3));

        // The last two rows
        double r = 0, g = 0, b = 0;
        for (int i = width; i < pixels.Length; i++)
            (r, g, b) = (r + pixels[i].R, g + pixels[i].G, b + pixels[i].B);

        int count = width * 2;
        Color expected = Color.FromScRgb((float)(r / count / 255), (float)(g / count / 255), (float)(b / count / 255));
        ColorAssert.AreClose(expected, texture.Sample(new Rectangle(0, 1 / 3.0f, 1, 2 / 3.0f)), 1 / 255.0f);
    }

    [TestMethod]
    public void ImageTextureFollowsTheImage()
    {
        ImageTexture texture = new(Image<ColorRGB>.Create([new ColorRGB(255, 0, 0), new ColorRGB(0, 255, 0), new ColorRGB(0, 0, 255), new ColorRGB(255, 255, 255)], 2, 2));
        Assert.AreEqual(new Size(2, 2), texture.Size);
        Assert.AreEqual(GREEN, texture.Sample(new Rectangle(0.5f, 0, 0.5f, 0.5f)));

        texture.Image = Image<ColorRGB>.Create([new ColorRGB(0, 0, 255)], 1, 1);
        Assert.AreEqual(new Size(1, 1), texture.Size);
        Assert.AreEqual(BLUE, texture.Sample(new Rectangle(0, 0, 1, 1)));
    }

    [TestMethod]
    public void ImageTextureSpanSampleMatchesSingleSamples()
    {
        Random random = new(1872);
        ColorBGRA[] pixels = new ColorBGRA[17 * 9];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new ColorBGRA((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));

        ImageTexture texture = new(Image<ColorBGRA>.Create(pixels, 17, 9));
        Rectangle[] areas = [new(0, 0, 1, 1), new(0.1f, 0.2f, 0.3f, 0.4f), new(0.5f, 0.5f, 0.5f, 0.5f), new(0.99f, 0.99f, 0.01f, 0.01f)];
        Color[] results = new Color[5];

        texture.Sample(areas, results);

        for (int i = 0; i < areas.Length; i++)
            Assert.AreEqual(texture.Sample(areas[i]), results[i]);
        Assert.AreEqual(default, results[4]);
        Assert.ThrowsExactly<ArgumentException>(() => texture.Sample(areas, new Color[3]));
    }

    [TestMethod]
    public void EmptyImageTextureIsTransparent()
    {
        ImageTexture texture = new(Image<ColorRGB>.Create([], 0, 0));
        Color[] results = [RED, RED];

        texture.Sample([new Rectangle(0, 0, 1, 1)], results);

        Assert.AreEqual(Color.Transparent, texture.Sample(new Rectangle(0, 0, 1, 1)));
        Assert.AreEqual(Color.Transparent, results[0]);
        Assert.AreEqual(RED, results[1]);
    }

    [TestMethod]
    public void ImageTextureNotifiesImageAndSizeChanges()
    {
        IImage image = Image<ColorRGB>.Create([new ColorRGB(255, 0, 0), new ColorRGB(0, 0, 255)], 2, 1);
        ImageTexture texture = new(image);
        List<string> changes = [];
        texture.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        texture.Image = image;
        Assert.IsEmpty(changes);

        texture.Image = Image<ColorRGB>.Create([new ColorRGB(0, 255, 0), new ColorRGB(0, 0, 255)], 2, 1);
        CollectionAssert.AreEqual(new[] { nameof(ImageTexture.Image) }, changes);

        changes.Clear();
        texture.Image = Image<ColorRGB>.Create([new ColorRGB(0, 255, 0)], 1, 1);
        CollectionAssert.AreEqual(new[] { nameof(ImageTexture.Image), nameof(ImageTexture.Size) }, changes);
    }

    [TestMethod]
    public void PixelTextureNotifiesSamplerChanges()
    {
        PixelTexture texture = CreateColorTexture();
        List<string> changes = [];
        texture.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        texture.Sampler = texture.Sampler;
        Assert.IsEmpty(changes);

        texture.Sampler = new AverageColorSampler();
        CollectionAssert.AreEqual(new[] { nameof(PixelTexture.Sampler) }, changes);
    }

    [TestMethod]
    public void DefaultSpanSampleLoops()
    {
        ITexture texture = new HalfTexture();
        Color[] results = new Color[2];

        texture.Sample([new Rectangle(0, 0, 0.5f, 1), new Rectangle(0.5f, 0, 0.5f, 1)], results);

        CollectionAssert.AreEqual(new[] { RED, BLUE }, results);
        Assert.ThrowsExactly<ArgumentException>(() => texture.Sample([new Rectangle(0, 0, 1, 1)], []));
    }

    private sealed class StridedTexture(int width, int height, int stride, Color[] data) : PixelTexture<Color>(width, height, new AverageColorSampler(), stride)
    {
        protected override ReadOnlySpan<Color> Data => data;

        protected override Color GetColor(Color pixel) => pixel;
    }

    // Only implements the single sample: red on the left half, blue on the right
    private sealed class HalfTexture : ITexture
    {
        public Color Sample(in Rectangle normalizedArea) => normalizedArea.Location.X < 0.5f ? RED : BLUE;
    }
}
