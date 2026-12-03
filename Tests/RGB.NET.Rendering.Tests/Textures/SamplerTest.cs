using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class SamplerTest
{
    // widths around the vector sizes
    private static readonly int[] WIDTHS = [1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 33];

    [TestMethod]
    public void ColorSamplerMatchesReference()
    {
        Random random = new(1872);
        foreach (int width in WIDTHS)
            for (int height = 1; height <= 3; height++)
                for (int x = 0; x <= 1; x++)
                {
                    // the region ends at the last pixel of the data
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
                            (a, r, g, b) = (a + color.A, r + color.R, g + color.G, b + color.B);
                        }

                    int count = width * height;
                    ColorAssert.AreClose(new Color((float)(a / count), (float)(r / count), (float)(g / count), (float)(b / count)), result, 1E-5f);
                }
    }

    [TestMethod]
    public void EmptyRegionIsTransparent()
        => Assert.AreEqual(Color.Transparent, new AverageColorSampler().Sample(new SamplerInfo<Color>(0, 0, 0, 0, 1, [new Color(1f, 1, 1, 1)])));
}
