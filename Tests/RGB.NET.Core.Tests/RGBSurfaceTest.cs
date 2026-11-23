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

        Assert.AreEqual(new Core.Color(1, 0, 0, 1), device1.Leds[1].Output);
        Assert.HasCount(2, device1.TestQueue.Write().Changed);
        Assert.HasCount(3, device2.TestQueue.Write().Changed);
    }

    [TestMethod]
    public void SkipCommitDoesntCommit()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        device.Leds[0].Color = new Core.Color(1, 0, 0, 1);

        surface.Update(UpdateFlags.SkipCommit);

        Assert.AreEqual(new Core.Color(), device.Leds[0].Output);
        Assert.IsNull(device.TestQueue.Write());
    }

    [TestMethod]
    public void FlushLedsSendsUnchangedLeds()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(3);
        surface.Attach(device);
        surface.Update();
        device.TestQueue.Write();

        surface.Update();
        Assert.IsNull(device.TestQueue.Write());

        surface.Update(UpdateFlags.FlushLeds);
        Assert.HasCount(3, device.TestQueue.Write().Changed);
    }

    [TestMethod]
    public void RegisteredTriggerUpdatesTheSurface()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        using ManualUpdateTrigger trigger = new();
        surface.RegisterUpdateTrigger(trigger);

        using System.Collections.Concurrent.BlockingCollection<UpdatingEventArgs> updates = [];
        surface.Updating += updates.Add;
        trigger.Start();

        UpdateFlags custom = (UpdateFlags)(1 << 16);
        trigger.Request(UpdateFlags.SkipCommit | custom);

        Assert.IsTrue(updates.TryTake(out UpdatingEventArgs args, System.TimeSpan.FromSeconds(10)));
        Assert.AreSame(trigger, args.Trigger);
        Assert.AreEqual(UpdateFlags.SkipCommit | custom, args.Flags);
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
