using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class RgbColorExtensionsTest
{
    #region With

    [TestMethod]
    public void WithRedTest() => ColorAssert.AreClose(new Core.Color(0.5f, 0.1f, 0.5f, 0.5f), new Core.Color(0.5f, 0.5f, 0.5f, 0.5f).WithRed(0.1f));

    [TestMethod]
    public void WithGreenTest() => ColorAssert.AreClose(new Core.Color(0.5f, 0.5f, 0.1f, 0.5f), new Core.Color(0.5f, 0.5f, 0.5f, 0.5f).WithGreen(0.1f));

    [TestMethod]
    public void WithBlueTest() => ColorAssert.AreClose(new Core.Color(0.5f, 0.5f, 0.5f, 0.1f), new Core.Color(0.5f, 0.5f, 0.5f, 0.5f).WithBlue(0.1f));

    [TestMethod]
    public void WithClampTest()
    {
        Core.Color color = new(0.5f, 0.5f, 0.5f, 0.5f);

        Assert.AreEqual(1, color.WithRed(2).R);
        Assert.AreEqual(0, color.WithGreen(-1).G);
    }

    #endregion

    #region Add

    [TestMethod]
    public void AddRgbTest()
    {
        Core.Color baseColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        Core.Color result = baseColor.AddRgb(0.2f, 0.3f, 0.4f);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.7f, 0.8f, 0.9f), result);
    }

    [TestMethod]
    public void AddSingleComponentTest()
    {
        Core.Color baseColor = new(0.5f, 0.5f, 0.5f, 0.5f);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.7f, 0.5f, 0.5f), baseColor.AddRgb(r: 0.2f));
        ColorAssert.AreClose(new Core.Color(0.5f, 0.5f, 0.7f, 0.5f), baseColor.AddRgb(g: 0.2f));
        ColorAssert.AreClose(new Core.Color(0.5f, 0.5f, 0.5f, 0.7f), baseColor.AddRgb(b: 0.2f));
    }

    [TestMethod]
    public void AddNegativeTest()
    {
        Core.Color baseColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        Core.Color result = baseColor.AddRgb(-0.2f, -0.3f, -0.4f);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.3f, 0.2f, 0.1f), result);
    }

    [TestMethod]
    public void AddClampTest()
    {
        Core.Color baseColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        Core.Color result = baseColor.AddRgb(0.8f, -0.8f);

        ColorAssert.AreClose(new Core.Color(0.5f, 1.0f, 0.0f, 0.5f), result);
    }

    #endregion

    #region Multiply

    [TestMethod]
    public void MultiplyRgbTest()
    {
        Core.Color baseColor = new(0.5f, 0.2f, 0.2f, 0.2f);
        Core.Color result = baseColor.MultiplyRgb(3, 4, 0.5f);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.6f, 0.8f, 0.1f), result);
    }

    [TestMethod]
    public void MultiplySingleComponentTest()
    {
        Core.Color baseColor = new(0.5f, 0.2f, 0.2f, 0.2f);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.6f, 0.2f, 0.2f), baseColor.MultiplyRgb(r: 3));
        ColorAssert.AreClose(new Core.Color(0.5f, 0.2f, 0.6f, 0.2f), baseColor.MultiplyRgb(g: 3));
        ColorAssert.AreClose(new Core.Color(0.5f, 0.2f, 0.2f, 0.6f), baseColor.MultiplyRgb(b: 3));
    }

    [TestMethod]
    public void MultiplyClampTest()
    {
        Core.Color baseColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        Core.Color result = baseColor.MultiplyRgb(3, -1);

        ColorAssert.AreClose(new Core.Color(0.5f, 1.0f, 0.0f, 0.5f), result);
    }

    #endregion

    #region Distance

    [TestMethod]
    public void DistanceToSelfTest() => Assert.AreEqual(0, Core.Color.FromRgb(12, 34, 56).DistanceTo(Core.Color.FromRgb(12, 34, 56)));

    [TestMethod]
    public void DistanceBlackWhiteTest()
    {
        Core.Color black = Core.Color.FromRgb(0, 0, 0);
        Core.Color white = Core.Color.FromRgb(255, 255, 255);

        Assert.AreEqual(Math.Sqrt(584970), black.DistanceTo(white), 1E-9);
        Assert.AreEqual(black.DistanceTo(white), white.DistanceTo(black), 1E-9);
    }

    #endregion
}
