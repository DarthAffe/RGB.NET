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
}