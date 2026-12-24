using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

/// <summary>
/// One test per rule of the reconciler: add, rebind, replace, depart, remove, write failures and session loss.
/// </summary>
[TestClass]
public class DeviceReconcileTest
{
    #region Constants

    private static readonly TimeSpan DEBOUNCE = new DeviceWatchOptions().Debounce;
    private static readonly TimeSpan STEP = TimeSpan.FromSeconds(1);

    #endregion

    #region Tests

    [TestMethod]
    public async Task UnknownDeviceIsAddedAfterTheDebounce()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);

        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        await Task.Delay(50);
        Assert.HasCount(1, provider.Devices);

        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 2);

        IRGBDevice added = changes.Single().Added.Single();
        Assert.AreEqual("Test:b", added.Id.ToString());
        Assert.AreEqual(DeviceConnectionState.Connected, added.ConnectionState);
    }

    [TestMethod]
    public async Task SnapshotChangesRaiseOneDevicesChanged()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);

        provider.Present = [new("a"), new("b"), new("c")];
        provider.ChannelWatcher.RequestSnapshot();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 3);

        CollectionAssert.AreEqual(new[] { "Test:b", "Test:c" }, changes.Single().Added.Select(x => x.Id.ToString()).ToArray());
        Assert.IsEmpty(changes.Single().Removed);
    }

    [TestMethod]
    public async Task FailedDeviceIsRetriedAndLoggedOncePerStreak()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")] };
        bool fail = true;
        provider.Device = descriptor => fail ? throw new InvalidOperationException("Broken firmware.")
                                             : TestDevice.CreateForProvider(descriptor.Id, provider.NameOf(descriptor), provider.Loop());

        await provider.StartAsync();
        Assert.AreEqual(1, logger.Count(2031));

        // Every new report tries again, but only the first failure is an error
        provider.ChannelWatcher.RequestSnapshot();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => logger.Count(2037) == 1);
        Assert.AreEqual(1, logger.Count(2031));

        // A departure ends the streak
        provider.ChannelWatcher.Depart(new TestDescriptor("a").Id);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => logger.Count(2031) == 2);

        // So does a new session
        provider.LoseSession();
        await TestTime.AdvanceUntilAsync(time, STEP, () => logger.Count(2031) == 3);
        Assert.AreEqual(1, logger.Count(2037));

        fail = false;
        provider.ChannelWatcher.RequestSnapshot();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 1);
        Assert.AreEqual(3, logger.Count(2031));
    }

    [TestMethod]
    public async Task DepartedDeviceIsKeptDisconnected()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => !states.IsEmpty);

        DeviceConnectionChangedEventArgs args = states.Single();
        Assert.AreEqual(DeviceConnectionState.Disconnected, args.NewState);
        Assert.AreEqual(ConnectionChangeReason.Departed, args.Reason);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.IsEmpty(changes);
    }

    [TestMethod]
    public async Task DeviceMissingFromASnapshotIsDisconnected()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a", "b");
        IRGBDevice a = provider.Devices[0];
        IRGBDevice b = provider.Devices[1];

        provider.Present = [new("b")];
        provider.ChannelWatcher.RequestSnapshot();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => a.ConnectionState == DeviceConnectionState.Disconnected);

        Assert.AreEqual(DeviceConnectionState.Connected, b.ConnectionState);
        Assert.HasCount(2, provider.Devices);
    }

    [TestMethod]
    public async Task ReturningDeviceIsReboundAndFlushed()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        provider.Rebind = (_, _) => true;
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => states.Count == 1);

        // Nothing is written while the device is disconnected
        device.Leds[1].Color = new Core.Color(1f, 0, 0, 1);
        device.Commit(false);
        await Task.Delay(50);
        Assert.HasCount(1, device.TestQueue.Batches);

        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => states.Count == 2);
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 2);

        CollectionAssert.AreEqual(new[] { (DeviceConnectionState.Disconnected, ConnectionChangeReason.Departed), (DeviceConnectionState.Connected, ConnectionChangeReason.Rebound) },
                                  states.Select(x => (x.NewState, x.Reason)).ToArray());
        TestBatch flush = device.TestQueue.Batches[1];
        Assert.IsTrue(flush.IsFlush);
        Assert.HasCount(2, flush.Changed);
        Assert.AreEqual(new Core.Color(1f, 0, 0, 1), flush.Changed[1].Color);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.Contains("rebound a", provider.Calls);
        Assert.IsEmpty(changes);
    }

    [TestMethod]
    public async Task ReturningDeviceThatNeverGotAFrameIsReboundWithoutWriting()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        provider.Rebind = (_, _) => true;
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);
        int rebinds = 0;
        device.TestQueue.Rebound = () => Interlocked.Increment(ref rebinds);

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => states.Count == 1);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => states.Count == 2);
        await TestTime.WaitUntilAsync(() => Volatile.Read(ref rebinds) == 1);

        // Like a device nothing renders to: it keeps what it shows instead of being turned off
        await Task.Delay(50);
        Assert.IsEmpty(device.TestQueue.Batches);

        // The first frame is still written completely
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);
        Assert.IsTrue(device.TestQueue.Batches[0].IsFlush);
        Assert.HasCount(device.Leds.Count, device.TestQueue.Batches[0].Changed);
    }

    [TestMethod]
    public async Task ReturningDeviceIsReplacedIfItCantBeRebound()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        IRGBDevice device = provider.Devices.Single();

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Single() != device);

        IRGBDevice replacement = provider.Devices.Single();
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Connected, replacement.ConnectionState);
        Assert.AreEqual(device.DeviceInfo.DeviceName, replacement.DeviceInfo.DeviceName);
        CollectionAssert.AreEqual(new[] { device }, changes.Single().Removed.ToArray());
        CollectionAssert.AreEqual(new[] { replacement }, changes.Single().Added.ToArray());
        Assert.Contains("dispose a", provider.Calls);
    }

    [TestMethod]
    public async Task ChangesOfDevicesCreatedInTheSameBatchAreNotRaised()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = new();
        provider.DeviceConnectionChanged += (_, args) => states.Enqueue(args);

        // Created and departed, and created and replaced, in one batch
        int forwarded = provider.ForwardedEvents;
        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        provider.ChannelWatcher.Depart(new TestDescriptor("b").Id);
        provider.ChannelWatcher.Arrive(new TestDescriptor("c") { LedSignature = LedSetSignature.From(LedId.Keyboard_A) });
        provider.ChannelWatcher.Arrive(new TestDescriptor("c") { LedSignature = LedSetSignature.From(LedId.Keyboard_B) });

        // The debounce only holds a burst together if the whole burst got through before the time moves on
        await TestTime.WaitUntilAsync(() => provider.ForwardedEvents == (forwarded + 4));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => !changes.IsEmpty);

        DevicesChangedEventArgs args = changes.Single();
        Assert.HasCount(2, args.Added);
        Assert.IsEmpty(args.Removed);
        Assert.IsEmpty(states);
        Assert.AreEqual(DeviceConnectionState.Disconnected, args.Added.Single(x => x.Id.HardwareKey == "b").ConnectionState);
        Assert.AreEqual(2, provider.Calls.Count(x => x == "create c"));
    }

    [TestMethod]
    public async Task DeviceWithOtherLedsIsReplaced()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time))
        {
            Present = [new TestDescriptor("a") { LedSignature = LedSetSignature.From(LedId.Keyboard_A) }],
            Rebind = (_, _) => true
        };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        // The same LEDs change nothing
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { LedSignature = LedSetSignature.From(LedId.Keyboard_A) });
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { LedSignature = LedSetSignature.From(LedId.Keyboard_A, LedId.Keyboard_B) });
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Single() != device);

        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual(2, provider.Calls.Count(x => x == "create a"));
        Assert.DoesNotContain("rebind a", provider.Calls);
    }

    [TestMethod]
    public async Task ReturningDeviceWithAnotherUsbIdIsReplaced()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time))
        {
            Present = [new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0001) }],
            Rebind = (_, _) => true
        };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        // The same USB id is rebound
        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0001) });
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Connected);
        Assert.AreSame(device, provider.Devices.Single());

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0002) });
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Single() != device);

        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual(2, provider.Calls.Count(x => x == "create a"));
        Assert.AreEqual(1, provider.Calls.Count(x => x == "rebind a"));
    }

    [TestMethod]
    public async Task AConnectedDeviceWhoseHardwareIsSwappedIsReplaced()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time))
        {
            Present = [new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0001) }],
            Rebind = (_, _) => true
        };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        // Users can rename some devices and the USB id might be unknown for a moment, both do not mean other hardware
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0001), Model = "Renamed" });
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));

        // Swapped between two snapshots, so the departure is never reported
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { UsbId = new UsbId(0x1234, 0x0002) });
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Single() != device);

        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);
        Assert.AreEqual(2, provider.Calls.Count(x => x == "create a"));
        Assert.DoesNotContain("rebind a", provider.Calls);
    }

    [TestMethod]
    public async Task AFailedRebindKeepsTheDeviceAndIsTriedAgainWithAGrowingDelay()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        ConcurrentQueue<DateTimeOffset> rebinds = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")] };
        provider.Rebind = (_, _) =>
        {
            rebinds.Enqueue(time.GetUtcNow());
            return rebinds.Count > 3 ? true : throw new InvalidOperationException("Used by another application.");
        };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => device.ConnectionState != DeviceConnectionState.Disconnected);

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.IsEmpty(changes);
        Assert.AreEqual(1, provider.Calls.Count(x => x == "create a"));

        DateTimeOffset[] times = [.. rebinds];
        Assert.HasCount(4, times);
        for (int i = 1; i < times.Length; i++)
            Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(1 << (i - 1)), times[i] - times[i - 1]);

        // Only the first failure in a row is an error
        Assert.AreEqual(1, logger.Count(2036));
        Assert.AreEqual(2, logger.Count(2042));
    }

    [TestMethod]
    public async Task DisconnectedDeviceIsRemovedAfterRemoveAfter()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.Watch.RemoveAfter = TimeSpan.FromSeconds(30))) { Present = [new("a")] };
        await provider.StartAsync();
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        IRGBDevice device = provider.Devices.Single();

        // Before the departure, the event is raised after the timer started
        DateTimeOffset departed = time.GetUtcNow();
        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.IsEmpty);

        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(30), time.GetUtcNow() - departed);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { device }, changes.Single().Removed.ToArray());
        Assert.Contains("dispose a", provider.Calls);
    }

    [TestMethod]
    public async Task ReturningDeviceIsNotRemovedAfterRemoveAfter()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.Watch.RemoveAfter = TimeSpan.FromSeconds(30))) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Connected);

        time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50);

        Assert.AreSame(device, provider.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    [TestMethod]
    public async Task RemoveRemovesOnlyDisconnectedDevices()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        ConcurrentQueue<DevicesChangedEventArgs> changes = Record(provider);
        IRGBDevice device = provider.Devices.Single();

        Assert.IsFalse(provider.Remove(device));
        Assert.IsFalse(provider.Remove(TestDevice.CreateRow(1, hardwareKey: "a")));

        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);

        Assert.IsTrue(provider.Remove(device));
        Assert.IsFalse(provider.Remove(device));
        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { device }, changes.Single().Removed.ToArray());
        Assert.Contains("dispose a", provider.Calls);
    }

    [TestMethod]
    public async Task RepeatedWriteFailuresDisconnectAndRequestASnapshotAfterTheReconnectDelay()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        // Logged before the delay starts, the event is raised after it
        ConcurrentQueue<(DateTimeOffset Time, int EnumerateCount)> disconnects = new();
        logger.Logged = id => { if (id == 2033) disconnects.Enqueue((time.GetUtcNow(), provider.EnumerateCount)); };

        // The device is gone, but the watcher did not notice
        provider.Present = [];
        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);

        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => !states.IsEmpty && (provider.EnumerateCount == 2));
        Assert.AreEqual(1, disconnects.Single().EnumerateCount);
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(1), time.GetUtcNow() - disconnects.Single().Time);

        // The loop may retry once more before the device is paused
        Assert.IsTrue(device.TestQueue.Batches.Count >= provider.CurrentOptions.Watch.FailuresUntilDisconnected);
        Assert.AreEqual(ConnectionChangeReason.WriteFailures, states.Single().Reason);
        Assert.AreSame(device, provider.Devices.Single());
    }

    [TestMethod]
    public async Task ADeviceThatCannotBeWrittenIsConnectedAgainWithAGrowingDelay()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        ConcurrentQueue<DateTimeOffset> disconnects = new();
        ConcurrentQueue<DateTimeOffset> rebinds = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")] };
        provider.Rebind = (_, _) =>
        {
            rebinds.Enqueue(time.GetUtcNow());
            return true;
        };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();

        // Logged before the delay starts, the event is raised after it
        logger.Logged = id => { if (id == 2033) disconnects.Enqueue(time.GetUtcNow()); };

        // Present, but every write fails
        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => logger.Count(2034) >= 3);

        AssertReconnectDelays(logger, 1, 2, 4);

        // No upper bound, the time advances independent of the provider
        DateTimeOffset[] starts = [.. disconnects];
        DateTimeOffset[] ends = [.. rebinds];
        for (int i = 0; i < 3; i++)
            Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(1 << i), ends[i] - starts[i]);
    }

    [TestMethod]
    public async Task AClockSetBackDoesNotKeepAFailingDeviceAway()
    {
        FakeTimeProvider time = new();
        SetBackClock clock = new(time);
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = clock }, logger) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();

        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => logger.Count(2039) >= 1);
        device.TestQueue.Result = UpdateResult.Ok;

        // Far more than the wait can advance before its timeout
        TimeSpan setBack = TimeSpan.FromHours(1);
        DateTimeOffset start = time.GetUtcNow();
        clock.Offset = -setBack;
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => device.ConnectionState == DeviceConnectionState.Connected);

        Assert.IsLessThan(setBack, time.GetUtcNow() - start);
    }

    [TestMethod]
    public async Task ASuccessfulWriteStartsTheReconnectDelayOver()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        using ManualResetEventSlim succeeded = new();

        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => logger.Count(2039) >= 2);

        // The second reconnect writes fine, a write from before the disconnect does not count
        await device.TestQueue.WaitForWriteAsync();
        device.TestQueue.Result = UpdateResult.Ok;
        provider.Loop().WriteSucceeded += _ => succeeded.Set();
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => succeeded.IsSet);

        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 0, 0, 1);
        device.Commit(false);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => logger.Count(2039) >= 3);

        AssertReconnectDelays(logger, 1, 2, 1);
    }

    [TestMethod]
    public async Task WithoutReconnectRetryAFailingDeviceStaysDisconnectedUntilItReturns()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.Watch.ReconnectRetry.Enabled = false)) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        device.TestQueue.Result = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => !states.IsEmpty);

        // Reported again, but not taken back
        provider.ChannelWatcher.RequestSnapshot();
        time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        device.TestQueue.Result = UpdateResult.Ok;
        provider.ChannelWatcher.Depart(device.Id);
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Connected);
    }

    [TestMethod]
    public async Task RepeatedlyFailedUpdatePassesDisconnect()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        // The queue writes into the buffer of the SDK, but its flush fails
        provider.Present = [];
        provider.PassResult = UpdateResult.Retry;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);

        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => !states.IsEmpty);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => provider.EnumerateCount == 2);

        // Every failed flush sends the queue again
        Assert.IsTrue(device.TestQueue.Batches.Count >= provider.CurrentOptions.Watch.FailuresUntilDisconnected);
        Assert.AreEqual(ConnectionChangeReason.WriteFailures, states.Single().Reason);
    }

    [TestMethod]
    public async Task DeviceGoneFromAnUpdatePassDisconnectsAtOnce()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        provider.PassResult = UpdateResult.DeviceGone;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => !states.IsEmpty);

        Assert.HasCount(1, device.TestQueue.Batches);
        Assert.AreEqual(ConnectionChangeReason.Departed, states.Single().Reason);
    }

    [TestMethod]
    public async Task DeviceGoneDisconnectsAtOnce()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = Record(device);

        device.TestQueue.Result = UpdateResult.DeviceGone;
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => !states.IsEmpty);

        Assert.HasCount(1, device.TestQueue.Batches);
        Assert.AreEqual(DeviceConnectionState.Disconnected, states.Single().NewState);
        Assert.AreEqual(ConnectionChangeReason.Departed, states.Single().Reason);
    }

    [TestMethod]
    public async Task SessionLossDisconnectsAllDevicesAndRestoresThem()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a", "b");
        provider.Rebind = (_, _) => true;
        IRGBDevice[] devices = [.. provider.Devices];
        ConcurrentQueue<DeviceConnectionChangedEventArgs>[] states = [.. devices.Select(x => Record((TestDevice)x))];

        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => devices.All(x => x.ConnectionState == DeviceConnectionState.Disconnected));
        await TestTime.AdvanceUntilAsync(time, STEP, () => states.All(x => x.Count == 2));

        foreach (ConcurrentQueue<DeviceConnectionChangedEventArgs> deviceStates in states)
            CollectionAssert.AreEqual(new[] { (DeviceConnectionState.Disconnected, ConnectionChangeReason.SessionLost), (DeviceConnectionState.Connected, ConnectionChangeReason.SessionRestored) },
                                      deviceStates.Select(x => (x.NewState, x.Reason)).ToArray());
        CollectionAssert.AreEqual(devices, provider.Devices.ToArray());
    }

    #endregion

    #region Methods

    private static async Task<TestDeviceProvider> StartAsync(FakeTimeProvider time, params string[] keys)
    {
        TestDeviceProvider provider = new(Options(time)) { Present = [.. keys.Select(x => new TestDescriptor(x))] };
        await provider.StartAsync();
        return provider;
    }

    private static RGBDeviceProviderOptions Options(FakeTimeProvider time, Action<RGBDeviceProviderOptions> configure = null)
    {
        RGBDeviceProviderOptions options = new() { TimeProvider = time };
        configure?.Invoke(options);
        return options;
    }

    /// <summary>
    /// Checks the first delays the provider started, there might be more by the time the test looks at them.
    /// </summary>
    private static void AssertReconnectDelays(TestLogger logger, params int[] seconds)
    {
        string[] delays = [.. logger.Entries.Where(x => x.EventId == 2039).Select(x => x.Message).Take(seconds.Length)];
        Assert.HasCount(seconds.Length, delays);
        for (int i = 0; i < seconds.Length; i++)
            Assert.Contains($" in {TimeSpan.FromSeconds(seconds[i])} (", delays[i]);
    }

    private static ConcurrentQueue<DevicesChangedEventArgs> Record(IRGBDeviceProvider provider)
    {
        ConcurrentQueue<DevicesChangedEventArgs> changes = new();
        provider.DevicesChanged += (_, args) => changes.Enqueue(args);
        return changes;
    }

    private static ConcurrentQueue<DeviceConnectionChangedEventArgs> Record(IRGBDevice device)
    {
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = new();
        device.ConnectionChanged += (_, args) => states.Enqueue(args);
        return states;
    }

    #endregion

    /// <summary>
    /// A clock whose wall time can be set back, the monotonic time and the timers keep running.
    /// </summary>
    private sealed class SetBackClock(FakeTimeProvider time) : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => time.GetUtcNow() + Offset;
        public override long GetTimestamp() => time.GetTimestamp();
        public override long TimestampFrequency => time.TimestampFrequency;
        public override TimeZoneInfo LocalTimeZone => time.LocalTimeZone;
        public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period) => time.CreateTimer(callback, state, dueTime, period);
    }
}
