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
/// The SDK is not released while a write or the completion of its pass uses it, and a hanging write does not block the other devices.
/// </summary>
[TestClass]
public class WriteTeardownTest
{
    #region Constants

    private static readonly Core.Color RED = new(1f, 1, 0, 0);

    // Long enough for a teardown that does not wait to get through
    private static readonly TimeSpan GRACE = TimeSpan.FromMilliseconds(50);

    private static readonly TimeSpan DEBOUNCE = new DeviceWatchOptions().Debounce;

    #endregion

    #region Helper

    private static Task<TestDeviceProvider> StartAsync(params string[] keys) => StartAsync(new FakeTimeProvider(), keys);

    private static async Task<TestDeviceProvider> StartAsync(FakeTimeProvider time, params string[] keys)
    {
        TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = time })
                                      {
                                          SupportsHandoff = true,
                                          Present = [.. keys.Select(x => new TestDescriptor(x))]
                                      };
        provider.PassCompleted = _ => provider.Calls.Enqueue("pass");
        await provider.StartAsync();
        return provider;
    }

    // The write of the device blocks until the gate is set
    private static void BlockWrites(TestDeviceProvider provider, TestDevice device, ManualResetEventSlim entered, ManualResetEventSlim gate)
        => device.TestQueue.DuringUpdate = () =>
        {
            entered.Set();
            gate.Wait(TestTime.TIMEOUT);
            provider.Calls.Enqueue($"write {device.Id.HardwareKey}");
        };

    private static void Write(TestDevice device)
    {
        device.Leds[0].Color = RED;
        device.Commit(false);
    }

    private static void AssertOrder(TestDeviceProvider provider, params string[] calls)
    {
        string[] recorded = [.. provider.Calls];
        int[] indices = [.. calls.Select(x => Array.IndexOf(recorded, x))];

        Assert.IsTrue(indices.All(x => x >= 0) && indices.SequenceEqual(indices.Order()), $"Expected {string.Join(", ", calls)} in order, got {string.Join(", ", recorded)}.");
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task ALostSessionIsDisconnectedAfterTheRunningWrite()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        await using TestDeviceProvider provider = await StartAsync("a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        BlockWrites(provider, device, entered, gate);

        Write(device);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        provider.LoseSession();
        await Task.Delay(GRACE);

        Assert.DoesNotContain("disconnect", provider.Calls);

        gate.Set();
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("disconnect"));
        AssertOrder(provider, "write a", "pass", "disconnect");
    }

    [TestMethod]
    public async Task TheControlIsReleasedAfterTheRunningWrite()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        await using TestDeviceProvider provider = await StartAsync("a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        BlockWrites(provider, device, entered, gate);

        Write(device);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        Task release = Task.Run(() => provider.ReleaseControlAsync());
        await Task.Delay(GRACE);

        Assert.DoesNotContain("release", provider.Calls);

        gate.Set();
        await release.WaitAsync(TestTime.TIMEOUT);
        AssertOrder(provider, "write a", "pass", "release");
    }

    [TestMethod]
    public async Task ASessionLostByAWriteIsDisconnectedAfterThePass()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        await using TestDeviceProvider provider = await StartAsync("a", "b");
        TestDevice a = (TestDevice)provider.Devices[0];
        TestDevice b = (TestDevice)provider.Devices[1];

        // Both are on the default loop, a is written first in the pass and loses the session, b is still written after it
        a.TestQueue.Result = UpdateResult.SessionLost;
        BlockWrites(provider, b, entered, gate);

        Write(a);
        Write(b);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        await Task.Delay(GRACE);

        Assert.DoesNotContain("disconnect", provider.Calls);

        gate.Set();
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("disconnect"));
        AssertOrder(provider, "write b", "pass", "disconnect");
    }

    [TestMethod]
    public async Task TheSdkWaitsForAHangingPassButTheCallerCanLeave()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        using ManualResetEventSlim completing = new();
        using ManualResetEventSlim completionGate = new();
        TestDeviceProvider provider = await StartAsync("a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        provider.Loop().StopTimeout = TimeSpan.FromMilliseconds(10);
        BlockWrites(provider, device, entered, gate);
        provider.PassCompleted = _ =>
        {
            completing.Set();
            completionGate.Wait(TestTime.TIMEOUT);
            provider.Calls.Enqueue("pass");
        };

        Write(device);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        using (CancellationTokenSource cts = new(GRACE))
            await Assert.ThrowsAsync<OperationCanceledException>(() => provider.StopAsync(cts.Token));

        // The devices are gone at once, the SDK is not released yet
        await TestTime.WaitUntilAsync(() => provider.Devices.IsEmpty);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual(ProviderState.Stopping, provider.State);
        Assert.DoesNotContain("disconnect", provider.Calls);

        // Another stop waits for the running one, the completion of the pass still uses the SDK after the write
        Task stop = provider.StopAsync();
        gate.Set();
        Assert.IsTrue(completing.Wait(TestTime.TIMEOUT));
        await Task.Delay(GRACE);
        Assert.DoesNotContain("disconnect", provider.Calls);
        Assert.IsFalse(stop.IsCompleted);

        completionGate.Set();
        await stop.WaitAsync(TestTime.TIMEOUT);
        AssertOrder(provider, "write a", "pass", "disconnect");
        Assert.AreEqual(ProviderState.Stopped, provider.State);

        await provider.DisposeAsync();
    }

    [TestMethod]
    public async Task ADisposeWithAHangingWriteReturnsInTimeAndRemovesTheDevices()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        TestLogger logger = new();
        TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = new FakeTimeProvider() }, logger)
                                      {
                                          Present = [new("a"), new("b")],
                                          DisposeTimeout = TimeSpan.FromMilliseconds(200)
                                      };
        await provider.StartAsync();
        TestDevice a = (TestDevice)provider.Devices[0];
        TestDevice b = (TestDevice)provider.Devices[1];
        provider.Loop().StopTimeout = TimeSpan.FromMilliseconds(10);
        ConcurrentQueue<DevicesChangedEventArgs> changes = new();
        provider.DevicesChanged += (_, args) => changes.Enqueue(args);
        BlockWrites(provider, a, entered, gate);

        Write(a);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        await provider.DisposeAsync().AsTask().WaitAsync(TestTime.TIMEOUT);

        Assert.AreEqual(1, logger.Count(2003));
        Assert.AreEqual(ProviderState.Stopping, provider.State);
        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(DeviceConnectionState.Removed, b.ConnectionState);
        Assert.HasCount(2, changes.Single().Removed);
        Assert.DoesNotContain("disconnect", provider.Calls);

        // The teardown goes on in the background
        gate.Set();
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Stopped);
        AssertOrder(provider, "write a", "disconnect");
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => provider.StartAsync());
    }

    [TestMethod]
    public async Task AHangingWriteDoesNotBlockTheOtherDevices()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a", "b");
        TestDevice a = (TestDevice)provider.Devices[0];
        TestDevice b = (TestDevice)provider.Devices[1];
        ConcurrentQueue<DeviceConnectionChangedEventArgs> states = new();
        b.ConnectionChanged += (_, args) => states.Enqueue(args);

        // Both are on the default loop, the write of a never returns until the gate is set
        BlockWrites(provider, a, entered, gate);
        Write(a);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));

        provider.ChannelWatcher.Depart(b.Id);
        provider.ChannelWatcher.Arrive(new TestDescriptor("c"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 3);

        Assert.AreEqual(DeviceConnectionState.Disconnected, states.Single().NewState);
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices[2].ConnectionState);

        // The queue of b is released once the write is done, Remove does not wait for it
        Assert.IsTrue(provider.Remove(b));
        Assert.HasCount(2, provider.Devices);
        Assert.DoesNotContain("dispose b", provider.Calls);

        gate.Set();
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("dispose b"));
        AssertOrder(provider, "write a", "pass", "dispose b");
    }

    [TestMethod]
    public async Task AReturningDeviceIsReboundAfterItsRunningWrite()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        provider.Rebind = (_, _) => true;
        TestDevice device = (TestDevice)provider.Devices.Single();
        BlockWrites(provider, device, entered, gate);

        Write(device);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        provider.ChannelWatcher.Depart(device.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Disconnected);

        // The old transport is still written
        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        time.Advance(DEBOUNCE);
        await Task.Delay(GRACE);
        Assert.DoesNotContain("rebind a", provider.Calls);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        gate.Set();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Connected);
        AssertOrder(provider, "write a", "pass", "rebind a");
    }

    [TestMethod]
    public async Task AStopReleasesTheQueuesAfterTheRunningWrite()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        TestDeviceProvider provider = await StartAsync("a", "b");
        TestDevice a = (TestDevice)provider.Devices[0];
        provider.Loop().StopTimeout = TimeSpan.FromMilliseconds(10);
        BlockWrites(provider, a, entered, gate);

        Write(a);
        Assert.IsTrue(entered.Wait(TestTime.TIMEOUT));
        Task stop = Task.Run(() => provider.StopAsync());
        await Task.Delay(GRACE);

        // The devices are gone, their queues and the SDK wait for the write
        Assert.IsEmpty(provider.Devices);
        Assert.DoesNotContain("dispose a", provider.Calls);
        Assert.DoesNotContain("dispose b", provider.Calls);
        Assert.DoesNotContain("disconnect", provider.Calls);

        gate.Set();
        await stop.WaitAsync(TestTime.TIMEOUT);
        AssertOrder(provider, "write a", "pass", "dispose a", "disconnect");
        AssertOrder(provider, "write a", "pass", "dispose b", "disconnect");

        await provider.DisposeAsync();
    }

    #endregion
}
