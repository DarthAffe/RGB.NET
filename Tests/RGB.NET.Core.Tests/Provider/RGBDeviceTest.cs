using System;
using System.Collections.Generic;
using System.Linq;
using HPPH;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class RGBDeviceTest
{
    #region Test Types

    private sealed class HalfBrightness : IColorCorrection
    {
        public void Apply(Span<Core.Color> colors) => colors.Multiply(0.5f);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void InitializeCanOnlyBeCalledOnce()
    {
        TestDevice device = TestDevice.CreateRow(1);

        Assert.ThrowsExactly<InvalidOperationException>(device.Initialize);
    }

    [TestMethod]
    public void ConfigureLedsKeepsIdentityAndReassignsSlots()
    {
        TestDevice device = TestDevice.CreateRow(3);
        Led first = device.Leds[0];
        Led last = device.Leds[2];

        device.ConfigureLeds(leds =>
        {
            leds.Remove(LedId.Keyboard_Escape + 1);
            leds.Add(LedId.Keyboard_A, new Point(50, 0), new Size(10, 10));
        });

        Assert.HasCount(3, device.Leds);
        Assert.AreSame(first, device.Leds[0]);
        Assert.AreSame(last, device.Leds[1]);
        Assert.AreEqual(1, last.Index);
        Assert.AreEqual(LedId.Keyboard_A, device.Leds[2].Id);
        Assert.AreEqual(2, device.Leds[2].Index);
    }

    [TestMethod]
    public void ConfigureLedsKeepsTheColorsOfRemainingLeds()
    {
        TestDevice device = TestDevice.CreateRow(3);
        device.Leds[2].Color = new Core.Color(1, 1, 0, 0);

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_Escape));

        Assert.AreEqual(new Core.Color(1, 1, 0, 0), device.Leds[1].Color);
        Assert.AreEqual(default(Core.Color), device.Leds[0].Color);
    }

    [TestMethod]
    public void LedsChangedIsRaisedOnceWithTheChanges()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led removed = device.Leds[0];
        List<LedsChangedEventArgs> events = [];
        device.LedsChanged += (_, args) => events.Add(args);

        Led added = null;
        device.ConfigureLeds(leds =>
        {
            leds.Remove(removed.Id);
            added = leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            leds.Add(LedId.Keyboard_B, new Point(), new Size(1));
            leds.Remove(LedId.Keyboard_B);
        });

        LedsChangedEventArgs args = events.Single();
        Assert.AreSame(device, args.Device);
        CollectionAssert.AreEqual(new[] { added }, args.Added.ToArray());
        CollectionAssert.AreEqual(new[] { removed }, args.Removed.ToArray());
    }

    [TestMethod]
    public void FailedConfigureLedsChangesNothing()
    {
        TestDevice device = TestDevice.CreateRow(2);
        LedCollection before = device.Leds;
        Led added = null;
        int ledsChanged = 0;
        device.LedsChanged += (_, _) => ledsChanged++;

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            added = leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            throw new InvalidOperationException();
        }));

        Assert.AreSame(before, device.Leds);
        Assert.AreEqual(0, ledsChanged);

        int boundaryChanged = 0;
        added.BoundaryChanged += (_, _) => boundaryChanged++;
        device.Scale = new Scale(2);
        Assert.AreEqual(0, boundaryChanged);
    }

    [TestMethod]
    public void DeviceSizeFollowsLedBoundsUntilSet()
    {
        TestDevice device = TestDevice.Create(leds =>
        {
            leds.Add(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10));
            leds.Add(LedId.Keyboard_B, new Point(20, 5), new Size(10, 10));
        });
        Assert.AreEqual(new Size(30, 15), device.Size);

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_B));
        Assert.AreEqual(new Size(10, 10), device.Size);

        device.Size = new Size(100, 50);
        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_C, new Point(200, 0), new Size(10, 10)));
        Assert.AreEqual(new Size(100, 50), device.Size);
    }

    [TestMethod]
    public void DeviceSizeIgnoresTheDeviceScale()
    {
        TestDevice device = TestDevice.CreateRow(1);

        device.Scale = new Scale(2);

        Assert.AreEqual(new Size(10, 10), device.Size);
        Assert.AreEqual(new Size(20, 20), device.ActualSize);
    }

    [TestMethod]
    public void SubmitSetsAllColors()
    {
        TestDevice device = TestDevice.CreateRow(2);

        device.Submit([new Core.Color(1, 1, 0, 0), new Core.Color(1, 0, 1, 0)]);

        Assert.AreEqual(new Core.Color(1, 1, 0, 0), device.Leds[0].Color);
        Assert.AreEqual(new Core.Color(1, 0, 1, 0), device.Leds[1].Color);
        Assert.ThrowsExactly<ArgumentException>(() => device.Submit([new Core.Color(1, 1, 1, 1)]));
    }

    [TestMethod]
    public void CommitAppliesCorrectionsAndStagesTheOutput()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.ColorCorrections.Add(new HalfBrightness());
        device.Commit(false);
        device.TestQueue.Write();

        device.Leds[0].Color = new Core.Color(1, 1, 1, 1);
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        ColorBGRA expected = new Core.Color(1, 0.5f, 0.5f, 0.5f).ToColorBGRA();
        Assert.AreEqual(expected, device.Leds[0].Output);
        Assert.AreEqual(new Core.Color(1, 1, 1, 1), device.Leds[0].Color);
        Assert.IsFalse(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, (int)LedId.Keyboard_Escape, expected), (1, (int)LedId.Keyboard_Escape + 1, default(ColorBGRA)) }, batch.Changed);
    }

    [TestMethod]
    public void FirstCommitAfterConfigureLedsIsAFlush()
    {
        TestDevice device = TestDevice.CreateRow(2);

        device.Commit(false);
        Assert.IsTrue(device.TestQueue.Write().IsFlush);

        device.Commit(false);
        Assert.IsFalse(device.TestQueue.Write().IsFlush);

        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_A, new Point(), new Size(1)));
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();
        Assert.IsTrue(batch.IsFlush);
        Assert.HasCount(3, batch.Changed);
    }

    [TestMethod]
    public void RequestFlushMakesTheNextCommitAFlush()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.Commit(false);
        device.TestQueue.Write();

        device.RequestFlush();
        device.Commit(false);

        Assert.IsTrue(device.TestQueue.Write().IsFlush);
    }

    [TestMethod]
    public void LedsWithoutKeyAreNeverSent()
    {
        TestDevice device = TestDevice.CreateRow(3, id => id != LedId.Keyboard_Escape + 1);

        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        CollectionAssert.AreEqual(new[] { 0, 2 }, batch.Changed.Select(x => x.Slot).ToArray());
        CollectionAssert.AreEqual(new[] { (int)LedId.Keyboard_Escape, (int)LedId.Keyboard_Escape + 2 }, batch.Keys);
    }

    [TestMethod]
    public void MinUpdateIntervalIsPassedToTheQueue()
    {
        TestDevice device = TestDevice.CreateRow(1);

        device.MinUpdateInterval = TimeSpan.FromMilliseconds(50);

        Assert.AreEqual(TimeSpan.FromMilliseconds(50), device.TestQueue.MinUpdateInterval);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => device.MinUpdateInterval = TimeSpan.FromMilliseconds(-1));
    }

    [TestMethod]
    public void ConnectionChangedIsRaisedOnChange()
    {
        TestDevice device = TestDevice.CreateRow(1);
        List<DeviceConnectionChangedEventArgs> events = [];
        device.ConnectionChanged += (_, args) => events.Add(args);
        InvalidOperationException exception = new();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.WriteFailures, exception);
        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.Departed);

        DeviceConnectionChangedEventArgs args = events.Single();
        Assert.AreEqual(DeviceConnectionState.Connected, args.OldState);
        Assert.AreEqual(DeviceConnectionState.Disconnected, args.NewState);
        Assert.AreEqual(ConnectionChangeReason.WriteFailures, args.Reason);
        Assert.AreSame(exception, args.Exception);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);
    }

    [TestMethod]
    public void IdAndProvider()
    {
        TestDevice device = TestDevice.CreateRow(1, hardwareKey: "serial:42");

        Assert.AreEqual(new DeviceId("Test", "serial:42"), device.Id);
        Assert.AreEqual(device.Id.ToString(), device.TestQueue.Name);
        Assert.Contains((IRGBDevice)device, device.Provider.Devices);
    }

    #endregion
}
