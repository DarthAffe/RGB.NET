using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

/// <summary>
/// One test per row of the reconciler rules, from the watcher to the written LEDs.
/// </summary>
[TestClass]
public class HotPlugTest
{
    #region Tests

    [TestMethod]
    public async Task ArrivedDeviceIsAttachedAndWritten()
    {
        await using Pipeline pipeline = new();
        await pipeline.StartAsync();
        ConcurrentQueue<DevicesChangedEventArgs> surfaceChanges = new();
        pipeline.Surface.DevicesChanged += (_, args) => surfaceChanges.Enqueue(args);

        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.AdvanceUntilAsync(() => surfaceChanges.Count == 1);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        IRGBDevice device = pipeline.Device(id);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { device }, surfaceChanges.Single().Added.ToArray());
        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 1));
    }

    [TestMethod]
    public async Task DeviceTypesAndFilterDecideWhatIsLoaded()
    {
        await using Pipeline pipeline = new(options =>
        {
            options.DeviceTypes = RGBDeviceType.Keyboard;
            options.DeviceFilter = descriptor => descriptor.Id.HardwareKey != "ignored";
        });
        DeviceId keyboard = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        pipeline.Provider.SimulateArrive(Layouts.Mouse(), "mouse");
        pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "ignored");

        await pipeline.StartAsync();

        Assert.AreEqual(keyboard, pipeline.Surface.Devices.Single().Id);
    }

    [TestMethod]
    public async Task ReturningDeviceIsReboundAndFlushed()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice device = pipeline.Device(id);
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(device);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        pipeline.Provider.SimulateDepart(id);
        await pipeline.AdvanceUntilAsync(() => changes.Count == 1);

        // disconnected devices stay attached and keep the latest frame
        pipeline.Render(BLUE);
        Assert.AreSame(device, pipeline.Surface.Devices.Single());

        pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.AdvanceUntilAsync(() => changes.Count == 2);
        await pipeline.WaitForWritesAsync(id, 6);

        Assert.AreSame(device, pipeline.Surface.Devices.Single());
        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.Departed, ConnectionChangeReason.Rebound }, changes.Select(x => x.Reason).ToArray());
        CollectionAssert.AreEqual(All(3, BLUE_BGRA), pipeline.Write(id, 2));
    }

    [TestMethod]
    public async Task ChangedLedsReplaceTheDevice()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(3), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice old = pipeline.Device(id);
        ConcurrentQueue<DevicesChangedEventArgs> surfaceChanges = new();
        pipeline.Surface.DevicesChanged += (_, args) => surfaceChanges.Enqueue(args);

        pipeline.Provider.SimulateArrive(Layouts.Keyboard(2), "keyboard");
        // the old device is detached before the new one is attached
        await pipeline.AdvanceUntilAsync(() => surfaceChanges.Count == 2);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 2);

        IRGBDevice replacement = pipeline.Device(id);
        Assert.AreEqual(DeviceConnectionState.Removed, old.ConnectionState);
        Assert.IsNull(old.Surface);
        Assert.HasCount(2, replacement.Leds);
        CollectionAssert.AreEqual(new[] { old }, surfaceChanges.SelectMany(x => x.Removed).ToArray());
        CollectionAssert.AreEqual(new[] { replacement }, surfaceChanges.SelectMany(x => x.Added).ToArray());
        CollectionAssert.AreEqual(All(2, RED_BGRA), pipeline.Write(id, 1));
    }

    [TestMethod]
    public async Task DisconnectedDeviceIsRemovedAfterRemoveAfter()
    {
        await using Pipeline pipeline = new(options => options.Watch.RemoveAfter = TimeSpan.FromSeconds(30));
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice device = pipeline.Device(id);

        pipeline.Provider.SimulateDepart(id);
        await pipeline.AdvanceUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.HasCount(1, pipeline.Surface.Devices);

        await TestTime.AdvanceUntilAsync(pipeline.Time, TimeSpan.FromSeconds(1), () => pipeline.Surface.Devices.IsEmpty);

        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.IsEmpty(pipeline.Provider.Devices);
        pipeline.Render(RED);
    }

    [TestMethod]
    public async Task RemovedDeviceLeavesTheSurfaceAndCanReturn()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice device = pipeline.Device(id);

        // only disconnected devices can be removed
        Assert.IsFalse(pipeline.Provider.Remove(device));

        pipeline.Provider.SimulateDepart(id);
        await pipeline.AdvanceUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.IsTrue(pipeline.Provider.Remove(device));
        Assert.IsEmpty(pipeline.Surface.Devices);
        Assert.IsNull(device.Surface);

        pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.AdvanceUntilAsync(() => pipeline.Surface.Devices.Length == 1);
        Assert.AreNotSame(device, pipeline.Device(id));
    }

    [TestMethod]
    public async Task FailedWritesDisconnectAndRebindTheDevice()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(pipeline.Device(id));

        pipeline.Provider.FailNextWrites(id, 3);
        pipeline.Render(RED);

        // the device is still present, so the fresh snapshot rebinds it and the frame is sent again
        await pipeline.AdvanceUntilAsync(() => (changes.Count == 2) && (pipeline.Provider.GetWrites(id).Length >= 3));

        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.WriteFailures, ConnectionChangeReason.Rebound }, changes.Select(x => x.Reason).ToArray());
        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 1));
    }

    [TestMethod]
    public async Task ReleasedControlKeepsTheLatestFrame()
    {
        await using Pipeline pipeline = new(options => options.SupportsControlHandoff = true);
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice device = pipeline.Device(id);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        await pipeline.Provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        pipeline.Render(BLUE);

        await pipeline.Provider.ResumeControlAsync();
        await pipeline.WaitForWritesAsync(id, 6);

        // the next change is the third write, so nothing was written while suspended
        pipeline.Render(BLUE, RED, BLUE);
        await pipeline.WaitForWritesAsync(id, 7);

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        CollectionAssert.AreEqual(All(3, BLUE_BGRA), pipeline.Write(id, 2));
        CollectionAssert.AreEqual(new[] { (1, RED_BGRA) }, pipeline.Write(id, 3));
    }

    #endregion
}
