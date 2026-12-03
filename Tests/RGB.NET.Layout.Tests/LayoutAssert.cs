using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Layout.Tests;

internal static class LayoutAssert
{
    #region Methods

    public static void AreEqual(DeviceLayout expected, DeviceLayout actual, bool compareDescriptive = true)
    {
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.Author, actual.Author);
        Assert.AreEqual(expected.Vendor, actual.Vendor);
        Assert.AreEqual(expected.Model, actual.Model);
        Assert.AreEqual(expected.Type, actual.Type);
        Assert.AreEqual(expected.Shape, actual.Shape);
        Assert.AreEqual(expected.Width, actual.Width);
        Assert.AreEqual(expected.Height, actual.Height);
        Assert.AreEqual(expected.LedUnitWidth, actual.LedUnitWidth);
        Assert.AreEqual(expected.LedUnitHeight, actual.LedUnitHeight);
        AreEqual(expected.CustomData, actual.CustomData);

        Assert.HasCount(expected.Leds.Length, actual.Leds);
        for (int i = 0; i < expected.Leds.Length; i++)
        {
            LedLayout expectedLed = expected.Leds[i];
            LedLayout actualLed = actual.Leds[i];
            string message = $"LED {i} ({expectedLed.Id})";

            Assert.AreEqual(expectedLed.Id, actualLed.Id, message);
            Assert.AreEqual(expectedLed.Shape, actualLed.Shape, message);
            Assert.AreEqual(expectedLed.ShapeData, actualLed.ShapeData, message);
            Assert.AreEqual(expectedLed.X, actualLed.X, message);
            Assert.AreEqual(expectedLed.Y, actualLed.Y, message);
            Assert.AreEqual(expectedLed.Width, actualLed.Width, message);
            Assert.AreEqual(expectedLed.Height, actualLed.Height, message);
            AreEqual(expectedLed.CustomData, actualLed.CustomData);

            if (compareDescriptive)
            {
                Assert.AreEqual(expectedLed.DescriptiveX, actualLed.DescriptiveX, message);
                Assert.AreEqual(expectedLed.DescriptiveY, actualLed.DescriptiveY, message);
                Assert.AreEqual(expectedLed.DescriptiveWidth, actualLed.DescriptiveWidth, message);
                Assert.AreEqual(expectedLed.DescriptiveHeight, actualLed.DescriptiveHeight, message);
            }
        }
    }

    public static void AreEqual(XElement expected, XElement actual)
    {
        if ((expected == null) || (actual == null))
            Assert.AreSame(expected, actual);
        else
            Assert.IsTrue(XNode.DeepEquals(expected, actual), $"Expected {expected} but was {actual}");
    }

    #endregion
}
