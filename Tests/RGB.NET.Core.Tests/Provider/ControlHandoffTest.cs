using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class ControlHandoffTest
{
    #region Constants

    private static readonly TimeSpan DEBOUNCE = new DeviceWatchOptions().Debounce;
    private static readonly TimeSpan STEP = TimeSpan.FromSeconds(1);

    #endregion

    #region Tests

    [TestMethod]
    public async Task ReleaseSuspendsConnectedDevicesBeforeTheSdk()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a", "b");
        TestDevice a = (TestDevice)provider.Devices[0];
        TestDevice b = (TestDevice)provider.Devices[1];
        provider.ChannelWatcher.Depart(b.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => b.ConnectionState == DeviceConnectionState.Disconnected);
        a.ConnectionChanged += (_, args) => provider.Calls.Enqueue($"{args.NewState} {args.Reason}");

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, a.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Disconnected, b.ConnectionState);
        CollectionAssert.AreEqual(new[] { "Suspended ControlReleased", "release" }, provider.Calls.TakeLast(2).ToArray());

        // Nothing is written while the control is released
        a.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        a.Commit(false);
        await Task.Delay(50);
        Assert.IsEmpty(a.TestQueue.Batches);
    }

    [TestMethod]
    public async Task ResumeConnectsSuspendedDevicesWithAFlush()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a");
        TestDevice device = (TestDevice)provider.Devices.Single();
        await provider.ReleaseControlAsync();
        device.Leds[1].Color = new Core.Color(1f, 0, 0, 1);
        device.Commit(false);
        device.ConnectionChanged += (_, args) => provider.Calls.Enqueue($"{args.NewState} {args.Reason}");

        await provider.ResumeControlAsync();
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { "resume", "Connected ControlResumed" }, provider.Calls.TakeLast(2).ToArray());
        TestBatch flush = device.TestQueue.Batches[0];
        Assert.IsTrue(flush.IsFlush);
        Assert.HasCount(2, flush.Changed);
        Assert.AreEqual(new Core.Color(1f, 0, 0, 1), flush.Changed[1].Color);
    }

    [TestMethod]
    public async Task DevicesArrivingWhileReleasedAreSuspended()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        provider.Rebind = (_, _) => true;
        IRGBDevice a = provider.Devices.Single();
        provider.ChannelWatcher.Depart(a.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => a.ConnectionState == DeviceConnectionState.Disconnected);
        await provider.ReleaseControlAsync();

        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => (provider.Devices.Length == 2) && (a.ConnectionState != DeviceConnectionState.Disconnected));

        Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Suspended));

        await provider.ResumeControlAsync();
        Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Connected));
    }

    [TestMethod]
    public async Task WithoutHandoffTheDevicesAreOnlySuspended()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, false, "a");
        provider.Rebind = (_, _) => true;
        TestDevice device = (TestDevice)provider.Devices.Single();

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await Task.Delay(50);
        Assert.IsEmpty(device.TestQueue.Batches);

        // The release holds over a reconnect of the session
        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Suspended);

        await provider.ResumeControlAsync();
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.IsTrue(device.TestQueue.Batches[0].IsFlush);
        Assert.DoesNotContain("release", provider.Calls);
        Assert.DoesNotContain("resume", provider.Calls);
    }

    [TestMethod]
    public async Task ResumeWithoutAReleaseWritesEverythingAgainAndFindsDevicesListedLate()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        TestDevice a = (TestDevice)provider.Devices.Single();
        a.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        a.Commit(false);
        await TestTime.WaitUntilAsync(() => a.TestQueue.Batches.Count == 1);
        int enumerations = provider.EnumerateCount;

        // Like after a wake: the device lost its colors and the SDK lists another one without a notification
        provider.Present = [new("a"), new("b")];
        await provider.ResumeControlAsync();
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 2);
        await TestTime.WaitUntilAsync(() => a.TestQueue.Batches.Count == 2);

        Assert.AreEqual(enumerations + 1, provider.EnumerateCount);
        TestBatch flush = a.TestQueue.Batches[1];
        Assert.IsTrue(flush.IsFlush);
        Assert.HasCount(a.Leds.Count, flush.Changed);
        Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Connected));
        Assert.DoesNotContain("resume", provider.Calls);
    }

    [TestMethod]
    public async Task ResumeDoesNotWriteDevicesThatNeverGotAFrame()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a", "b");
        TestDevice a = (TestDevice)provider.Devices[0];
        TestDevice b = (TestDevice)provider.Devices[1];
        a.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        a.Commit(false);
        await TestTime.WaitUntilAsync(() => a.TestQueue.Batches.Count == 1);

        await provider.ReleaseControlAsync();
        await provider.ResumeControlAsync();
        await TestTime.WaitUntilAsync(() => a.TestQueue.Batches.Count == 2);
        await Task.Delay(50);

        Assert.IsTrue(a.TestQueue.Batches[1].IsFlush);
        Assert.IsEmpty(b.TestQueue.Batches);
    }

    [TestMethod]
    public async Task TheSdkIsOnlyCalledIfTheControlChanges()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a");

        await provider.ResumeControlAsync();
        await provider.ReleaseControlAsync();
        await provider.ReleaseControlAsync();
        await provider.ResumeControlAsync();
        await provider.ResumeControlAsync();

        Assert.AreEqual(1, provider.Calls.Count(x => x == "release"));
        Assert.AreEqual(1, provider.Calls.Count(x => x == "resume"));
    }

    [TestMethod]
    public async Task FailedReleaseConnectsTheDevicesAgain()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a");
        provider.OnRelease = () => throw new InvalidOperationException("SDK refused.");
        IRGBDevice device = provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionState> states = new();
        device.ConnectionChanged += (_, args) => states.Enqueue(args.NewState);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.ReleaseControlAsync());

        CollectionAssert.AreEqual(new[] { DeviceConnectionState.Suspended, DeviceConnectionState.Connected }, states.ToArray());

        provider.OnRelease = null;
        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
    }

    [TestMethod]
    public async Task FailedResumeKeepsTheDevicesSuspended()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a");
        await provider.ReleaseControlAsync();
        provider.OnResume = () => throw new InvalidOperationException("SDK refused.");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.ResumeControlAsync());

        Assert.AreEqual(DeviceConnectionState.Suspended, provider.Devices.Single().ConnectionState);
    }

    [TestMethod]
    public async Task ReleaseIsAppliedAgainAfterTheSessionReconnects()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = await StartAsync(time, "a");
        provider.Rebind = (_, _) => true;
        IRGBDevice device = provider.Devices.Single();
        await provider.ReleaseControlAsync();

        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Suspended);

        string[] calls = [.. provider.Calls];
        Assert.AreEqual("release", calls[Array.LastIndexOf(calls, "connect") + 1]);
        Assert.AreEqual(2, calls.Count(x => x == "release"));
    }

    [TestMethod]
    public async Task ALostSessionIsNotDisconnectedWhileTheControlIsResumed()
    {
        await using TestDeviceProvider provider = await StartAsync(new FakeTimeProvider(), "a");
        await provider.ReleaseControlAsync();
        TaskCompletionSource resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.OnResume = () => new ValueTask(resumed.Task);

        Task resume = provider.ResumeControlAsync();
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("resume"));
        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => provider.Devices.Single().ConnectionState == DeviceConnectionState.Disconnected);
        await Task.Delay(50);
        Assert.DoesNotContain("disconnect", provider.Calls);

        resumed.SetResult();
        await resume;
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("disconnect"));
    }

    [TestMethod]
    public async Task HandoffNeedsAStartedProvider()
    {
        await using TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = new FakeTimeProvider() }) { SupportsHandoff = true, Present = [new("a")] };

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.ReleaseControlAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.ResumeControlAsync());

        await provider.StartAsync();
        await provider.ReleaseControlAsync();
        await provider.StopAsync();
        await provider.StartAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);
    }

    #endregion

    #region Methods

    private static Task<TestDeviceProvider> StartAsync(FakeTimeProvider time, params string[] keys) => StartAsync(time, true, keys);

    private static async Task<TestDeviceProvider> StartAsync(FakeTimeProvider time, bool supportsHandoff, params string[] keys)
    {
        TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = time })
                                      {
                                          SupportsHandoff = supportsHandoff,
                                          Present = [.. keys.Select(x => new TestDescriptor(x))]
                                      };
        await provider.StartAsync();
        return provider;
    }

    #endregion
}
