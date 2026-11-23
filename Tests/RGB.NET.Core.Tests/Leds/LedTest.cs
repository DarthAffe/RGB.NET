using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedTest
{
    [TestMethod]
    public void ColorOverwritesInsteadOfBlending()
    {
        TestDevice device = TestDevice.CreateRow(1);
        Led led = device.Leds[0];

        led.Color = new Core.Color(1, 1, 0, 0);
        led.Color = new Core.Color(0.5f, 0, 0, 1);

        Assert.AreEqual(new Core.Color(0.5f, 0, 0, 1), led.Color);
    }

    [TestMethod]
    public void ColorIsWrittenToTheSlot()
    {
        TestDevice device = TestDevice.CreateRow(3);

        device.Leds[1].Color = new Core.Color(1, 0, 1, 0);

        Assert.AreEqual(new Core.Color(1, 0, 1, 0), device.Slots.Requested[1]);
        Assert.AreEqual(default(Core.Color), device.Slots.Requested[0]);
    }

    [TestMethod]
    public void RemovedLedIgnoresColors()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led led = device.Leds[0];
        device.ConfigureLeds(leds => leds.Remove(led.Id));

        led.Color = new Core.Color(1, 1, 1, 1);

        Assert.AreEqual(-1, led.Index);
        Assert.AreEqual(Core.Color.Transparent, led.Color);
        Assert.AreEqual(default(Core.Color), device.Slots.Requested[0]);
    }

    [TestMethod]
    public void AbsoluteBoundaryFollowsDeviceLocation()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10)));
        Led led = device.Leds[0];
        List<string> properties = [];
        led.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        device.Location = new Point(100, 200);

        Assert.AreEqual(new Rectangle(101, 202, 10, 10), led.AbsoluteBoundary);
        CollectionAssert.AreEqual(new[] { nameof(Led.AbsoluteBoundary) }, properties);
    }

    [TestMethod]
    public void AbsoluteBoundaryIsNotifiedOnceForLedChanges()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10)));
        Led led = device.Leds[0];
        int count = 0;
        led.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(Led.AbsoluteBoundary)) count++; };

        led.Location = new Point(5, 5);
        device.Scale = new Scale(2);

        Assert.AreEqual(2, count);
    }

    [TestMethod]
    public void RemovedLedStopsFollowingTheDevice()
    {
        TestDevice device = TestDevice.CreateRow(1);
        Led led = device.Leds[0];
        device.ConfigureLeds(leds => leds.Remove(led.Id));
        int count = 0;
        led.BoundaryChanged += (_, _) => count++;

        device.Scale = new Scale(2);

        Assert.AreEqual(0, count);
    }
}
