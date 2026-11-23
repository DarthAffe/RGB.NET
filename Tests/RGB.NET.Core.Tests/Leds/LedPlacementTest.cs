using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedPlacementTest
{
    #region Test Types

    private sealed class TestDeviceInfo : IRGBDeviceInfo
    {
        public RGBDeviceType DeviceType => RGBDeviceType.Unknown;
        public string DeviceName => "Test";
        public string Manufacturer => "Test";
        public string Model => "Test";
        public object LayoutMetadata { get; set; }
    }

    private sealed class TestUpdateQueue : IUpdateQueue
    {
        public bool RequiresFlush => false;
        public int ActiveReferenceCount => 0;

        public void SetData(ReadOnlySpan<(object, Core.Color)> dataSet) { }
        public void Reset() { }
        public void AddReferencingObject(object obj) { }
        public void RemoveReferencingObject(object obj) { }
        public void Dispose() { }
    }

    private sealed class TestDevice() : AbstractRGBDevice<TestDeviceInfo>(new TestDeviceInfo(), new TestUpdateQueue());

    #endregion

    #region Tests

    [TestMethod]
    public void DeviceSizeFollowsLedBounds()
    {
        TestDevice device = new();

        device.AddLed(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10));
        device.AddLed(LedId.Keyboard_B, new Point(20, 5), new Size(10, 10));
        Assert.AreEqual(new Size(30, 15), device.Size);

        device.RemoveLed(LedId.Keyboard_B);
        Assert.AreEqual(new Size(10, 10), device.Size);
    }

    [TestMethod]
    public void DeviceSizeIgnoresDeviceScale()
    {
        TestDevice device = new() { Scale = new Scale(2) };

        device.AddLed(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10));

        Assert.AreEqual(new Size(10, 10), device.Size);
        Assert.AreEqual(new Size(20, 20), device.ActualSize);
    }

    [TestMethod]
    public void ExplicitDeviceSizeIsKept()
    {
        TestDevice device = new() { Size = new Size(100, 50) };

        device.AddLed(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10));

        Assert.AreEqual(new Size(100, 50), device.Size);
    }

    [TestMethod]
    public void AbsoluteBoundaryFollowsDeviceLocation()
    {
        TestDevice device = new();
        Led led = device.AddLed(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10))!;
        List<string> properties = [];
        led.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        device.Location = new Point(100, 200);

        Assert.AreEqual(new Rectangle(101, 202, 10, 10), led.AbsoluteBoundary);
        CollectionAssert.AreEqual(new[] { nameof(Led.AbsoluteBoundary) }, properties);
    }

    [TestMethod]
    public void AbsoluteBoundaryIsNotifiedOnceForLedChanges()
    {
        TestDevice device = new();
        Led led = device.AddLed(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10))!;
        int count = 0;
        led.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(Led.AbsoluteBoundary)) count++; };

        led.Location = new Point(5, 5);
        device.Scale = new Scale(2);

        Assert.AreEqual(2, count);
    }

    [TestMethod]
    public void RemovedLedStopsFollowingDevice()
    {
        TestDevice device = new();
        Led led = device.AddLed(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10))!;
        device.RemoveLed(LedId.Keyboard_A);
        int count = 0;
        led.BoundaryChanged += (_, _) => count++;

        device.Scale = new Scale(2);

        Assert.AreEqual(0, count);
    }

    #endregion
}
