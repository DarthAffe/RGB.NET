using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class SamplerTest
{
    // Widths around the vector sizes
    private static readonly int[] WIDTHS = [1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 33];

    [TestMethod]
    public void ColorSamplerMatchesReference()
    {
        Random random = new(1872);
        foreach (int width in WIDTHS)
            for (int height = 1; height <= 3; height++)
                for (int x = 0; x <= 1; x++)
                {
                    // The region ends at the last pixel of the data
                    int stride = width + x;
                    int y = 1;
                    Color[] data = new Color[(height + 1) * stride];
                    for (int i = 0; i < data.Length; i++)
                        data[i] = new Color(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());

                    Color result = new AverageColorSampler().Sample(new SamplerInfo<Color>(x, y, width, height, stride, data));

                    double a = 0, r = 0, g = 0, b = 0;
                    for (int row = y; row < (y + height); row++)
                        for (int column = x; column < (x + width); column++)
                        {
                            Color color = data[(row * stride) + column];
                            (a, r, g, b) = (a + color.A, r + (color.R * color.A), g + (color.G * color.A), b + (color.B * color.A));
                        }

                    int count = width * height;
                    ColorAssert.AreClose(new Color((float)(a / count), (float)(r / a), (float)(g / a), (float)(b / a)), result, 1E-5f);
                }
    }

    [TestMethod]
    public void TransparentPixelsDoNotDarkenTheAverage()
    {
        Color red = new(1f, 1, 0, 0);
        foreach (int width in WIDTHS)
        {
            Color[] data = new Color[width * 2];
            Array.Fill(data, red, 0, width);

            Assert.AreEqual(new Color(0.5f, 1, 0, 0), new AverageColorSampler().Sample(new SamplerInfo<Color>(0, 0, width, 2, width, data)), $"width {width}");
        }
    }

    [TestMethod]
    public void OpaqueColorsAreAveragedByComponent()
    {
        Color[] data = [new(1f, 1, 0, 0), new(1f, 0, 0, 1), new(1f, 1, 1, 0), new(1f, 0, 1, 0)];

        Assert.AreEqual(new Color(1f, 0.5f, 0.5f, 0.25f), new AverageColorSampler().Sample(new SamplerInfo<Color>(0, 0, 4, 1, 4, data)));
    }

    [TestMethod]
    public void FullyTransparentPixelsAreTransparent()
        => Assert.AreEqual(Color.Transparent, new AverageColorSampler().Sample(new SamplerInfo<Color>(0, 0, 3, 1, 3, [new Color(0f, 1, 0, 0), new Color(0f, 0, 1, 0), new Color(0f, 0, 0, 1)])));

    [TestMethod]
    public void EmptyRegionIsTransparent()
        => Assert.AreEqual(Color.Transparent, new AverageColorSampler().Sample(new SamplerInfo<Color>(0, 0, 0, 0, 1, [new Color(1f, 1, 1, 1)])));
}
