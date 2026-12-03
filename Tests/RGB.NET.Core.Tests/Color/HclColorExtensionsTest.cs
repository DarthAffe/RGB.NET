using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class HclColorExtensionsTest
{
    #region Constants

    private const float ROUND_TRIP_TOLERANCE = 2E-5f;

    #endregion

    #region Properties

    [TestMethod]
    public void RedTest()
    {
        (float h, float c, float l) = Core.Color.FromRgb(255, 0, 0).Hcl;

        Assert.AreEqual(40.0f, h, 0.1f);
        Assert.AreEqual(104.55f, c, 0.1f);
        Assert.AreEqual(53.24f, l, 0.1f);
    }

    [TestMethod]
    public void GrayHasNoHueTest()
    {
        (float h, float c, float l) = Core.Color.FromRgb(128, 128, 128).Hcl;

        Assert.AreEqual(0, h);
        Assert.AreEqual(0, c);
        Assert.AreEqual(53.59f, l, 0.1f);
    }

    [TestMethod]
    public void RoundTripTest()
    {
        for (int red = 0; red <= 255; red += 17)
            for (int green = 0; green <= 255; green += 17)
                for (int blue = 0; blue <= 255; blue += 17)
                {
                    Core.Color color = Core.Color.FromArgb((byte)(red ^ green), (byte)red, (byte)green, (byte)blue);
                    (float h, float c, float l) = color.Hcl;
                    ColorAssert.AreClose(color, Core.Color.FromHcl(h, c, l, color.A), ROUND_TRIP_TOLERANCE);
                }
    }

    #endregion

    #region Manipulation

    [TestMethod]
    public void WithHclTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float h, float c, float _) = baseColor.Hcl;

        (float rH, float rC, float rL) = baseColor.WithHcl(l: 50).Hcl;

        Assert.AreEqual(h, rH, 0.1f);
        Assert.AreEqual(c, rC, 0.05f);
        Assert.AreEqual(50, rL, 0.05f);
    }

    [TestMethod]
    public void AddHclTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float h, float c, float l) = baseColor.Hcl;

        (float rH, float rC, float rL) = baseColor.AddHcl(20, 2, -5).Hcl;

        Assert.AreEqual(h + 20, rH, 0.1f);
        Assert.AreEqual(c + 2, rC, 0.05f);
        Assert.AreEqual(l - 5, rL, 0.05f);
    }

    [TestMethod]
    public void MultiplyHclTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float h, float c, float l) = baseColor.Hcl;

        (float rH, float rC, float rL) = baseColor.MultiplyHcl(1, 0.5f, 1.1f).Hcl;

        Assert.AreEqual(h, rH, 0.1f);
        Assert.AreEqual(c * 0.5f, rC, 0.05f);
        Assert.AreEqual(l * 1.1f, rL, 0.05f);
    }

    [TestMethod]
    public void ManipulationKeepsAlphaTest()
    {
        Core.Color color = new(0.3f, 0.5f, 0.4f, 0.3f);

        Assert.AreEqual(0.3f, color.WithHcl(l: 40).A);
        Assert.AreEqual(0.3f, color.AddHcl(h: 10).A);
        Assert.AreEqual(0.3f, color.MultiplyHcl(c: 0.9f).A);
    }

    #endregion

    #region Reference

    [TestMethod]
    public void HclMatchesReferenceTest()
    {
        foreach (Core.Color color in ColorReference.Colors())
        {
            (double h, double c, double l) = ColorReference.Hcl(color);
            (float actualH, float actualC, float actualL) = color.Hcl;

            Assert.IsTrue((actualH >= 0) && (actualH < 360), $"{color.ToString("F")}: hue {actualH} is out of range");
            if ((Math.Abs(c - actualC) > 1E-3) || (Math.Abs(l - actualL) > 1E-3))
                Assert.Fail($"{color.ToString("F")}: expected c {c}, l {l} but was c {actualC}, l {actualL}");

            // the hue of almost gray colors is just noise
            if ((c >= 1) && (ColorReference.HueDifference(h, actualH) > 0.05))
                Assert.Fail($"{color.ToString("F")}: expected hue {h} but was {actualH}");
        }
    }

    #endregion
}
