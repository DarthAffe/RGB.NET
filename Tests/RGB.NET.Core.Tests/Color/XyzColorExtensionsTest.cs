using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class XyzColorExtensionsTest
{
    #region Constants

    private const float ROUND_TRIP_TOLERANCE = 2E-5f;

    #endregion

    #region Properties

    [TestMethod]
    public void WhiteTest()
    {
        (float x, float y, float z) = Core.Color.FromRgb(255, 255, 255).Xyz;

        Assert.AreEqual(95.0456f, x, 0.001f);
        Assert.AreEqual(100.0f, y, 0.001f);
        Assert.AreEqual(108.9058f, z, 0.001f);
    }

    [TestMethod]
    public void RedTest()
    {
        (float x, float y, float z) = Core.Color.FromRgb(255, 0, 0).Xyz;

        Assert.AreEqual(41.24f, x, 0.01f);
        Assert.AreEqual(21.26f, y, 0.01f);
        Assert.AreEqual(1.93f, z, 0.01f);
    }

    [TestMethod]
    public void RoundTripTest()
    {
        for (int red = 0; red <= 255; red += 17)
            for (int green = 0; green <= 255; green += 17)
                for (int blue = 0; blue <= 255; blue += 17)
                {
                    Core.Color color = Core.Color.FromArgb((byte)(red ^ green), (byte)red, (byte)green, (byte)blue);
                    (float x, float y, float z) = color.Xyz;
                    ColorAssert.AreClose(color, Core.Color.FromXyz(x, y, z, color.A), ROUND_TRIP_TOLERANCE);
                }
    }

    #endregion

    #region Manipulation

    [TestMethod]
    public void WithXyzTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float x, float _, float z) = baseColor.Xyz;

        (float rX, float rY, float rZ) = baseColor.WithXyz(y: 20).Xyz;

        Assert.AreEqual(x, rX, 0.01f);
        Assert.AreEqual(20, rY, 0.01f);
        Assert.AreEqual(z, rZ, 0.01f);
    }

    [TestMethod]
    public void AddXyzTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float x, float y, float z) = baseColor.Xyz;

        (float rX, float rY, float rZ) = baseColor.AddXyz(1, 2, -3).Xyz;

        Assert.AreEqual(x + 1, rX, 0.01f);
        Assert.AreEqual(y + 2, rY, 0.01f);
        Assert.AreEqual(z - 3, rZ, 0.01f);
    }

    [TestMethod]
    public void MultiplyXyzTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float x, float y, float z) = baseColor.Xyz;

        (float rX, float rY, float rZ) = baseColor.MultiplyXyz(1.1f, 1.1f, 0.9f).Xyz;

        Assert.AreEqual(x * 1.1f, rX, 0.01f);
        Assert.AreEqual(y * 1.1f, rY, 0.01f);
        Assert.AreEqual(z * 0.9f, rZ, 0.01f);
    }

    [TestMethod]
    public void ManipulationKeepsAlphaTest()
    {
        Core.Color color = new(0.3f, 0.5f, 0.4f, 0.3f);

        Assert.AreEqual(0.3f, color.WithXyz(y: 20).A);
        Assert.AreEqual(0.3f, color.AddXyz(x: 1).A);
        Assert.AreEqual(0.3f, color.MultiplyXyz(z: 0.9f).A);
    }

    #endregion

    #region Reference

    [TestMethod]
    public void XyzMatchesReferenceTest()
    {
        foreach (Core.Color color in ColorReference.Colors())
        {
            (double x, double y, double z) = ColorReference.Xyz(color);
            (float actualX, float actualY, float actualZ) = color.Xyz;

            if ((Math.Abs(x - actualX) > 2E-4) || (Math.Abs(y - actualY) > 2E-4) || (Math.Abs(z - actualZ) > 2E-4))
                Assert.Fail($"{color.ToString("F")}: expected ({x}, {y}, {z}) but was ({actualX}, {actualY}, {actualZ})");
        }
    }

    #endregion
}
