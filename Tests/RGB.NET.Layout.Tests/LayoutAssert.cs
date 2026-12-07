using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

internal static class LayoutAssert
{
    #region Methods

    public static void AreEqual(DeviceLayout expected, DeviceLayout actual, bool compareCustomData = true)
    {
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.Author, actual.Author);
        Assert.AreEqual(expected.Vendor, actual.Vendor);
        Assert.AreEqual(expected.Model, actual.Model);
        CollectionAssert.AreEqual(expected.Models, actual.Models);
        CollectionAssert.AreEqual(expected.UsbIds, actual.UsbIds);
        Assert.AreEqual(expected.Type, actual.Type);
        Assert.AreEqual(expected.Shape, actual.Shape);
        Assert.AreEqual(expected.ShapeData, actual.ShapeData);
        Assert.AreEqual(expected.Width, actual.Width);
        Assert.AreEqual(expected.Height, actual.Height);
        Assert.AreEqual(expected.Unit, actual.Unit);
        Assert.AreEqual(expected.Image, actual.Image);
        AreEqual(expected.Images, actual.Images);
        if (compareCustomData) AreEqual(expected.CustomData, actual.CustomData);
        AreEqual(expected.Leds, actual.Leds, compareCustomData);

        Assert.HasCount(expected.Variants.Count, actual.Variants);
        foreach ((KeyboardLayoutType type, LayoutVariant expectedVariant) in expected.Variants)
        {
            LayoutVariant actualVariant = actual.Variants[type];
            CollectionAssert.AreEqual(expectedVariant.RemovedLeds, actualVariant.RemovedLeds, type.ToString());
            AreEqual(expectedVariant.Leds, actualVariant.Leds, compareCustomData);
        }
    }

    public static void AreEqual(ImmutableArray<LedLayout> expected, ImmutableArray<LedLayout> actual, bool compareCustomData = true)
    {
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            LedLayout expectedLed = expected[i];
            LedLayout actualLed = actual[i];
            string message = $"LED {i} ({expectedLed.Id})";

            Assert.AreEqual(expectedLed.Id, actualLed.Id, message);
            Assert.AreEqual(expectedLed.Shape, actualLed.Shape, message);
            Assert.AreEqual(expectedLed.ShapeData, actualLed.ShapeData, message);
            Assert.AreEqual(expectedLed.X, actualLed.X, message);
            Assert.AreEqual(expectedLed.Y, actualLed.Y, message);
            Assert.AreEqual(expectedLed.Width, actualLed.Width, message);
            Assert.AreEqual(expectedLed.Height, actualLed.Height, message);
            Assert.AreEqual(expectedLed.Image, actualLed.Image, message);
            AreEqual(expectedLed.Images, actualLed.Images);
            if (compareCustomData) AreEqual(expectedLed.CustomData, actualLed.CustomData);
        }
    }

    public static void AreEqual(object expected, object actual)
    {
        if ((expected is XElement expectedElement) && (actual is XElement actualElement))
            Assert.IsTrue(XNode.DeepEquals(expectedElement, actualElement), $"Expected {expectedElement} but was {actualElement}");
        else if ((expected is JsonElement expectedJson) && (actual is JsonElement actualJson))
            Assert.IsTrue(JsonElement.DeepEquals(expectedJson, actualJson), $"Expected {expectedJson.GetRawText()} but was {actualJson.GetRawText()}");
        else
            Assert.AreSame(expected, actual);
    }

    private static void AreEqual(ImmutableDictionary<string, string> expected, ImmutableDictionary<string, string> actual)
        => CollectionAssert.AreEquivalent(expected.ToList(), actual.ToList());

    #endregion
}
