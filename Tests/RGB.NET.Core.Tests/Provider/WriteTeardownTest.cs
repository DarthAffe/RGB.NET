using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

/// <summary>
/// The SDK is not released while a write or the completion of its pass uses it.
/// </summary>
[TestClass]
public class WriteTeardownTest
{
    #region Constants

    private static readonly Core.Color RED = new(1f, 1, 0, 0);

    // Long enough for a teardown that does not wait to get through
    private static readonly TimeSpan GRACE = TimeSpan.FromMilliseconds(50);

    #endregion

    #region Helper

    private static async Task<TestDeviceProvider> StartAsync(params string[] keys)
    {
        TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = new FakeTimeProvider() })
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
    public async Task AStopWaitsForAPassHangingPastTheStopTimeout()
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
        Task stop = Task.Run(() => provider.StopAsync());
        await Task.Delay(GRACE);
        Assert.DoesNotContain("disconnect", provider.Calls);

        // The write is done, the completion of its pass still uses the SDK
        gate.Set();
        Assert.IsTrue(completing.Wait(TestTime.TIMEOUT));
        await Task.Delay(GRACE);
        Assert.DoesNotContain("disconnect", provider.Calls);

        completionGate.Set();
        await stop.WaitAsync(TestTime.TIMEOUT);
        AssertOrder(provider, "write a", "pass", "disconnect");

        await provider.DisposeAsync();
    }

    #endregion
}
