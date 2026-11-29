using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class HsvColorExtensionsTest
{
    #region Properties

    [TestMethod]
    public void HsvTest()
    {
        (float hue, float saturation, float value) = Core.Color.FromRgb(255, 128, 0).Hsv;

        Assert.AreEqual(30.1f, hue, 0.1f);
        Assert.AreEqual(1.0f, saturation, 1E-6f);
        Assert.AreEqual(1.0f, value, 1E-6f);
    }

    [TestMethod]
    public void ComponentPropertiesTest()
    {
        Core.Color color = Core.Color.FromHsv(210, 0.25f, 0.75f);

        Assert.AreEqual(210, color.Hue, 0.01f);
        Assert.AreEqual(0.25f, color.Saturation, 1E-6f);
        Assert.AreEqual(0.75f, color.Value, 1E-6f);
    }

    [TestMethod]
    public void GrayHasNoHueTest()
    {
        Core.Color color = Core.Color.FromScRgb(0.4f, 0.4f, 0.4f);

        Assert.AreEqual(0, color.Hue);
        Assert.AreEqual(0, color.Saturation);
        Assert.AreEqual(0.4f, color.Value, 1E-6f);
    }

    [TestMethod]
    public void FromHsvAlphaTest() => Assert.AreEqual(0.3f, Core.Color.FromHsv(90, 1, 1, 0.3f).A);

    [TestMethod]
    public void ManipulationKeepsAlphaTest()
    {
        Core.Color color = Core.Color.FromHsv(180, 0.5f, 0.5f, 0.3f);

        Assert.AreEqual(0.3f, color.WithHue(10).A);
        Assert.AreEqual(0.3f, color.AddHsv(value: 0.1f).A);
        Assert.AreEqual(0.3f, color.MultiplyHsv(saturation: 0.5f).A);
    }

    #endregion

    #region Manipulation

    #region Add

    [TestMethod]
    public void AddHueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(hue: 30);
            
        ColorAssert.AreClose(Core.Color.FromHsv(210, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void AddHueWrapTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(hue: 220);

        ColorAssert.AreClose(Core.Color.FromHsv(40, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void AddSaturationTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(saturation: 0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.8f, 0.5f), result);
    }

    [TestMethod]
    public void AddSaturationClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(saturation: 0.8f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 1.0f, 0.5f), result);
    }

    [TestMethod]
    public void AddValueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(value: 0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 0.8f), result);
    }

    [TestMethod]
    public void AddValueClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(value: 0.8f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 1.0f), result);
    }

    #endregion

    #region Add Negative

    [TestMethod]
    public void AddNegativeHueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(hue: -30);

        ColorAssert.AreClose(Core.Color.FromHsv(150, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void AddNegativeHueWrapTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(hue: -220);

        ColorAssert.AreClose(Core.Color.FromHsv(320, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void AddNegativeSaturationTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(saturation: -0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.2f, 0.5f), result);
    }

    [TestMethod]
    public void AddNegativeSaturationClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(saturation: -0.8f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0, 0.5f), result);
    }

    [TestMethod]
    public void AddNegativeValueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(value: -0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 0.2f), result);
    }

    [TestMethod]
    public void AddNegativeValueClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.AddHsv(value: -0.8f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 0), result);
    }

    #endregion

    #region Multiply

    [TestMethod]
    public void MultiplyHueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.MultiplyHsv(hue: 1.5f);

        ColorAssert.AreClose(Core.Color.FromHsv(270, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void MultiplyHueWrapTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.MultiplyHsv(hue: 3);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void MultiplySaturationTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.2f, 0.2f);
        Core.Color result = baseColor.MultiplyHsv(saturation: 3);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.6f, 0.2f), result);
    }

    [TestMethod]
    public void MultiplySaturationClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.MultiplyHsv(saturation: 3);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 1.0f, 0.5f), result);
    }

    [TestMethod]
    public void MultiplyValueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.2f, 0.2f);
        Core.Color result = baseColor.MultiplyHsv(value: 3);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.2f, 0.6f), result);
    }

    [TestMethod]
    public void MultiplyValueClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.MultiplyHsv(value: 3);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 1.0f), result);
    }

    #endregion

    #region With

    [TestMethod]
    public void WithHueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithHue(30);

        ColorAssert.AreClose(Core.Color.FromHsv(30, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void WithHueWrapTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithHue(440);

        ColorAssert.AreClose(Core.Color.FromHsv(80, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void WithHueWrapNegativeTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithHue(-30);

        ColorAssert.AreClose(Core.Color.FromHsv(330, 0.5f, 0.5f), result);
    }

    [TestMethod]
    public void WithSaturationTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithSaturation(0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.3f, 0.5f), result);
    }

    [TestMethod]
    public void WithSaturationClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithSaturation(2);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 1.0f, 0.5f), result);
    }

    [TestMethod]
    public void WithValueTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithValue(0.3f);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 0.3f), result);
    }

    [TestMethod]
    public void WithValueClampTest()
    {
        Core.Color baseColor = Core.Color.FromHsv(180, 0.5f, 0.5f);
        Core.Color result = baseColor.WithValue(2);

        ColorAssert.AreClose(Core.Color.FromHsv(180, 0.5f, 1.0f), result);
    }

    #endregion

    #endregion

    #region FromHsv

    [TestMethod]
    [DataRow(0f, 1f, 0f, 0f)]
    [DataRow(60f, 1f, 1f, 0f)]
    [DataRow(120f, 0f, 1f, 0f)]
    [DataRow(180f, 0f, 1f, 1f)]
    [DataRow(240f, 0f, 0f, 1f)]
    [DataRow(300f, 1f, 0f, 1f)]
    [DataRow(30f, 1f, 0.5f, 0f)]
    public void FromHsvSectorsTest(float hue, float r, float g, float b)
        => ColorAssert.AreClose(new Core.Color(1, r, g, b), Core.Color.FromHsv(hue, 1, 1));

    [TestMethod]
    [DataRow(360f)]
    [DataRow(720f)]
    [DataRow(-360f)]
    [DataRow(-0.00001f)]
    [DataRow(359.9999f)]
    public void FromHsvWrapsToRedTest(float hue) => ColorAssert.AreClose(new Core.Color(1f, 1, 0, 0), Core.Color.FromHsv(hue, 1, 1), 1E-4f);

    [TestMethod]
    public void FromHsvWrapsNegativeHuesTest() => ColorAssert.AreClose(Core.Color.FromHsv(120, 0.5f, 0.5f), Core.Color.FromHsv(-240, 0.5f, 0.5f), 1E-5f);

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void FromHsvNonFiniteHueIsZeroTest(float hue) => Assert.AreEqual(Core.Color.FromHsv(0, 0.5f, 0.75f), Core.Color.FromHsv(hue, 0.5f, 0.75f));

    [TestMethod]
    [DataRow(1E10f)]
    [DataRow(-1E10f)]
    [DataRow(float.MaxValue)]
    public void FromHsvLargeHueStaysInRangeTest(float hue)
    {
        Core.Color color = Core.Color.FromHsv(hue, 0.5f, 0.75f);

        foreach (float component in new[] { color.R, color.G, color.B })
            Assert.IsTrue((component >= 0) && (component <= 1), $"{component} is out of range");
    }

    [TestMethod]
    public void FromHsvWithoutSaturationIsGrayTest() => Assert.AreEqual(new Core.Color(1, 0.4f, 0.4f, 0.4f), Core.Color.FromHsv(123, 0, 0.4f));

    [TestMethod]
    public void FromHsvClampsTest()
    {
        ColorAssert.AreClose(Core.Color.FromHsv(200, 1, 1), Core.Color.FromHsv(200, 2, 3));
        Assert.AreEqual(new Core.Color(1f, 0, 0, 0), Core.Color.FromHsv(200, -1, -1));
        Assert.AreEqual(1, Core.Color.FromHsv(200, 1, 1, 2).A);
    }

    [TestMethod]
    public void FromHsvMatchesSectorFormulaTest()
    {
        for (float hue = -720; hue < 1080; hue += 0.73f)
            for (float saturation = 0; saturation <= 1.0001f; saturation += 0.1f)
                for (float value = 0; value <= 1.0001f; value += 0.1f)
                {
                    // ColorAssert builds its message on every call, that's too slow for this many colors
                    Core.Color expected = FromHsvReference(hue, saturation, value);
                    Core.Color actual = Core.Color.FromHsv(hue, saturation, value);
                    if (!expected.IsCloseTo(actual, 1E-5f))
                        ColorAssert.AreClose(expected, actual, 1E-5f);
                }
    }

    // the textbook sector formula, with the hue wrapped in double precision
    private static Core.Color FromHsvReference(float hue, float saturation, float value)
    {
        double h = ((hue % 360.0) + 360.0) % 360.0;
        double s = Math.Clamp(saturation, 0, 1);
        double v = Math.Clamp(value, 0, 1);

        double sector = h / 60.0;
        int i = (int)sector;
        double f = sector - i;
        double p = v * (1 - s);
        double q = v * (1 - (s * f));
        double t = v * (1 - (s * (1 - f)));

        (double r, double g, double b) = i switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q)
        };

        return new Core.Color(1, (float)r, (float)g, (float)b);
    }

    #endregion

    #region Hsv

    [TestMethod]
    public void HsvMatchesReferenceTest()
    {
        foreach (Core.Color color in ColorReference.Colors())
        {
            (double h, double s, double v) = ColorReference.Hsv(color);
            (float actualH, float actualS, float actualV) = color.Hsv;

            Assert.IsTrue((actualH >= 0) && (actualH < 360), $"{color.ToString("F")}: hue {actualH} is out of range");
            if ((ColorReference.HueDifference(h, actualH) > 1E-3) || (Math.Abs(s - actualS) > 1E-6) || (Math.Abs(v - actualV) > 1E-6))
                Assert.Fail($"{color.ToString("F")}: expected ({h}, {s}, {v}) but was ({actualH}, {actualS}, {actualV})");
        }
    }

    [TestMethod]
    public void HueOfTinyNegativeAngleIsZeroTest()
    {
        // (g - b) / delta is a tiny negative value that rounds to 360 after adding a full circle
        Core.Color color = Core.Color.FromScRgb(1, 0.5f, MathF.BitIncrement(0.5f));

        Assert.AreEqual(0, color.Hue);
    }

    #endregion
}