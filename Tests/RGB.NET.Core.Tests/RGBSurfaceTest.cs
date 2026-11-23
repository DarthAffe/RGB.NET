using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests;

[TestClass]
public class RGBSurfaceTest
{
    [TestMethod]
    public void UpdateCommitsAllAttachedDevices()
    {
        using RGBSurface surface = new();
        TestDevice device1 = TestDevice.CreateRow(2, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(3, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(device2);
        device1.Leds[1].Color = new Core.Color(1, 0, 0, 1);

        surface.Update();

        Assert.AreEqual(new Core.Color(1, 0, 0, 1).ToColorBGRA(), device1.Leds[1].Output);
        Assert.HasCount(2, device1.TestQueue.Write().Changed);
        Assert.HasCount(3, device2.TestQueue.Write().Changed);
    }

    [TestMethod]
    public void LedsContainsTheLedsOfAllDevices()
    {
        using RGBSurface surface = new();
        TestDevice device1 = TestDevice.CreateRow(2, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(3, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(device2);

        CollectionAssert.AreEqual(device1.Leds.Concat(device2.Leds).ToArray(), surface.Leds.ToArray());
        Assert.AreSame(surface, device1.Surface);
    }
}
