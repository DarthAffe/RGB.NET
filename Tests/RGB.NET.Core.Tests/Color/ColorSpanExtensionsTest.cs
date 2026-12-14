using System;
using System.Collections.Generic;
using HPPH;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class ColorSpanExtensionsTest
{
    #region Helper

    private static Core.Color[] CreateColors(int count)
    {
        Random random = new(42);
        Core.Color[] colors = new Core.Color[count];
        for (int i = 0; i < count; i++)
            colors[i] = new Core.Color(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());

        return colors;
    }

    // Values right at, below and above every rounding boundary, plus the special ones
    private static Core.Color[] CreateEdgeColors()
    {
        List<float> values = [0, 1, -0.0f, float.NaN, float.Epsilon, 1 - float.Epsilon];
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            float boundary = (i + 0.5f) / 255.0f;
            values.Add(boundary);
            values.Add(MathF.BitDecrement(boundary));
            values.Add(MathF.BitIncrement(boundary));
            values.Add(i / 255.0f);
        }

        Core.Color[] colors = new Core.Color[values.Count];
        for (int i = 0; i < values.Count; i++)
            colors[i] = new Core.Color(values[i], values[(i + 1) % values.Count], values[(i + 2) % values.Count], values[(i + 3) % values.Count]);

        return colors;
    }

    // Both the span and the single color conversion need to match the scalar byte conversion
    private static void AssertMatchesScalar(Core.Color[] colors)
    {
        ColorBGRA[] result = new ColorBGRA[colors.Length];
        colors.ToColorBGRA(result);

        for (int i = 0; i < colors.Length; i++)
        {
            Core.Color color = colors[i];
            ColorBGRA expected = new(color.B.GetByteValueFromPercentage(), color.G.GetByteValueFromPercentage(), color.R.GetByteValueFromPercentage(), color.A.GetByteValueFromPercentage());

            Assert.AreEqual(expected, result[i], $"Color {i} {color.ToString("F")} differs in the span conversion");
            Assert.AreEqual(expected, color.ToColorBGRA(), $"Color {i} {color.ToString("F")} differs in the single conversion");
        }
    }

    #endregion

    #region Color

    [TestMethod]
    public void ToColorBGRATest()
    {
        ColorBGRA color = Core.Color.FromArgb(10, 120, 13, 171).ToColorBGRA();

        Assert.AreEqual(10, color.A);
        Assert.AreEqual(120, color.R);
        Assert.AreEqual(13, color.G);
        Assert.AreEqual(171, color.B);
    }

    [TestMethod]
    public void ToColorBGRANaNTest() => Assert.AreEqual(new ColorBGRA(0, 0, 0, 0), new Core.Color(float.NaN, float.NaN, float.NaN, float.NaN).ToColorBGRA());

    [TestMethod]
    public void FromColorTest()
    {
        Assert.AreEqual(Core.Color.FromArgb(10, 120, 13, 171), Core.Color.FromColor(new ColorBGRA(171, 13, 120, 10)));
        Assert.AreEqual(Core.Color.FromArgb(10, 120, 13, 171), Core.Color.FromColor(new ColorARGB(10, 120, 13, 171)));
        Assert.AreEqual(Core.Color.FromRgb(120, 13, 171), Core.Color.FromColor(new ColorRGB(120, 13, 171)));
    }

    [TestMethod]
    public void ColorBGRARoundTripTest()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            Core.Color color = Core.Color.FromArgb((byte)i, (byte)(255 - i), (byte)(i / 2), (byte)((i * 7) % 256));
            Assert.AreEqual(color, Core.Color.FromColor(color.ToColorBGRA()), $"{color} does not round-trip");
        }
    }

    #endregion

    #region ToColorBGRA

    [TestMethod]
    public void ToColorBGRAAllLengthsTest()
    {
        Core.Color[] colors = CreateColors(64);
        for (int length = 0; length <= colors.Length; length++)
            AssertMatchesScalar(colors[..length]);
    }

    [TestMethod]
    public void ToColorBGRAEdgeValuesTest() => AssertMatchesScalar(CreateEdgeColors());

    [TestMethod]
    public void ToColorBGRAEdgeValuesUnalignedTest()
    {
        Core.Color[] colors = CreateEdgeColors();
        for (int offset = 1; offset < 8; offset++)
            AssertMatchesScalar(colors[offset..]);
    }

    [TestMethod]
    public void ToColorBGRALongerDestinationTest()
    {
        ColorBGRA marker = new(1, 2, 3, 4);
        ColorBGRA[] result = [marker, marker, marker, marker, marker, marker];

        CreateColors(5).ToColorBGRA(result);

        Assert.AreEqual(marker, result[5]);
    }

    [TestMethod]
    public void ToColorBGRAShortDestinationTest()
        => Assert.ThrowsExactly<ArgumentException>(() => CreateColors(5).ToColorBGRA(new ColorBGRA[4]));

    #endregion

    #region ToColor

    [TestMethod]
    public void ToColor24BitTest()
    {
        Core.Color[] colors = CreateColors(1000);
        ColorRGB[] result = new ColorRGB[colors.Length];

        colors.ToColor(result);

        for (int i = 0; i < colors.Length; i++)
        {
            ColorBGRA expected = colors[i].ToColorBGRA();
            Assert.AreEqual(new ColorRGB(expected.R, expected.G, expected.B), result[i], $"Color {i} differs");
        }
    }

    [TestMethod]
    public void ToColor32BitTest()
    {
        Core.Color[] colors = CreateColors(1000);
        ColorARGB[] result = new ColorARGB[colors.Length];

        colors.ToColor(result);

        for (int i = 0; i < colors.Length; i++)
        {
            ColorBGRA expected = colors[i].ToColorBGRA();
            Assert.AreEqual(new ColorARGB(expected.A, expected.R, expected.G, expected.B), result[i], $"Color {i} differs");
        }
    }

    [TestMethod]
    public void ToColorBGRAGenericTest()
    {
        Core.Color[] colors = CreateColors(37);
        ColorBGRA[] result = new ColorBGRA[colors.Length];

        colors.ToColor(result);

        for (int i = 0; i < colors.Length; i++)
            Assert.AreEqual(colors[i].ToColorBGRA(), result[i], $"Color {i} differs");
    }

    [TestMethod]
    public void ToColorLongerDestinationTest()
    {
        ColorRGB marker = new(1, 2, 3);
        ColorRGB[] result = [marker, marker, marker, marker, marker, marker];

        CreateColors(5).ToColor(result);

        Assert.AreEqual(marker, result[5]);
    }

    [TestMethod]
    public void ToColorShortDestinationTest()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CreateColors(5).ToColor(new ColorRGB[4]));
        Assert.ThrowsExactly<ArgumentException>(() => CreateColors(5).ToColor(new ColorARGB[4]));
    }

    #endregion

    #region Multiply

    [TestMethod]
    public void MultiplyTest()
    {
        // NaN and infinity times 0 have to end up as 0 like in the constructor
        foreach (float factor in (float[])[0, 0.5f, 1, 2, -1, float.NaN, float.PositiveInfinity])
        {
            Core.Color[] colors = CreateColors(17);
            Core.Color[] expected = Array.ConvertAll(colors, c => new Core.Color(c.A, c.R * factor, c.G * factor, c.B * factor));

            colors.Multiply(factor);

            CollectionAssert.AreEqual(expected, colors, $"Factor {factor} differs");
        }
    }

    [TestMethod]
    public void MultiplyAlphaTest()
    {
        foreach (float factor in (float[])[0, 0.5f, 1, 2, -1, float.NaN, float.PositiveInfinity])
        {
            Core.Color[] colors = CreateColors(17);
            Core.Color[] expected = Array.ConvertAll(colors, c => new Core.Color(c.A * factor, c.R, c.G, c.B));

            colors.MultiplyAlpha(factor);

            CollectionAssert.AreEqual(expected, colors, $"Factor {factor} differs");
        }
    }

    [TestMethod]
    public void MultiplyEmptyTest()
    {
        Span<Core.Color>.Empty.Multiply(0.5f);
        Span<Core.Color>.Empty.MultiplyAlpha(0.5f);
    }

    #endregion
}
