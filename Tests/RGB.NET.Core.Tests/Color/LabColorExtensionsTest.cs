using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class LabColorExtensionsTest
{
    #region Constants

    private const float ROUND_TRIP_TOLERANCE = 2E-5f;

    #endregion

    #region Properties

    [TestMethod]
    public void WhiteTest()
    {
        (float l, float a, float b) = Core.Color.FromRgb(255, 255, 255).Lab;

        Assert.AreEqual(100.0f, l, 1E-4f);
        Assert.AreEqual(0.0f, a, 1E-4f);
        Assert.AreEqual(0.0f, b, 1E-4f);
    }

    [TestMethod]
    public void BlackTest()
    {
        (float l, float a, float b) = Core.Color.FromRgb(0, 0, 0).Lab;

        Assert.AreEqual(0.0f, l, 0.05f);
        Assert.AreEqual(0.0f, a, 0.05f);
        Assert.AreEqual(0.0f, b, 0.05f);
    }

    [TestMethod]
    public void RedTest()
    {
        (float l, float a, float b) = Core.Color.FromRgb(255, 0, 0).Lab;

        Assert.AreEqual(53.24f, l, 0.1f);
        Assert.AreEqual(80.09f, a, 0.1f);
        Assert.AreEqual(67.20f, b, 0.1f);
    }

    [TestMethod]
    public void RoundTripTest()
    {
        for (int red = 0; red <= 255; red += 17)
            for (int green = 0; green <= 255; green += 17)
                for (int blue = 0; blue <= 255; blue += 17)
                {
                    Core.Color color = Core.Color.FromArgb((byte)(red ^ green), (byte)red, (byte)green, (byte)blue);
                    (float l, float a, float b) = color.Lab;
                    ColorAssert.AreClose(color, Core.Color.FromLab(l, a, b, color.A), ROUND_TRIP_TOLERANCE);
                }
    }

    #endregion

    #region Manipulation

    [TestMethod]
    public void WithLabTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float _, float a, float b) = baseColor.Lab;

        (float rL, float rA, float rB) = baseColor.WithLab(l: 50).Lab;

        Assert.AreEqual(50, rL, 0.05f);
        Assert.AreEqual(a, rA, 0.05f);
        Assert.AreEqual(b, rB, 0.05f);
    }

    [TestMethod]
    public void AddLabTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float l, float a, float b) = baseColor.Lab;

        (float rL, float rA, float rB) = baseColor.AddLab(5, -2, 3).Lab;

        Assert.AreEqual(l + 5, rL, 0.05f);
        Assert.AreEqual(a - 2, rA, 0.05f);
        Assert.AreEqual(b + 3, rB, 0.05f);
    }

    [TestMethod]
    public void MultiplyLabTest()
    {
        Core.Color baseColor = Core.Color.FromRgb(120, 100, 80);
        (float l, float _, float _) = baseColor.Lab;

        (float rL, float rA, float rB) = baseColor.MultiplyLab(1.1f, 0, 0).Lab;

        Assert.AreEqual(l * 1.1f, rL, 0.05f);
        Assert.AreEqual(0, rA, 0.05f);
        Assert.AreEqual(0, rB, 0.05f);
    }

    [TestMethod]
    public void ManipulationKeepsAlphaTest()
    {
        Core.Color color = new(0.3f, 0.5f, 0.4f, 0.3f);

        Assert.AreEqual(0.3f, color.WithLab(l: 40).A);
        Assert.AreEqual(0.3f, color.AddLab(a: 1).A);
        Assert.AreEqual(0.3f, color.MultiplyLab(b: 0.9f).A);
    }

    #endregion

    #region Reference

    [TestMethod]
    public void LabMatchesReferenceTest()
    {
        foreach (Core.Color color in ColorReference.Colors())
        {
            (double l, double a, double b) = ColorReference.Lab(color);
            (float actualL, float actualA, float actualB) = color.Lab;

            if ((Math.Abs(l - actualL) > 1E-3) || (Math.Abs(a - actualA) > 1E-3) || (Math.Abs(b - actualB) > 1E-3))
                Assert.Fail($"{color.ToString("F")}: expected ({l}, {a}, {b}) but was ({actualL}, {actualA}, {actualB})");
        }
    }

    #endregion
}
