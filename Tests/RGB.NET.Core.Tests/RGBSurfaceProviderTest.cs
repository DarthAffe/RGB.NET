using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests;

[TestClass]
public class RGBSurfaceProviderTest
{
    #region Constants

    private static readonly TimeSpan DEBOUNCE = new DeviceWatchOptions().Debounce;

    #endregion

    #region Tests

    [TestMethod]
    public async Task AddProviderStartsItAndAttachesItsDevices()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a", "b");
        ConcurrentQueue<DevicesChangedEventArgs> changes = new();
        surface.DevicesChanged += (_, args) => changes.Enqueue(args);

        ProviderStartResult result = await surface.AddProviderAsync(provider);

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEqual(provider.Devices.ToArray(), surface.Devices.ToArray());
        CollectionAssert.AreEqual(new IRGBDeviceProvider[] { provider }, surface.Providers.ToArray());
        CollectionAssert.AreEqual(provider.Devices.ToArray(), changes.Single().Added.ToArray());
        Assert.IsTrue(provider.Devices.All(x => x.Surface == surface));
    }

    [TestMethod]
    public async Task SyncDisposeFromAProviderEventHandlerThrows()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        Exception exception = null;
        provider.DevicesChanged += (_, _) =>
        {
            try
            {
                surface.Dispose();
            }
            catch (Exception ex)
            {
                exception = ex;
            }
        };

        await surface.AddProviderAsync(provider, options => options.OwnsProvider = true);

        Assert.IsInstanceOfType<InvalidOperationException>(exception);
        Assert.HasCount(1, surface.Devices);

        // Outside of the handler it still works and disposes the provider
        surface.Dispose();
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public async Task StartedProviderIsNotStartedAgain()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        await provider.StartAsync();

        ProviderStartResult result = await surface.AddProviderAsync(provider);

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(1, provider.ConnectCount);
        CollectionAssert.AreEqual(provider.Devices.ToArray(), surface.Devices.ToArray());
    }

    [TestMethod]
    public async Task AStartedProviderReportsItsCurrentProblem()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider());
        provider.Connect = _ => throw new DllNotFoundException("SDK.dll");
        await provider.StartAsync();

        ProviderStartResult result = await surface.AddProviderAsync(provider);

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.SdkNotFound, result.Problems.Single().Kind);
        Assert.AreSame(provider.Problem, result.Problems.Single());
    }

    [TestMethod]
    public async Task DevicesFollowTheProvider()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(time, "a");
        await surface.AddProviderAsync(provider);
        IRGBDevice a = provider.Devices.Single();

        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => surface.Devices.Length == 2);

        // Disconnected devices stay attached, removed ones are detached
        provider.ChannelWatcher.Depart(a.Id);
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => a.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.HasCount(2, surface.Devices);

        provider.Remove(a);
        Assert.AreEqual("Test:b", surface.Devices.Single().Id.ToString());
        Assert.IsNull(a.Surface);
    }

    [TestMethod]
    public async Task FilterSelectsTheAttachedDevices()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a", "b");

        await surface.AddProviderAsync(provider, options => options.Filter = device => device.Id.HardwareKey != "b");

        Assert.AreEqual("Test:a", surface.Devices.Single().Id.ToString());
        Assert.HasCount(2, provider.Devices);
    }

    [TestMethod]
    public async Task DevicesAreOnlyAttachedIfWanted()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");

        await surface.AddProviderAsync(provider, options => options.AttachDevices = false);

        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.IsEmpty(surface.Devices);
    }

    [TestMethod]
    public async Task DeviceAddingRunsBeforeTheDeviceIsVisible()
    {
        TestLogger logger = new();
        await using RGBSurface surface = new(loggerFactory: logger);
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a", "b");
        ConcurrentQueue<(DeviceId Id, bool IsVisible)> calls = new();

        await surface.AddProviderAsync(provider, options => options.DeviceAdding = device =>
        {
            calls.Enqueue((device.Id, (device.Surface != null) || surface.Devices.Contains(device)));
            device.Location = new Point(100, 50);
            if (device.Id.HardwareKey == "b") throw new InvalidOperationException("No saved position.");
        });

        Assert.IsTrue(calls.All(x => !x.IsVisible));
        Assert.HasCount(2, surface.Devices);
        Assert.AreEqual(new Point(100, 50), surface.Devices[0].Location);
        Assert.AreEqual(1, logger.Count(1011));
    }

    [TestMethod]
    public async Task AFailingDeviceAddingActionDoesNotSkipTheOthers()
    {
        TestLogger logger = new();
        await using RGBSurface surface = new(loggerFactory: logger);
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");

        await surface.AddProviderAsync(provider, options =>
        {
            options.DeviceAdding += _ => throw new InvalidOperationException("Broken layout.");
            options.DeviceAdding += device => device.Location = new Point(100, 50);
        });

        Assert.AreEqual(new Point(100, 50), surface.Devices.Single().Location);
        Assert.AreEqual(1, logger.Count(1011));
    }

    [TestMethod]
    public async Task ADeviceRemovedWhileItIsAddedIsNotAttached()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = new(new RGBDeviceProviderOptions { TimeProvider = time })
        {
            Present = [new TestDescriptor("a") { LedSignature = LedSetSignature.From(LedId.Keyboard_A) }]
        };
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();
        using ManualResetEventSlim adding = new();
        using ManualResetEventSlim release = new();

        // Started before, so the add attaches the device itself
        Task add = Task.Run(() => surface.AddProviderAsync(provider, options => options.DeviceAdding = x =>
        {
            if (x != device) return;

            adding.Set();
            release.Wait(TestTime.TIMEOUT);
        }));
        Assert.IsTrue(adding.Wait(TestTime.TIMEOUT));

        // Replaced while its layout is applied
        provider.ChannelWatcher.Arrive(new TestDescriptor("a") { LedSignature = LedSetSignature.From(LedId.Keyboard_B) });
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => device.ConnectionState == DeviceConnectionState.Removed);
        release.Set();
        await add;
        await TestTime.WaitUntilAsync(() => !surface.Devices.IsEmpty);

        IRGBDevice replacement = surface.Devices.Single();
        Assert.AreNotSame(device, replacement);
        Assert.AreSame(provider.Devices.Single(), replacement);
        Assert.IsNull(device.Surface);
    }

    [TestMethod]
    public async Task RemovedProviderLeavesTheSurface()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(time, "a");
        await surface.AddProviderAsync(provider, options => options.OwnsProvider = false);

        await surface.RemoveProviderAsync(provider);
        provider.ChannelWatcher.Arrive(new TestDescriptor("b"));
        await TestTime.AdvanceUntilAsync(time, DEBOUNCE, () => provider.Devices.Length == 2);

        Assert.IsEmpty(surface.Devices);
        Assert.IsEmpty(surface.Providers);
        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.IsTrue(provider.Devices.All(x => x.Surface == null));
    }

    [TestMethod]
    public async Task OwnedProviderIsDisposedWhenItsRemoved()
    {
        await using RGBSurface surface = new();
        TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        await surface.AddProviderAsync(provider, options => options.OwnsProvider = true);

        await surface.RemoveProviderAsync(provider);

        Assert.AreEqual(ProviderState.Stopped, provider.State);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => provider.StartAsync());
    }

    [TestMethod]
    public async Task SurfaceDisposesOnlyOwnedProviders()
    {
        RGBSurface surface = new();
        TestDeviceProvider owned = Create(new FakeTimeProvider(), "a");
        await using TestDeviceProvider other = new(new RGBDeviceProviderOptions { TimeProvider = new FakeTimeProvider() }, name: "Other") { Present = [new TestDescriptor("b", Provider: "Other")] };
        await surface.AddProviderAsync(owned);
        await surface.AddProviderAsync(other, options => options.OwnsProvider = false);
        IRGBDevice b = other.Devices.Single();

        await surface.DisposeAsync();

        Assert.AreEqual(ProviderState.Stopped, owned.State);
        Assert.AreEqual(ProviderState.Ready, other.State);
        Assert.IsNull(b.Surface);
        Assert.IsEmpty(surface.Providers);
    }

    [TestMethod]
    public async Task AProviderAddedWithoutOptionsIsReleasedWithTheSurface()
    {
        // Only one exclusive provider can run per process, a leaked one would keep the next one unavailable
        RGBSurface first = new();
        TestDeviceProvider leaked = Create(new FakeTimeProvider(), "a");
        leaked.IsExclusive = true;
        Assert.AreEqual(ProviderState.Ready, (await first.AddProviderAsync(leaked)).State);

        await first.DisposeAsync();

        await using RGBSurface second = new();
        await using TestDeviceProvider next = Create(new FakeTimeProvider(), "a");
        next.IsExclusive = true;

        Assert.AreEqual(ProviderState.Ready, (await second.AddProviderAsync(next)).State);
    }

    [TestMethod]
    public async Task BlockingAddAndRemoveWork()
    {
        await using RGBSurface surface = new();
        TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");

        ProviderStartResult result = surface.AddProvider(provider, options => options.OwnsProvider = true);

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEqual(provider.Devices.ToArray(), surface.Devices.ToArray());

        surface.RemoveProvider(provider);

        Assert.IsEmpty(surface.Devices);
        Assert.IsEmpty(surface.Providers);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => provider.StartAsync());
    }

    [TestMethod]
    public async Task BlockingAddAndRemoveFromAProviderEventHandlerThrow()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        await using TestDeviceProvider other = Create(new FakeTimeProvider(), "b");
        ConcurrentQueue<string> failed = new();
        void TryCall(string name, Action call)
        {
            try
            {
                call();
            }
            catch (InvalidOperationException)
            {
                failed.Enqueue(name);
            }
        }

        provider.DevicesChanged += (_, _) =>
        {
            TryCall(nameof(RGBSurface.AddProvider), () => surface.AddProvider(other));
            TryCall(nameof(RGBSurface.RemoveProvider), () => surface.RemoveProvider(provider));
        };

        await surface.AddProviderAsync(provider);

        CollectionAssert.AreEqual(new[] { nameof(RGBSurface.AddProvider), nameof(RGBSurface.RemoveProvider) }, failed.ToArray());
        CollectionAssert.AreEqual(new IRGBDeviceProvider[] { provider }, surface.Providers.ToArray());
        Assert.AreEqual(ProviderState.Stopped, other.State);
    }

    [TestMethod]
    public async Task ProviderCantBeAddedTwice()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        await surface.AddProviderAsync(provider);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => surface.AddProviderAsync(provider));
    }

    [TestMethod]
    public async Task AProviderWithTheNameOfAnAddedOneIsRejected()
    {
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider(), "a");
        await using TestDeviceProvider sameName = Create(new FakeTimeProvider(), "b");
        await surface.AddProviderAsync(provider);

        InvalidOperationException exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => surface.AddProviderAsync(sameName));

        Assert.Contains("'Test'", exception.Message);
        Assert.AreEqual(ProviderState.Stopped, sameName.State);
        CollectionAssert.AreEqual(new IRGBDeviceProvider[] { provider }, surface.Providers.ToArray());

        // The name is free again once the provider is removed
        await surface.RemoveProviderAsync(provider);
        await surface.AddProviderAsync(sameName);
        Assert.AreEqual("Test:b", surface.Devices.Single().Id.ToString());
    }

    [TestMethod]
    public async Task FilterAndDeviceAddingRunOnceIfTheReconcilerAndTheAddAttachAtTheSameTime()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using TestDeviceProvider provider = Create(time, "a");
        using ManualResetEventSlim filtering = new();
        using ManualResetEventSlim release = new();
        ConcurrentQueue<string> calls = new();

        Task<ProviderStartResult> add = surface.AddProviderAsync(provider, options =>
        {
            options.Filter = device =>
            {
                calls.Enqueue($"filter {device.Id.HardwareKey}");
                filtering.Set();
                release.Wait(TimeSpan.FromSeconds(10));
                return true;
            };
            options.DeviceAdding = device => calls.Enqueue($"adding {device.Id.HardwareKey}");
        });

        // The reconciler is in the filter, the start stops waiting for it and the add attaches the devices itself
        Assert.IsTrue(filtering.Wait(TimeSpan.FromSeconds(10)));
        Task advance = Task.Run(() => time.Advance(new RGBDeviceProviderOptions().StartTimeout));
        await Task.Delay(100);
        release.Set();
        await advance;
        ProviderStartResult result = await add;

        Assert.AreEqual(ProviderProblemKind.Timeout, result.Problems.Single().Kind);
        CollectionAssert.AreEqual(new[] { "filter a", "adding a" }, calls.ToArray());
        Assert.HasCount(1, surface.Devices);
    }

    [TestMethod]
    public async Task CancelledStartRemovesTheProvider()
    {
        await using RGBSurface surface = new();
        TaskCompletionSource<ImmutableArray<TestDescriptor>> snapshot = new();
        await using TestDeviceProvider provider = Create(new FakeTimeProvider());
        provider.Watcher = () => new ChannelWatcher<TestDescriptor>(token => new ValueTask<ImmutableArray<TestDescriptor>>(snapshot.Task.WaitAsync(token)));
        using CancellationTokenSource cts = new();

        Task<ProviderStartResult> add = surface.AddProviderAsync(provider, cancellationToken: cts.Token);
        await TestTime.WaitUntilAsync(() => provider.State == ProviderState.Ready);
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => add);
        Assert.IsEmpty(surface.Providers);
    }

    #endregion

    #region Methods

    private static TestDeviceProvider Create(FakeTimeProvider time, params string[] keys)
        => new(new RGBDeviceProviderOptions { TimeProvider = time }) { Present = [.. keys.Select(x => new TestDescriptor(x))] };

    #endregion
}
