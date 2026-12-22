using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class RGBDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan STEP = TimeSpan.FromSeconds(1);

    #endregion

    #region Tests

    [TestMethod]
    public void ProviderInterfaceCantBeImplementedOutsideOfCore()
    {
        PropertyInfo marker = typeof(IRGBDeviceProvider).GetProperty("IsCoreImplementation", BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(marker);
        Assert.IsTrue(marker.GetMethod.IsAssembly);
        Assert.IsTrue(marker.GetMethod.IsAbstract);
    }

    [TestMethod]
    public async Task StartReturnsTheDevicesOfTheFirstSnapshot()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a"), new("b")] };

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Problems);
        CollectionAssert.AreEqual(new[] { "Test:a", "Test:b" }, result.Devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(result.Devices.ToArray(), provider.Devices.ToArray());
        foreach (IRGBDevice device in result.Devices)
        {
            Assert.AreSame(provider, device.Provider);
            Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
            Assert.HasCount(2, device.Leds);
        }
    }

    [TestMethod]
    public async Task StartRaisesStateChangesAndOneDevicesChanged()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a"), new("b")] };
        ConcurrentQueue<ProviderStateChangedEventArgs> states = new();
        ConcurrentQueue<DevicesChangedEventArgs> changes = new();
        provider.StateChanged += (_, args) => states.Enqueue(args);
        provider.DevicesChanged += (_, args) => changes.Enqueue(args);

        await provider.StartAsync();

        CollectionAssert.AreEqual(new[] { (ProviderState.Stopped, ProviderState.Connecting), (ProviderState.Connecting, ProviderState.Ready) },
                                  states.Select(x => (x.OldState, x.NewState)).ToArray());
        Assert.HasCount(1, changes);
        CollectionAssert.AreEqual(provider.Devices.ToArray(), changes.Single().Added.ToArray());
        Assert.IsEmpty(changes.Single().Removed);
    }

    [TestMethod]
    public async Task ArrivedDevicesAreAdded()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        ConcurrentQueue<DevicesChangedEventArgs> changes = new();
        await provider.StartAsync();
        provider.DevicesChanged += (_, args) => changes.Enqueue(args);

        provider.ChannelWatcher.Arrive(new TestDescriptor("a"));
        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        await TestTime.AdvanceUntilAsync(time, provider.CurrentOptions.Watch.Debounce, () => provider.Devices.Length == 2);

        Assert.AreEqual("Test:b", provider.Devices[1].Id.ToString());
        Assert.AreEqual("Test:b", changes.Single().Added.Single().Id.ToString());
        Assert.AreEqual(1, provider.Calls.Count(x => x == "create a"));
    }

    [TestMethod]
    public async Task DeviceNamesAreUniqueAndStable()
    {
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [a, b] };

        await provider.StartAsync();
        CollectionAssert.AreEqual(new[] { "Test Test", "Test Test (2)" }, provider.Devices.Select(x => x.DeviceInfo.DeviceName).ToArray());

        await provider.StopAsync();
        provider.Present = [b, a];
        await provider.StartAsync();
        CollectionAssert.AreEqual(new[] { "Test Test (2)", "Test Test" }, provider.Devices.Select(x => x.DeviceInfo.DeviceName).ToArray());
        Assert.AreEqual("Test Test (3)", provider.NameOf(new TestDescriptor("c")));
    }

    [TestMethod]
    public async Task ADeviceGetsANewNameWhenItsModelChanges()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider()));
        TestDescriptor generic = new TestDescriptor("a") with { Model = "Generic" };

        Assert.AreEqual("Test Generic", provider.NameOf(generic));
        Assert.AreEqual("Test Test", provider.NameOf(new TestDescriptor("a")));
        Assert.AreEqual("Test Test", provider.NameOf(new TestDescriptor("a")));

        // The old name is free again
        Assert.AreEqual("Test Generic", provider.NameOf(new TestDescriptor("b") with { Model = "Generic" }));
    }

    [TestMethod]
    public async Task DeviceTypesAndFilterSelectTheDevices()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider(), options =>
        {
            options.DeviceTypes = RGBDeviceType.Keyboard;
            options.DeviceFilter = descriptor => descriptor.Id.HardwareKey != "c";
        }))
        {
            Present = [new("a", RGBDeviceType.Keyboard), new("b", RGBDeviceType.Mouse), new("c", RGBDeviceType.Keyboard)]
        };

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual("Test:a", result.Devices.Single().Id.ToString());
        Assert.IsEmpty(result.Problems);
        Assert.IsFalse(provider.Calls.Any(x => x is "create b" or "create c"));
    }

    [TestMethod]
    public async Task FailingDeviceIsReportedAsProblem()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a"), new("b")] };
        Func<TestDescriptor, RGBDevice> create = descriptor => TestDevice.CreateForProvider(descriptor.Id, provider.NameOf(descriptor), provider.Loop());
        provider.Device = descriptor => descriptor.Key == "b" ? throw new IOException("Device busy.") : create(descriptor);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual("Test:a", result.Devices.Single().Id.ToString());
        ProviderProblem problem = result.Problems.Single();
        Assert.AreEqual(ProviderProblemKind.DeviceFailed, problem.Kind);
        Assert.AreEqual(new DeviceId("Test", "b"), problem.Device);
        Assert.IsInstanceOfType<IOException>(problem.Exception);
    }

    [TestMethod]
    public async Task FailedConnectReturnsUnavailableAndRetries()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        provider.Connect = _ => provider.ConnectCount <= 2 ? throw new DllNotFoundException("SDK.dll") : ValueTask.CompletedTask;

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(ProviderProblemKind.SdkNotFound, result.Problems.Single().Kind);
        Assert.AreSame(result.Problems.Single(), provider.Problem);

        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 1);
        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.AreEqual(3, provider.ConnectCount);
        Assert.IsFalse(provider.Calls.Contains("disconnect"));
        Assert.IsNull(provider.Problem);
    }

    [TestMethod]
    public async Task FailedConnectsReportTheKindOfTheirException()
    {
        (Exception Exception, ProviderProblemKind Kind)[] cases =
        [
            (new RGBDeviceException("Denied.") { Kind = ProviderProblemKind.AccessDenied }, ProviderProblemKind.AccessDenied),
            (new RGBDeviceException("Wrapped.", new SocketException()), ProviderProblemKind.ServiceUnavailable),
            (new RGBDeviceException("Unknown."), ProviderProblemKind.Other),
            (new SocketException(), ProviderProblemKind.ServiceUnavailable),
            (new HttpRequestException(), ProviderProblemKind.ServiceUnavailable),
            (new IOException("Pipe is broken."), ProviderProblemKind.ServiceUnavailable),
            (new FileNotFoundException(), ProviderProblemKind.Other),
            (new DllNotFoundException(), ProviderProblemKind.SdkNotFound),
            (new UnauthorizedAccessException(), ProviderProblemKind.AccessDenied),
            (new TimeoutException(), ProviderProblemKind.Timeout),
            (new InvalidOperationException("Wrapped.", new UnauthorizedAccessException()), ProviderProblemKind.AccessDenied),
            (new InvalidOperationException("Unknown."), ProviderProblemKind.Other)
        ];

        foreach ((Exception exception, ProviderProblemKind kind) in cases)
        {
            await using TestDeviceProvider provider = new(Options(new FakeTimeProvider(), options => options.SessionRetry.Enabled = false));
            provider.Connect = _ => throw exception;

            ProviderStartResult result = await provider.StartAsync();

            Assert.AreEqual(kind, result.Problems.Single().Kind, exception.GetType().Name);
        }
    }

    [TestMethod]
    public async Task FailedConnectIsNotRetriedWithoutRetries()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.SessionRetry.Enabled = false));
        provider.Connect = _ => throw new RGBDeviceException("Service not running.") { Kind = ProviderProblemKind.ServiceUnavailable };

        ProviderStartResult result = await provider.StartAsync();
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);

        for (int i = 0; i < 60; i++)
            time.Advance(STEP);
        await Task.Delay(50);

        Assert.AreEqual(ProviderState.Unavailable, provider.State);
        Assert.AreEqual(1, provider.ConnectCount);
    }

    [TestMethod]
    public async Task LostSessionIsRetriedWithoutWatching()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.Watch.Enabled = false)) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        await TestTime.WaitUntilAsync(() => provider.EnumerationsEnded == 1);

        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Lost);
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Calls.Contains("rebound a"));

        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.AreEqual(2, provider.Calls.Count(x => x == "watch"));
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);
    }

    [TestMethod]
    public async Task ASecondExclusiveProviderConnectsOnceTheFirstStopped()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider first = new(Options(time)) { Present = [new("a")], IsExclusive = true };
        await using TestDeviceProvider second = new(Options(time)) { Present = [new("b")], IsExclusive = true };
        Assert.AreEqual(ProviderState.Ready, (await first.StartAsync()).State);

        ProviderStartResult result = await second.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
        Assert.IsInstanceOfType<RGBDeviceException>(result.Problems.Single().Exception);
        Assert.AreEqual(0, second.ConnectCount);

        await first.StopAsync();
        await TestTime.AdvanceUntilAsync(time, STEP, () => second.Devices.Length == 1);
        Assert.AreEqual(ProviderState.Ready, second.State);
        Assert.AreEqual(1, second.ConnectCount);

        await second.StopAsync();
        Assert.AreEqual(ProviderState.Ready, (await first.StartAsync()).State);
        Assert.AreEqual(2, first.ConnectCount);
    }

    [TestMethod]
    public async Task AFailedConnectReleasesTheExclusiveSession()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider first = new(Options(time, options => options.SessionRetry.Enabled = false)) { IsExclusive = true };
        await using TestDeviceProvider second = new(Options(time)) { Present = [new("b")], IsExclusive = true };
        first.Connect = _ => throw new InvalidOperationException("Service not running.");

        Assert.AreEqual(ProviderState.Unavailable, (await first.StartAsync()).State);

        Assert.AreEqual(ProviderState.Ready, (await second.StartAsync()).State);
    }

    [TestMethod]
    public async Task ALostExclusiveSessionCanBeTakenWhileItsProviderReconnects()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider first = new(Options(time)) { Present = [new("a")], IsExclusive = true };
        await using TestDeviceProvider second = new(Options(time)) { Present = [new("b")], IsExclusive = true };
        await first.StartAsync();

        first.LoseSession();
        await TestTime.WaitUntilAsync(() => first.State == ProviderState.Lost);
        Assert.AreEqual(ProviderState.Ready, (await second.StartAsync()).State);

        await TestTime.AdvanceUntilAsync(time, STEP, () => first.State == ProviderState.Unavailable);
        Assert.AreEqual(1, first.ConnectCount);
    }

    [TestMethod]
    public async Task ExclusiveSessionsArePerProviderType()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider first = new(Options(time)) { Present = [new("a")], IsExclusive = true };
        await using ExclusiveProvider other = new(Options(time));
        await using TestDeviceProvider shared = new(Options(time)) { Present = [new("b")] };

        Assert.AreEqual(ProviderState.Ready, (await first.StartAsync()).State);
        Assert.AreEqual(ProviderState.Ready, (await other.StartAsync()).State);
        Assert.AreEqual(ProviderState.Ready, (await shared.StartAsync()).State);
    }

    [TestMethod]
    public async Task ProviderCanBeStartedAgainAfterAFailedSessionEnded()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider(), options => options.SessionRetry.Enabled = false)) { Present = [new("a")] };
        provider.Connect = _ => provider.ConnectCount == 1 ? throw new InvalidOperationException("Service not running.") : ValueTask.CompletedTask;

        Assert.AreEqual(ProviderState.Unavailable, (await provider.StartAsync()).State);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.HasCount(1, result.Devices);
        Assert.AreEqual(2, provider.ConnectCount);
    }

    [TestMethod]
    public async Task ProviderCanBeStartedAgainAfterALostSessionEnded()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider(), options => options.SessionRetry.Enabled = false)) { Present = [new("a")] };
        await provider.StartAsync();
        IRGBDevice first = provider.Devices.Single();

        provider.LoseSession();
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Lost);
        ProviderStartResult result = await provider.StartAsync();

        // The old session was stopped, its device is gone and a new one is created
        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreNotSame(first, result.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Removed, first.ConnectionState);
        CollectionAssert.AreEqual(new[] { "connect", "watch", "create a", "watcher disposed", "disconnect", "dispose a", "connect", "watch", "create a" }, provider.Calls.ToArray());
    }

    [TestMethod]
    public async Task SyncDisposeFromAnEventHandlerThrows()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        ConcurrentQueue<string> failed = new();
        void TryDispose(string eventName)
        {
            try
            {
                provider.Dispose();
            }
            catch (InvalidOperationException)
            {
                failed.Enqueue(eventName);
            }
        }

        provider.StateChanged += (_, args) =>
        {
            if (args.NewState == ProviderState.Ready)
                TryDispose(nameof(provider.StateChanged));
        };
        provider.DevicesChanged += (_, args) =>
        {
            if (args.Added.Length > 0)
            {
                TryDispose(nameof(provider.DevicesChanged));
                args.Added[0].ConnectionChanged += (_, _) => TryDispose(nameof(IRGBDevice.ConnectionChanged));
            }
        };

        await provider.StartAsync();
        await TestTime.WaitUntilAsync(() => failed.Count == 2);
        await provider.StopAsync();

        CollectionAssert.AreEquivalent(new[] { nameof(provider.StateChanged), nameof(provider.DevicesChanged), nameof(IRGBDevice.ConnectionChanged) }, failed.ToArray());

        // Outside of the handlers it still works
        provider.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.Loop());
    }

    [TestMethod]
    public async Task AwaitedDisposeFromAnEventHandlerCompletes()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        Task dispose = null;
        provider.StateChanged += (_, args) =>
        {
            if (args.NewState == ProviderState.Ready)
                dispose = provider.DisposeAsync().AsTask();
        };

        await provider.StartAsync();
        await TestTime.WaitUntilAsync(() => dispose != null);
        await dispose.WaitAsync(TestTime.TIMEOUT);

        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.Contains("disconnect", provider.Calls);
    }

    [TestMethod]
    public void RetryDelayGrowsUpToTheMaximum()
    {
        RetryOptions retry = new() { InitialDelay = TimeSpan.FromSeconds(1), Multiplier = 2, MaxDelay = TimeSpan.FromSeconds(30) };

        CollectionAssert.AreEqual(new[] { 1, 2, 4, 8, 16, 30, 30 }, Enumerable.Range(0, 7).Select(x => (int)retry.GetDelay(x).TotalSeconds).ToArray());
        Assert.AreEqual(retry.MaxDelay, retry.GetDelay(10000));
    }

    [TestMethod]
    public async Task StartTimesOutIfNoSnapshotArrives()
    {
        FakeTimeProvider time = new();
        TaskCompletionSource<ImmutableArray<TestDescriptor>> snapshot = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestDeviceProvider provider = new(Options(time));
        provider.Watcher = () => new ChannelWatcher<TestDescriptor>(token => new ValueTask<ImmutableArray<TestDescriptor>>(snapshot.Task.WaitAsync(token)));

        Task<ProviderStartResult> start = provider.StartAsync();
        time.Advance(provider.CurrentOptions.StartTimeout);
        ProviderStartResult result = await start.WaitAsync(TestTime.TIMEOUT);

        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(ProviderProblemKind.Timeout, result.Problems.Single().Kind);

        snapshot.SetResult([new TestDescriptor("a")]);
        await TestTime.WaitUntilAsync(() => provider.Devices.Length == 1);
        Assert.AreEqual(ProviderState.Ready, provider.State);
    }

    [TestMethod]
    public async Task CancelledStartStopsTheProvider()
    {
        TaskCompletionSource<ImmutableArray<TestDescriptor>> snapshot = new();
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider()));
        provider.Watcher = () => new ChannelWatcher<TestDescriptor>(token => new ValueTask<ImmutableArray<TestDescriptor>>(snapshot.Task.WaitAsync(token)));
        using CancellationTokenSource cts = new();

        Task<ProviderStartResult> start = provider.StartAsync(cts.Token);
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Ready);
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => start);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.Contains("disconnect", provider.Calls);
    }

    [TestMethod]
    public async Task SecondStartThrows()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider()));
        await provider.StartAsync();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.StartAsync());
    }

    [TestMethod]
    public async Task StartAfterDisposeThrows()
    {
        TestDeviceProvider provider = new(Options(new FakeTimeProvider()));
        await provider.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => provider.StartAsync());
    }

    [TestMethod]
    public async Task ProviderCanBeStartedAgainAfterStop()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        await provider.StartAsync();
        IRGBDevice first = provider.Devices.Single();
        await provider.StopAsync();

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreNotSame(first, result.Devices.Single());
        Assert.AreEqual(2, provider.ConnectCount);
    }

    [TestMethod]
    public async Task StopTearsDownInOrder()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        DeviceUpdateLoop loop = provider.Loop();
        ConcurrentQueue<ProviderState> states = new();
        device.ConnectionChanged += (_, args) => provider.Calls.Enqueue($"state {args.NewState}");
        provider.DevicesChanged += (_, args) => provider.Calls.Enqueue($"removed {args.Removed.Length}, loop running {loop.IsRunning}");
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => loop.IsRunning);

        await provider.StopAsync();

        // The devices are gone before anything that might wait for the SDK, the watcher stops next to it
        CollectionAssert.AreEqual(new[] { "connect", "watch", "create a", "state Removed", "removed 1, loop running True", "dispose a", "disconnect" },
                                  provider.Calls.Where(x => x != "watcher disposed").ToArray());
        Assert.Contains("watcher disposed", provider.Calls);
        Assert.IsLessThan(Array.IndexOf(provider.Calls.ToArray(), "disconnect"), Array.IndexOf(provider.Calls.ToArray(), "watcher disposed"));
        Assert.IsFalse(loop.IsRunning);
        CollectionAssert.AreEqual(new[] { ProviderState.Stopping, ProviderState.Stopped }, states.ToArray());
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
    }

    [TestMethod]
    public async Task PendingColorsAreWrittenBeforeTheStopIfWaitedFor()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.MinUpdateInterval = TimeSpan.FromMilliseconds(150))) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);

        // Within the rate limit, like the last frame right before the stop
        device.Leds[0].Color = new Core.Color(1f, 0, 0, 0);
        device.Commit(false);
        Task written = provider.WaitForPendingWritesAsync();
        await Task.Delay(50);
        Assert.IsFalse(written.IsCompleted);

        time.Advance(TimeSpan.FromMilliseconds(150));
        await written.WaitAsync(TestTime.TIMEOUT);
        await provider.StopAsync();

        Assert.HasCount(2, device.TestQueue.Batches);
        Assert.AreEqual(new Core.Color(1f, 0, 0, 0), device.TestQueue.Batches[1].Changed.Single(x => x.Slot == 0).Color);
    }

    [TestMethod]
    public async Task PendingColorsOfASuspendedDeviceAreNotWaitedFor()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time, options => options.MinUpdateInterval = TimeSpan.FromMilliseconds(150))) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        await TestTime.WaitUntilAsync(() => device.TestQueue.Batches.Count == 1);

        device.Leds[0].Color = new Core.Color(1f, 0, 0, 0);
        device.Commit(false);
        Task written = provider.WaitForPendingWritesAsync();

        await provider.ReleaseControlAsync();
        await written.WaitAsync(TestTime.TIMEOUT);
        Assert.IsTrue(provider.WaitForPendingWritesAsync().IsCompleted);
        Assert.HasCount(1, device.TestQueue.Batches);
    }

    [TestMethod]
    public async Task ASlowSdkCreatingADeviceDoesNotBlockTheCaller()
    {
        FakeTimeProvider time = new();
        using ManualResetEventSlim isCreating = new();
        using ManualResetEventSlim created = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        provider.Device = descriptor =>
        {
            isCreating.Set();
            created.Wait(TestTime.TIMEOUT);
            return TestDevice.CreateForProvider(descriptor.Id, "Slow", provider.Loop());
        };

        try
        {
            provider.ChannelWatcher.Arrive(new TestDescriptor("b"));

            // Not on this thread, the device is created by the one advancing the time
            _ = Task.Run(() => TestTime.AdvanceUntilAsync(time, STEP, () => isCreating.IsSet));
            await TestTime.WaitUntilAsync(() => isCreating.IsSet);

            device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
            device.Commit(false);
            Task written = await CallAsync(() => provider.WaitForPendingWritesAsync());
            await written.WaitAsync(TestTime.TIMEOUT);
            Assert.HasCount(1, device.TestQueue.Batches);

            Task resumed = await CallAsync(() => provider.ResumeControlAsync());
            Task released = await CallAsync(() => provider.ReleaseControlAsync());
            Assert.IsFalse(resumed.IsCompleted);
            Assert.IsFalse(released.IsCompleted);

            created.Set();
            await resumed.WaitAsync(TestTime.TIMEOUT);
            await released.WaitAsync(TestTime.TIMEOUT);
            Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Suspended));
        }
        finally
        {
            created.Set();
        }

        // Fails if the call itself does not return
        static async Task<Task> CallAsync(Func<Task> call) => await Task.Factory.StartNew(call).WaitAsync(TimeSpan.FromSeconds(2));
    }

    [TestMethod]
    public async Task TheTokenOfTheConnectIsCanceledFirstByTheStop()
    {
        CancellationToken token = default;
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider()))
        {
            Present = [new("a")],
            Connect = cancellationToken =>
            {
                token = cancellationToken;
                return ValueTask.CompletedTask;
            }
        };
        await provider.StartAsync();
        Assert.IsFalse(token.IsCancellationRequested);
        token.Register(() => provider.Calls.Enqueue("stop token canceled"));

        await provider.StopAsync();

        CollectionAssert.AreEqual(new[] { "connect", "watch", "create a", "stop token canceled" }, provider.Calls.Take(4).ToArray());
        Assert.Contains("watcher disposed", provider.Calls);
    }

    [TestMethod]
    public async Task UpdatePassCompletedIsCalledWithTheGroupOfTheLoop()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        ConcurrentQueue<int> groups = new();
        provider.PassCompleted = groups.Enqueue;
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();

        device.Commit(false);
        await TestTime.WaitUntilAsync(() => groups.Contains(0));

        TestDevice grouped = TestDevice.CreateForProvider(new DeviceId("Test", "grouped"), "Grouped", provider.Loop(3));
        grouped.Initialize();
        grouped.Commit(false);
        await TestTime.WaitUntilAsync(() => groups.Contains(3));

        Assert.IsTrue(groups.All(x => x is 0 or 3));
        await grouped.DisposeAsync();
    }

    [TestMethod]
    public async Task ReportedSessionLossReconnects()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")], Rebind = (_, _) => true };
        ConcurrentQueue<ProviderStateChangedEventArgs> states = new();
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();
        provider.StateChanged += (_, args) => states.Enqueue(args);

        IOException reason = new("Service restarted.");
        provider.LoseSession(reason);
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Lost);
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.State == ProviderState.Ready);
        await TestTime.WaitUntilAsync(() => provider.Calls.Contains("rebound a"));

        Assert.AreSame(reason, states.First(x => x.NewState == ProviderState.Lost).Problem!.Exception);
        CollectionAssert.AreEqual(new[] { ProviderState.Lost, ProviderState.Connecting, ProviderState.Ready }, states.Select(x => x.NewState).ToArray());
        CollectionAssert.AreEqual(new[] { "connect", "watch", "create a", "watcher disposed", "disconnect", "connect", "watch", "rebind a", "rebound a" }, provider.Calls.ToArray());
        Assert.AreSame(device, provider.Devices.Single());
    }

    [TestMethod]
    public async Task SessionsLostRightAfterTheConnectAreRetriedWithAGrowingDelay()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")], Rebind = (_, _) => true };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        for (int i = 0; i < 4; i++)
            Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(1 << i), await LoseSessionAsync());

        // A session that lasted starts over, the next delay would be 16 seconds
        time.Advance(provider.CurrentOptions.SessionRetry.MaxDelay);
        Assert.IsLessThan(TimeSpan.FromSeconds(8), await LoseSessionAsync());

        async Task<TimeSpan> LoseSessionAsync()
        {
            DateTimeOffset lost = time.GetUtcNow();
            DateTimeOffset connected = lost;
            provider.Connect = _ =>
            {
                connected = time.GetUtcNow();
                return ValueTask.CompletedTask;
            };

            provider.LoseSession();
            await TestTime.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
            await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(100), () => device.ConnectionState == DeviceConnectionState.Connected);
            return connected - lost;
        }
    }

    [TestMethod]
    public async Task ASessionLossReportedWhileConnectingReconnects()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);
        provider.Connect = _ =>
        {
            // Like an SDK whose service closes right after the handshake and reports it only once
            if (provider.ConnectCount == 1)
                provider.LoseSession(new IOException("Service closed."));

            return ValueTask.CompletedTask;
        };

        // Unavailable, or lost if the snapshot came first
        await provider.StartAsync();
        await TestTime.WaitUntilAsync(() => states.Any(x => x is ProviderState.Unavailable or ProviderState.Lost));
        await TestTime.AdvanceUntilAsync(time, STEP, () => (provider.ConnectCount == 2) && (provider.State == ProviderState.Ready) && (provider.Devices.Length == 1));

        Assert.Contains("disconnect", provider.Calls);
    }

    [TestMethod]
    public async Task SessionLostWriteResultReconnects()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        await provider.StartAsync();
        TestDevice device = (TestDevice)provider.Devices.Single();
        device.TestQueue.Result = UpdateResult.SessionLost;

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);

        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Lost);
        device.TestQueue.Result = UpdateResult.Ok;
        Assert.Contains("disconnect", provider.Calls);
    }

    [TestMethod]
    public async Task WatcherFailureBeforeTheSnapshotCountsAsUnavailable()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        bool fail = true;
        provider.Watcher = () => fail ? throw new InvalidOperationException("No devices.") : null;

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsInstanceOfType<InvalidOperationException>(result.Problems.Single().Exception);
        Assert.Contains("disconnect", provider.Calls);

        fail = false;
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 1);
        Assert.AreEqual(ProviderState.Ready, provider.State);
    }

    [TestMethod]
    public async Task AWatcherFailingAgainBeforeTheSnapshotIsAnErrorOnlyOnce()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a")] };
        provider.Watcher = () => provider.ConnectCount <= 3 ? throw new InvalidOperationException("No devices.") : null;

        await provider.StartAsync();
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 1);

        Assert.AreEqual(1, logger.Count(2020));
        Assert.AreEqual(2, logger.Count(2022));
    }

    [TestMethod]
    public async Task TheEnumerationEndsAfterTheSnapshotWithoutWatching()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider(), options => options.Watch.Enabled = false)) { Present = [new("a")] };

        ProviderStartResult result = await provider.StartAsync();
        await TestTime.WaitUntilAsync(() => provider.EnumerationsEnded == 1);

        // The watcher is kept for requested snapshots
        Assert.HasCount(1, result.Devices);
        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.DoesNotContain("watcher disposed", provider.Calls);
    }

    [TestMethod]
    public async Task ARescanEnumeratesAProviderThatEnumeratesOnlyOnceAgain()
    {
        FakeTimeProvider time = new();
        await using TestDeviceProvider provider = new(Options(time)) { Present = [new("a")] };
        provider.Watcher = () => new EnumerateOnceWatcher<TestDescriptor>(_ => ValueTask.FromResult(provider.Present));

        // Without a session there is nothing to enumerate
        provider.RequestRescan();

        ProviderStartResult result = await provider.StartAsync();
        IRGBDevice a = result.Devices.Single();
        provider.Present = [new("b")];
        provider.RequestRescan();
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 2);

        Assert.AreEqual(DeviceConnectionState.Disconnected, a.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single(x => x != a).ConnectionState);
    }

    [TestMethod]
    public async Task AProbeFailingBecauseOfARescanKeepsTheSession()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        TaskCompletionSource isProbing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int probes = 0;
        await using TestDeviceProvider provider = new(Options(time), logger);
        provider.Watcher = () => new StaticWatcher<TestDescriptor>([new("a")], ProbeAsync, STEP, time);

        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();
        await TestTime.AdvanceUntilAsync(time, STEP, () => isProbing.Task.IsCompleted);
        provider.RequestRescan();
        await TestTime.WaitUntilAsync(() => Volatile.Read(ref probes) >= 3);

        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(1, provider.ConnectCount);
        Assert.AreEqual(0, logger.Entries.Count(x => x.Exception != null));

        // Canceled IO often fails with its own exception
        async ValueTask<bool> ProbeAsync(TestDescriptor descriptor, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref probes) != 2) return true;

            isProbing.SetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException ex)
            {
                throw new IOException("The operation was aborted.", ex);
            }

            return true;
        }
    }

    [TestMethod]
    public void OptionsAreCopied()
    {
        RGBDeviceProviderOptions options = Options(new FakeTimeProvider());
        TestDeviceProvider provider = new(options);

        options.DeviceTypes = RGBDeviceType.None;
        options.Watch.Enabled = false;
        options.SessionRetry.MaxDelay = TimeSpan.FromMinutes(5);

        Assert.AreEqual(RGBDeviceType.All, provider.CurrentOptions.DeviceTypes);
        Assert.IsTrue(provider.CurrentOptions.Watch.Enabled);
        Assert.AreEqual(TimeSpan.FromSeconds(30), provider.CurrentOptions.SessionRetry.MaxDelay);
        Assert.AreNotSame(options, provider.CurrentOptions);
    }

    [TestMethod]
    public void InvalidOptionsThrow()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { StartTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { Watch = null }));
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { Watch = { FailuresUntilDisconnected = 0 } }));
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { Watch = { FallbackPollInterval = TimeSpan.Zero } }));
        _ = new TestDeviceProvider(new RGBDeviceProviderOptions { Watch = { FallbackPollInterval = Timeout.InfiniteTimeSpan } });
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { SessionRetry = { Multiplier = 0.5 } }));
        Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(new RGBDeviceProviderOptions { SessionRetry = { MaxDelay = TimeSpan.FromMilliseconds(10) } }));
    }

    [TestMethod]
    public void TheProblemsOfTheOptionsAreListed()
    {
        Assert.IsEmpty(new RGBDeviceProviderOptions().GetProblems());

        RGBDeviceProviderOptions options = new() { Watch = null, SessionRetry = { Multiplier = 0.5 }, StartTimeout = TimeSpan.Zero };
        IReadOnlyList<OptionsProblem> problems = options.GetProblems();

        CollectionAssert.AreEqual(new[] { "Watch", "StartTimeout", "SessionRetry.Multiplier" }, problems.Select(x => x.Property).ToArray());
        Assert.IsTrue(problems.All(x => x.Definition == null));

        // All of them are in the exception
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new TestDeviceProvider(options));
        Assert.AreEqual("options", exception.ParamName);
        Assert.StartsWith("Invalid provider options: Watch cannot be null. StartTimeout needs to be positive or infinite. SessionRetry.Multiplier needs to be at least 1.", exception.Message);
    }

    [TestMethod]
    public async Task InvalidDefinitionsAreSkippedAndReported()
    {
        TestLogger logger = new();
        TestDefinition first = new("a");
        TestDefinitionOptions options = new() { TimeProvider = new FakeTimeProvider(), Definitions = [first, new(""), new("b"), new("a")] };

        IReadOnlyList<OptionsProblem> problems = options.GetProblems();
        CollectionAssert.AreEqual(new object[] { options.Definitions[1], options.Definitions[3] }, problems.Select(x => x.Definition).ToArray());
        Assert.IsTrue(problems.All(x => x.Property == nameof(TestDefinition.Key)));

        await using TestDeviceProvider provider = new(options, logger);
        TestDefinitionOptions copy = (TestDefinitionOptions)provider.CurrentOptions;
        provider.Present = [.. copy.Definitions.Select(x => new TestDescriptor(x.Key))];

        // Equal definitions are removed by reference
        CollectionAssert.AreEqual(new[] { first, options.Definitions[2] }, copy.Definitions);
        Assert.AreSame(first, copy.Definitions[0]);
        Assert.HasCount(4, options.Definitions);
        Assert.AreEqual(2, logger.Count(2005));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEqual(new[] { "Test:a", "Test:b" }, result.Devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { "The provider 'Test' skipped a definition: The key cannot be empty.", "The provider 'Test' skipped a definition: The key 'a' is used twice." },
                                  result.Problems.Select(x => x.Message).ToArray());
        Assert.IsTrue(result.Problems.All(x => (x.Kind == ProviderProblemKind.InvalidConfiguration) && (x.Device == null)));

        // Every start reports them again
        await provider.StopAsync();
        Assert.HasCount(2, (await provider.StartAsync()).Problems);
        Assert.AreEqual(2, logger.Count(2005));
    }

    [TestMethod]
    public void UpdateLoopsArePerGroup()
    {
        using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { DefaultInterval = TimeSpan.FromMilliseconds(50) };
        using TestDeviceProvider limited = new(Options(new FakeTimeProvider(), options => options.MinUpdateInterval = TimeSpan.FromMilliseconds(20)));

        Assert.AreSame(provider.Loop(), provider.Loop(0));
        Assert.AreNotSame(provider.Loop(0), provider.Loop(1));
        Assert.AreEqual("Test", provider.Loop().Name);
        Assert.AreEqual("Test (1)", provider.Loop(1).Name);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), provider.Loop().MinUpdateInterval);
        Assert.AreEqual(TimeSpan.FromMilliseconds(20), limited.Loop().MinUpdateInterval);
    }

    [TestMethod]
    public async Task FailingEventHandlerIsLogged()
    {
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider()), logger) { Present = [new("a")] };
        provider.StateChanged += (_, _) => throw new InvalidOperationException("Handler failed.");

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(2, logger.Count(2040));
    }

    [TestMethod]
    public async Task DeviceConnectionChangesAreRaisedByTheProvider()
    {
        await using TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a"), new("b")] };
        await provider.StartAsync();

        List<string> events = [];
        foreach (IRGBDevice device in provider.Devices)
            device.ConnectionChanged += (_, args) => events.Add($"device {args.Device.Id.HardwareKey} {args.NewState} {Environment.CurrentManagedThreadId}");
        provider.DeviceConnectionChanged += (sender, args) =>
        {
            Assert.AreSame(provider, sender);
            events.Add($"provider {args.Device.Id.HardwareKey} {args.NewState} {Environment.CurrentManagedThreadId}");
        };

        await provider.StopAsync();

        // The stop might continue on another thread, the provider raises it right after the device on the same thread
        Assert.HasCount(4, events);
        int thread = int.Parse(events[0].Split(' ')[^1]);
        CollectionAssert.AreEqual(new[] { $"device a Removed {thread}", $"provider a Removed {thread}", $"device b Removed {thread}", $"provider b Removed {thread}" },
                                  events);
    }

    [TestMethod]
    public async Task ADuplicateIdInASnapshotIsLoggedOncePerSession()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using TestDeviceProvider provider = new(Options(time), logger) { Present = [new("a"), new("a")] };

        ProviderStartResult result = await provider.StartAsync();
        provider.ChannelWatcher.RequestSnapshot();
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.EnumerateCount == 2);
        await Task.Delay(50);

        Assert.HasCount(1, result.Devices);
        Assert.AreEqual(1, logger.Count(2038));
    }

    [TestMethod]
    public async Task DisposeStopsTheProvider()
    {
        TestDeviceProvider provider = new(Options(new FakeTimeProvider())) { Present = [new("a")] };
        await provider.StartAsync();

        provider.Dispose();
        provider.Dispose();

        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.Contains("disconnect", provider.Calls);
        Assert.ThrowsExactly<ObjectDisposedException>(() => provider.Loop());
    }

    [TestMethod]
    public async Task ADeviceArrivingDuringTheDisposeIsNoError()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        using ManualResetEventSlim creating = new();
        using ManualResetEventSlim gate = new();
        // Without a debounce the reconciler is not run by advancing the time on the test thread
        TestDeviceProvider provider = new(Options(time, options => options.Watch.Debounce = TimeSpan.Zero), logger) { Present = [new("a")] };
        provider.Device = descriptor =>
        {
            if (descriptor.Key == "b")
            {
                creating.Set();
                gate.Wait(TestTime.TIMEOUT);
            }

            return TestDevice.CreateForProvider(descriptor.Id, provider.NameOf(descriptor), provider.Loop());
        };
        await provider.StartAsync();

        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        Assert.IsTrue(creating.Wait(TestTime.TIMEOUT));

        // The dispose waits for the reconciler, which gets its loop after the dispose began
        Task dispose = provider.DisposeAsync().AsTask();
        gate.Set();
        await dispose.WaitAsync(TestTime.TIMEOUT);

        Assert.Contains("create b", provider.Calls);
        Assert.AreEqual(0, logger.Count(2031));
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsEmpty(provider.Devices);
    }

    [TestMethod]
    public async Task AHangingConnectDoesNotKeepTheCallerAndBlocksTheExclusiveSessionUntilItReturns()
    {
        FakeTimeProvider time = new();
        TaskCompletionSource connectGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestDeviceProvider first = new(Options(time))
                                   {
                                       Present = [new("a")],
                                       IsExclusive = true,
                                       DisposeTimeout = TimeSpan.FromMilliseconds(200),
                                       Connect = _ => new ValueTask(connectGate.Task)
                                   };
        await using TestDeviceProvider second = new(Options(time)) { Present = [new("b")], IsExclusive = true };

        // The connect ignores the token
        Task<ProviderStartResult> start = first.StartAsync();
        await TestTime.WaitUntilAsync(() => first.ConnectCount == 1);

        using (CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(50)))
            await Assert.ThrowsAsync<OperationCanceledException>(() => first.StopAsync(cts.Token));
        Assert.AreEqual(ProviderState.Stopping, first.State);

        await first.DisposeAsync().AsTask().WaitAsync(TestTime.TIMEOUT);
        Assert.AreEqual(ProviderState.Stopping, first.State);

        ProviderStartResult result = await second.StartAsync();
        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.Contains("restart the process", result.Problems.Single().Message);

        // Once the SDK returns, the teardown completes and frees the session
        connectGate.SetResult();
        await TestTime.WaitUntilAsync(() => first.State == ProviderState.Stopped);
        Assert.Contains("disconnect", first.Calls);
        await start.WaitAsync(TestTime.TIMEOUT);

        await TestTime.AdvanceUntilAsync(time, STEP, () => second.State == ProviderState.Ready);
    }

    [TestMethod]
    public void NameCantContainTheIdSeparator()
        => Assert.ThrowsExactly<ArgumentException>(() => new NamedProvider("Test:1"));

    #endregion

    #region Methods

    private static RGBDeviceProviderOptions Options(FakeTimeProvider time, Action<RGBDeviceProviderOptions> configure = null)
    {
        RGBDeviceProviderOptions options = new() { TimeProvider = time };
        configure?.Invoke(options);
        return options;
    }

    #endregion

    private sealed record TestDefinition(string Key);

    private sealed class TestDefinitionOptions : RGBDeviceProviderOptions
    {
        public List<TestDefinition> Definitions { get; set; } = [];

        protected internal override RGBDeviceProviderOptions Clone()
        {
            TestDefinitionOptions clone = (TestDefinitionOptions)base.Clone();
            clone.Definitions = [.. Definitions];
            return clone;
        }

        protected override void AddProblems(ICollection<OptionsProblem> problems)
        {
            base.AddProblems(problems);

            HashSet<string> keys = [];
            foreach (TestDefinition definition in Definitions)
            {
                if (string.IsNullOrEmpty(definition.Key))
                    problems.Add(new OptionsProblem(definition, nameof(TestDefinition.Key), "The key cannot be empty."));
                else if (!keys.Add(definition.Key))
                    problems.Add(new OptionsProblem(definition, nameof(TestDefinition.Key), $"The key '{definition.Key}' is used twice."));
            }
        }

        protected internal override void RemoveDefinitions(IReadOnlySet<object> definitions) => Definitions.RemoveAll(definitions.Contains);
    }

    private sealed class NamedProvider(string name) : RGBDeviceProvider<RGBDeviceProviderOptions, TestDescriptor>(name, new RGBDeviceProviderOptions())
    {
        protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
        protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
        protected override IDeviceWatcher<TestDescriptor> CreateWatcher() => throw new NotSupportedException();
        protected override RGBDevice CreateDevice(TestDescriptor descriptor) => throw new NotSupportedException();
    }

    private sealed class ExclusiveProvider(RGBDeviceProviderOptions options) : RGBDeviceProvider<RGBDeviceProviderOptions, TestDescriptor>("Exclusive", options)
    {
        protected override bool IsExclusivePerProcess => true;
        protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
        protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
        protected override IDeviceWatcher<TestDescriptor> CreateWatcher() => new ChannelWatcher<TestDescriptor>(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty));
        protected override RGBDevice CreateDevice(TestDescriptor descriptor) => throw new NotSupportedException();
    }
}
