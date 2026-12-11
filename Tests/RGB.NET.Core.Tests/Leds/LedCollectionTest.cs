using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedCollectionTest
{
    [TestMethod]
    public void LedsAreInTheOrderTheyWereAdded()
    {
        TestDevice device = TestDevice.Create(leds =>
        {
            leds.Add(LedId.Keyboard_C, new Point(0, 0), new Size(10, 10));
            leds.Add(LedId.Keyboard_A, new Point(10, 0), new Size(10, 10));
            leds.Add(LedId.Keyboard_B, new Point(20, 0), new Size(10, 10));
        });

        LedCollection leds = device.Leds;
        Assert.HasCount(3, leds);
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_C, LedId.Keyboard_A, LedId.Keyboard_B }, leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, leds.Select(x => x.Index).ToArray());
        Assert.AreSame(leds[1], leds[LedId.Keyboard_A]);
    }

    [TestMethod]
    public void StructEnumeratorReturnsAllLeds()
    {
        TestDevice device = TestDevice.CreateRow(3);
        List<Led> leds = [];

        foreach (Led led in device.Leds)
            leds.Add(led);

        CollectionAssert.AreEqual(device.Leds.ToArray(), leds);
    }

    [TestMethod]
    public void LookupById()
    {
        TestDevice device = TestDevice.CreateRow(2);

        Assert.IsTrue(device.Leds.TryGet(LedId.Keyboard_Escape, out Led led));
        Assert.AreEqual(LedId.Keyboard_Escape, led.Id);
        Assert.IsFalse(device.Leds.TryGet(LedId.Keyboard_A, out _));
        Assert.IsNull(device.Leds[LedId.Keyboard_A]);
    }

    [TestMethod]
    public void AtReturnsTheLedContainingTheLocation()
    {
        TestDevice device = TestDevice.CreateRow(3);

        Assert.AreEqual(1, device.Leds.At(new Point(15, 5))?.Index);
        Assert.AreEqual(0, device.Leds.At(new Point(0, 0))?.Index);
        Assert.IsNull(device.Leds.At(new Point(15, 20)));
    }

    [TestMethod]
    public void IntersectingRespectsTheMinimumOverlap()
    {
        TestDevice device = TestDevice.CreateRow(3);

        Rectangle area = new(5, 0, 15, 10);

        CollectionAssert.AreEqual(new[] { 0, 1 }, device.Leds.Intersecting(area).Select(x => x.Index).ToArray());
        CollectionAssert.AreEqual(new[] { 1 }, device.Leds.Intersecting(area, 0.9f).Select(x => x.Index).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1 }, device.Leds.Intersecting(area, 0).Select(x => x.Index).ToArray());
        Assert.IsEmpty(device.Leds.Intersecting(new Rectangle(100, 100, 10, 10)));
        Assert.IsEmpty(device.Leds.Intersecting(new Rectangle(100, 100, 10, 10), 0));
    }

    [TestMethod]
    public void BuilderRejectsInvalidAndDuplicateIds()
    {
        TestDevice device = TestDevice.CreateRow(1);

        Assert.ThrowsExactly<ArgumentException>(() => device.ConfigureLeds(leds => leds.Add(LedId.Invalid, new Point(), new Size(1))));
        Assert.ThrowsExactly<ArgumentException>(() => device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_Escape, new Point(), new Size(1))));
        Assert.HasCount(1, device.Leds);
    }

    [TestMethod]
    public void BuilderCanOnlyBeUsedInsideConfigureLeds()
    {
        TestDevice device = TestDevice.CreateRow(1);
        LedCollection.Builder builder = null;

        device.ConfigureLeds(leds => builder = leds);

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Add(LedId.Keyboard_A, new Point(), new Size(1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Remove(LedId.Keyboard_Escape));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Place(device.Leds[0], new Point(), new Size(1), Shape.Circle, null));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.SetMetadata(device.Leds[0], "led"));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.SetMetadata("device"));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.SetDeviceSize(new Size(1)));
    }

    [TestMethod]
    public void BuilderShowsTheCurrentLeds()
    {
        TestDevice device = TestDevice.CreateRow(2);

        device.ConfigureLeds(leds =>
        {
            Assert.AreSame(device, leds.Device);
            Assert.AreEqual(2, leds.Count);
            Assert.AreSame(device.Leds[0], leds[LedId.Keyboard_Escape]);
            CollectionAssert.AreEqual(device.Leds.ToArray(), leds.Leds.ToArray());

            Assert.IsTrue(leds.Remove(LedId.Keyboard_Escape));
            Assert.IsFalse(leds.Remove(LedId.Keyboard_Escape));
            Assert.IsNull(leds[LedId.Keyboard_Escape]);
            Assert.AreEqual(1, leds.Count);

            Led added = leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            CollectionAssert.AreEqual(new[] { device.Leds[1], added }, leds.Leds.ToArray());

            // The view cannot be used to change the LEDs
            Assert.IsNotInstanceOfType<List<Led>>(leds.Leds);
        });
    }
}
